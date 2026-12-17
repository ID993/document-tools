using System.Collections.Concurrent;
using System.Drawing;
using System.Reflection;
using WatermarkApp.Controls;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class CanvasWorkerLifecycleTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task DisposalDrainsActiveAndWaitingWorkersAndRejectsNewWork()
    {
        await using var host = new CanvasHost();
        var release = host.CreateGate();
        var firstEntered = Signal<CancellationToken>();
        var secondEntered = Signal<CancellationToken>();
        var renderedTiles = new ConcurrentQueue<Bitmap>();
        int unexpectedRenders = 0;
        using var source = new TestSource((rect, size, token) =>
        {
            if (rect.X == 0)
                firstEntered.SetResult(token);
            else if (rect.X == 16)
                secondEntered.SetResult(token);
            else
                Interlocked.Increment(ref unexpectedRenders);

            release.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            var bitmap = new Bitmap(size.Width, size.Height);
            renderedTiles.Enqueue(bitmap);
            return bitmap;
        });
        var jobs = await host.OnUi(canvas =>
        {
            canvas.SetSource(source);
            return Enumerable.Range(0, 4).Select(index => Schedule(canvas, index)).ToArray();
        });

        Task first = host.Scheduler.RunNext();
        var firstToken = await firstEntered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Task second = host.Scheduler.RunNext();
        await secondEntered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        // The delegate starts and yields at WaitAsync because both permits are held.
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Task shutdown = await host.OnUi(canvas =>
        {
            canvas.Dispose();
            Task cleanup = canvas.TileShutdownCompletion;
            canvas.Dispose();
            canvas.SetSource(source);
            Assert.Same(cleanup, canvas.TileShutdownCompletion);
            Assert.Null(canvas.ScheduleTileLoad(Request(4)));
            return cleanup;
        });

        Assert.False(shutdown.IsCompleted);
        Assert.NotNull(firstToken.WaitHandle);
        SemaphoreSlim semaphore = await host.OnUi(canvas => canvas.TileSemaphore);
        Assert.False(semaphore.Wait(0, TestContext.Current.CancellationToken));
        await jobs[2].WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => jobs[3].WaitAsync(Timeout, TestContext.Current.CancellationToken));
        release.SetResult();

        await Task.WhenAll(first, second, jobs[0], jobs[1], shutdown).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(0, unexpectedRenders);
        Assert.Throws<ObjectDisposedException>(() => firstToken.WaitHandle);
        Assert.Throws<ObjectDisposedException>(() => semaphore.Wait(0, TestContext.Current.CancellationToken));
        Assert.Equal(2, renderedTiles.Count);
        Assert.All(renderedTiles, AssertBitmapDisposed);
    }

    [Fact]
    public async Task ShutdownWaitsForEveryRetiredGeneration()
    {
        await using var host = new CanvasHost();
        var releaseFirst = host.CreateGate();
        var releaseSecond = host.CreateGate();
        var firstEntered = Signal<CancellationToken>();
        var secondEntered = Signal<CancellationToken>();
        using var firstSource = BlockedSource(releaseFirst, firstEntered);
        using var secondSource = BlockedSource(releaseSecond, secondEntered);
        using var thirdSource = new TestSource();

        Task firstJob = await SetAndSchedule(host, firstSource);
        Task first = host.Scheduler.RunNext();
        var firstToken = await firstEntered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Task secondJob = await SetAndSchedule(host, secondSource);
        Task second = host.Scheduler.RunNext();
        var secondToken = await secondEntered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Task thirdJob = await SetAndSchedule(host, thirdSource);
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Task shutdown = await host.OnUi(canvas =>
        {
            canvas.Dispose();
            return canvas.TileShutdownCompletion;
        });

        Assert.True(firstToken.IsCancellationRequested);
        Assert.True(secondToken.IsCancellationRequested);
        Assert.NotNull(firstToken.WaitHandle);
        Assert.NotNull(secondToken.WaitHandle);
        await thirdJob.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        releaseSecond.SetResult();
        await Task.WhenAll(second, secondJob).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.False(shutdown.IsCompleted);
        Assert.NotNull(firstToken.WaitHandle);
        releaseFirst.SetResult();
        await Task.WhenAll(first, firstJob, shutdown).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Throws<ObjectDisposedException>(() => firstToken.WaitHandle);
        Assert.Throws<ObjectDisposedException>(() => secondToken.WaitHandle);
    }

    [Fact]
    public async Task StaleCallbackDoesNotRemoveNewGenerationLoadingKey()
    {
        await using var host = new CanvasHost();
        var pendingCallback = Signal<Action>();
        var finishDelivery = host.CreateGate();
        var oldBitmap = Signal<Bitmap>();
        using var oldSource = new TestSource((_, _, _) => MakeBitmap(oldBitmap));
        using var newSource = new TestSource();
        Task oldJob = await host.OnUi(canvas =>
        {
            canvas.Deliver = (callback, _) =>
            {
                pendingCallback.SetResult(callback);
                return finishDelivery.Task;
            };
            canvas.SetSource(oldSource);
            return Schedule(canvas);
        });
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Action stale = await pendingCallback.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Task newJob = await host.OnUi(canvas =>
        {
            canvas.Deliver = null;
            canvas.SetSource(newSource);
            Task job = Schedule(canvas);
            // Deliberately deliver a late callback through the real acceptance code.
            stale();
            Assert.Null(canvas.ScheduleTileLoad(Request()));
            return job;
        });
        finishDelivery.SetResult();
        await oldJob.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        AssertBitmapDisposed(await oldBitmap.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await newJob.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Null(await host.OnUi(canvas => canvas.ScheduleTileLoad(Request())));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PendingRealInvocationSettlesOnHandleLoss(bool recreate)
    {
        await using var host = new CanvasHost();
        var scheduled = Signal<Task>();
        var posted = Signal<bool>();
        var testToken = TestContext.Current.CancellationToken;
        var oldBitmap = Signal<Bitmap>();
        int renders = 0;
        using var source = new TestSource((_, size, _) =>
            Interlocked.Increment(ref renders) == 1
                ? MakeBitmap(oldBitmap)
                : new Bitmap(size.Width, size.Height));
        Task handleChange = host.OnUi(canvas =>
        {
            canvas.Deliver = (callback, token) =>
            {
                Task delivery = canvas.InvokeTile(callback, token);
                posted.SetResult(true);
                return delivery;
            };
            canvas.SetSource(source);
            scheduled.SetResult(Schedule(canvas));
            // Keep this UI turn occupied until InvokeAsync has actually posted.
            posted.Task.WaitAsync(Timeout, testToken).GetAwaiter().GetResult();
            if (recreate)
                canvas.RecreateWindow();
            else
                canvas.Dispose();
        });

        Task oldJob = await scheduled.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await handleChange.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await oldJob.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        AssertBitmapDisposed(await oldBitmap.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken));

        if (recreate)
        {
            Task current = await host.OnUi(canvas =>
            {
                canvas.Deliver = null;
                return Schedule(canvas);
            });
            await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
            await current.WaitAsync(Timeout, TestContext.Current.CancellationToken);
            Assert.Null(await host.OnUi(canvas => canvas.ScheduleTileLoad(Request())));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnclaimedBitmapIsDisposedEvenWhenDeliveryCompletes(bool postingFails)
    {
        await using var host = new CanvasHost();
        var bitmap = Signal<Bitmap>();
        using var source = new TestSource((_, _, _) => MakeBitmap(bitmap));
        Task job = await host.OnUi(canvas =>
        {
            canvas.Deliver = (_, _) => postingFails
                ? Task.FromException(new InvalidOperationException("Synthetic posting failure"))
                : Task.CompletedTask;
            canvas.SetSource(source);
            return Schedule(canvas);
        });
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await job.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        AssertBitmapDisposed(await bitmap.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        // An undelivered job does not permanently block the key.
        await host.OnUi(canvas => Assert.NotNull(canvas.ScheduleTileLoad(Request())));
    }

    [Fact]
    public async Task CurrentRenderFailureIsReportedAndCallbackFailurePreservesCacheOwnership()
    {
        await using var host = new CanvasHost();
        using var broken = new TestSource((_, _, _) => throw new InvalidOperationException("Synthetic render failure"));
        Task failed = await SetAndSchedule(host, broken);
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await failed.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal("Synthetic render failure", await host.OnUi(canvas => canvas.LastRenderError));

        var bitmap = Signal<Bitmap>();
        var callbackThrew = Signal<bool>();
        using var good = new TestSource((_, _, _) => MakeBitmap(bitmap));
        Task recovered = await host.OnUi(canvas =>
        {
            canvas.SetSource(good);
            InvalidateEventHandler onInvalidated = null!;
            onInvalidated = (_, _) =>
            {
                canvas.Invalidated -= onInvalidated;
                callbackThrew.SetResult(true);
                throw new InvalidOperationException("Synthetic callback failure");
            };
            canvas.Invalidated += onInvalidated;
            return Schedule(canvas);
        });
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await recovered.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await callbackThrew.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Bitmap cached = await bitmap.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(16, cached.Width);
        Assert.Null(await host.OnUi(canvas => canvas.ScheduleTileLoad(Request())));

        await host.OnUi(canvas => canvas.ClearSource());
        AssertBitmapDisposed(cached);
    }

    [Fact]
    public async Task VisibleFailureStaysSuppressedWhileNeighborRendersAndFitRetriesWithCacheIntact()
    {
        await using var host = new CanvasHost();
        int leftRenders = 0;
        int rightRenders = 0;
        int fail = 1;
        using var source = new TestSource((rect, size, _) =>
        {
            if (rect.X == 0)
            {
                Interlocked.Increment(ref leftRenders);
                if (Volatile.Read(ref fail) != 0)
                    throw new InvalidOperationException("Persistent left tile error.");

                return MakeColorTile(size, Color.Blue);
            }

            Interlocked.Increment(ref rightRenders);
            return MakeColorTile(size, Color.Lime);
        }, width: 1024, height: 512);

        Task[] jobs = await host.OnUi(canvas =>
        {
            canvas.ClientSize = new Size(1072, 560);
            canvas.SetSource(source);
            canvas.PaintFrame();
            return canvas.Loading.Values.ToArray();
        });
        Assert.Equal(2, jobs.Length);
        await RunOneAsync(host, jobs[0]);
        Assert.Equal(1, leftRenders);
        Assert.Equal(0, rightRenders);
        Assert.Equal("Persistent left tile error.", await host.OnUi(canvas => canvas.LastRenderError));
        await RunOneAsync(host, jobs[1]);

        await host.OnUi(canvas =>
        {
            canvas.ClientSize = new Size(1080, 560);
            canvas.PanFrame();
            canvas.WheelFrame(120);
            canvas.PaintFrame();
            canvas.PaintFrame(frame =>
            {
                Color error = frame.GetPixel(14, 56);
                Assert.True(error.R > error.G, $"Expected the visible error overlay, got {error}.");
                Assert.Equal(Color.Lime.ToArgb(), frame.GetPixel(800, 250).ToArgb());
            });
            Assert.Equal(1, canvas.FailedTileCount);
            Assert.Null(canvas.ScheduleTileLoad(Request()));
            Assert.Equal(0, host.Scheduler.QueuedCount);
        });

        Volatile.Write(ref fail, 0);
        Task retried = await host.OnUi(canvas =>
        {
            canvas.FitToView();
            Assert.Equal(0, canvas.FailedTileCount);
            canvas.PaintFrame();
            return Assert.Single(canvas.Loading).Value;
        });
        await RunOneAsync(host, retried);
        await host.OnUi(canvas => canvas.PaintFrame(frame =>
        {
            Assert.Null(canvas.LastRenderError);
            Assert.Equal(Color.White.ToArgb(), frame.GetPixel(14, 56).ToArgb());
            Assert.Equal(Color.Blue.ToArgb(), frame.GetPixel(200, 250).ToArgb());
            Assert.Equal(Color.Lime.ToArgb(), frame.GetPixel(800, 250).ToArgb());
            Assert.Equal(0, host.Scheduler.QueuedCount);
        }));
        Assert.Equal(2, leftRenders);
        Assert.Equal(1, rightRenders);
    }

    [Fact]
    public async Task ZoomCanRenderADifferentLevelWithoutResettingTheFailedKey()
    {
        await using var host = new CanvasHost();
        using var source = new TestSource((_, size, _) => size.Width == 64
            ? throw new InvalidOperationException("Preview level error.")
            : MakeColorTile(size, Color.Lime));
        Task failed = await host.OnUi(canvas =>
        {
            canvas.ClientSize = new Size(112, 112);
            canvas.SetSource(source);
            canvas.PaintFrame();
            return Assert.Single(canvas.Loading).Value;
        });
        await RunOneAsync(host, failed);

        Task otherLevel = await host.OnUi(canvas =>
        {
            canvas.SetZoom100();
            canvas.PaintFrame();
            return Assert.Single(canvas.Loading).Value;
        });
        await RunOneAsync(host, otherLevel);

        await host.OnUi(canvas =>
        {
            canvas.PaintFrame(frame => Assert.Equal(Color.Lime.ToArgb(), frame.GetPixel(14, 56).ToArgb()));
            for (int step = 0; step < 4; step++)
                canvas.WheelFrame(-120);
            canvas.PaintFrame(frame =>
            {
                Color error = frame.GetPixel(14, 56);
                Assert.True(error.R > error.G, $"Expected the failed level's error overlay, got {error}.");
            });
            Assert.Equal(1, canvas.FailedTileCount);
            Assert.Equal(0, host.Scheduler.QueuedCount);
        });
    }

    [Fact]
    public async Task FailureBudgetStaysAt96WhenAnotherRunningWorkerFails()
    {
        await using var host = new CanvasHost();
        var firstEntered = Signal<bool>();
        var secondEntered = Signal<bool>();
        var releaseFirst = host.CreateGate();
        var releaseSecond = host.CreateGate();
        CancellationToken testToken = TestContext.Current.CancellationToken;
        using var source = new TestSource((rect, size, _) =>
        {
            if (rect.X == 0)
                return MakeColorTile(size, Color.Lime);
            if (rect.X == 96 * 16)
            {
                firstEntered.SetResult(true);
                releaseFirst.Task.WaitAsync(Timeout, testToken).GetAwaiter().GetResult();
            }
            if (rect.X == 97 * 16)
            {
                secondEntered.SetResult(true);
                releaseSecond.Task.WaitAsync(Timeout, testToken).GetAwaiter().GetResult();
            }

            throw new InvalidOperationException("Persistent tile error.");
        }, width: 1024, height: 512);
        Task cached = await host.OnUi(canvas =>
        {
            canvas.ClientSize = new Size(1072, 560);
            canvas.SetSource(source);
            return Schedule(canvas);
        });
        await RunOneAsync(host, cached);
        for (int index = 1; index <= 95; index++)
        {
            Task failure = await host.OnUi(canvas => Schedule(canvas, index));
            await RunOneAsync(host, failure);
        }

        var (firstJob, secondJob) = await host.OnUi(canvas =>
        {
            Assert.Equal(95, canvas.FailedTileCount);
            return (Schedule(canvas, 96), Schedule(canvas, 97));
        });
        Task first = host.Scheduler.RunNext();
        Task second = host.Scheduler.RunNext();
        await Task.WhenAll(firstEntered.Task, secondEntered.Task).WaitAsync(Timeout, testToken);
        releaseFirst.SetResult();
        await Task.WhenAll(first, firstJob).WaitAsync(Timeout, testToken);
        await host.OnUi(canvas =>
        {
            Assert.Equal(96, canvas.FailedTileCount);
            Assert.Null(canvas.ScheduleTileLoad(Request(98)));
        });
        releaseSecond.SetResult();
        await Task.WhenAll(second, secondJob).WaitAsync(Timeout, testToken);

        await host.OnUi(canvas =>
        {
            Assert.Equal(96, canvas.FailedTileCount);
            Assert.Null(canvas.ScheduleTileLoad(Request(98)));
            // A key already in the cache still draws even while all new loads are paused.
            canvas.PaintFrame(frame => Assert.Equal(Color.Lime.ToArgb(), frame.GetPixel(200, 250).ToArgb()));
            Assert.Equal(0, host.Scheduler.QueuedCount);
        });
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task CanceledOrUndeliveredRenderDoesNotInvalidateOrBlockTheKey(bool cancelRender, bool faultDelivery)
    {
        await using var host = new CanvasHost();
        int renders = 0;
        int deliveries = 0;
        int invalidations = 0;
        using var source = new TestSource((_, size, _) =>
        {
            if (Interlocked.Increment(ref renders) != 1)
                return new Bitmap(size.Width, size.Height);
            if (cancelRender)
                throw new OperationCanceledException("Synthetic render cancellation.");

            throw new InvalidOperationException("Synthetic render error without delivery.");
        });
        Task failed = await host.OnUi(canvas =>
        {
            canvas.SetSource(source);
            canvas.Invalidated += (_, _) => invalidations++;
            canvas.Deliver = (_, _) =>
            {
                Interlocked.Increment(ref deliveries);
                return faultDelivery
                    ? Task.FromException(new InvalidOperationException("Synthetic dispatch failure."))
                    : Task.CompletedTask;
            };
            return Schedule(canvas);
        });
        await RunOneAsync(host, failed);

        Task recovered = await host.OnUi(canvas =>
        {
            Assert.Equal(0, invalidations);
            Assert.Equal(cancelRender ? 0 : 1, deliveries);
            Assert.Equal(0, canvas.FailedTileCount);
            Assert.Null(canvas.LastRenderError);
            Assert.Equal(0, host.Scheduler.QueuedCount);
            canvas.Deliver = null;
            return Schedule(canvas);
        });
        await RunOneAsync(host, recovered);
        Assert.Equal(2, renders);
        Assert.Null(await host.OnUi(canvas => canvas.ScheduleTileLoad(Request())));
    }

    [Theory]
    [InlineData("fit")]
    [InlineData("handle")]
    [InlineData("source")]
    public async Task RecoveryClearsFailureStateAndRejectsLateFailures(string recovery)
    {
        await using var host = new CanvasHost();
        var pendingCallback = Signal<Action>();
        var finishDelivery = host.CreateGate();
        using var source = new TestSource((_, _, _) => throw new InvalidOperationException("Old render failure."));
        using var newSource = new TestSource();
        Task failed = await SetAndSchedule(host, source);
        await RunOneAsync(host, failed);

        Task lateJob = await host.OnUi(canvas =>
        {
            canvas.ClientSize = new Size(176, 176);
            Assert.Equal(1, canvas.FailedTileCount);
            canvas.Deliver = (callback, _) =>
            {
                pendingCallback.SetResult(callback);
                return finishDelivery.Task;
            };
            return Schedule(canvas, 1);
        });
        await host.Scheduler.RunNext().WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Action stale = await pendingCallback.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Task retried = await host.OnUi(canvas =>
        {
            switch (recovery)
            {
                case "fit": canvas.FitToView(); break;
                case "handle": canvas.RecreateWindow(); break;
                case "source": canvas.SetSource(newSource); break;
                default: throw new ArgumentOutOfRangeException(nameof(recovery));
            }

            canvas.Deliver = null;
            stale();
            Assert.Equal(0, canvas.FailedTileCount);
            Assert.Null(canvas.LastRenderError);
            return Schedule(canvas, 1);
        });
        finishDelivery.SetResult();
        await lateJob.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await RunOneAsync(host, retried);
    }

    private static async Task RunOneAsync(CanvasHost host, Task worker)
    {
        var token = TestContext.Current.CancellationToken;
        await host.Scheduler.RunNext().WaitAsync(Timeout, token);
        await worker.WaitAsync(Timeout, token);
    }

    private static Bitmap MakeColorTile(Size size, Color color)
    {
        var bitmap = new Bitmap(size.Width, size.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    private static TestSource BlockedSource(TaskCompletionSource release, TaskCompletionSource<CancellationToken> entered) =>
        new((_, size, token) =>
        {
            entered.SetResult(token);
            release.Task.WaitAsync(Timeout).GetAwaiter().GetResult();
            return new Bitmap(size.Width, size.Height);
        });

    private static Task<Task> SetAndSchedule(CanvasHost host, TestSource source) =>
        host.OnUi(canvas =>
        {
            canvas.SetSource(source);
            return Schedule(canvas);
        });

    private static ImageEditorCanvas.TileRequest Request(int index = 0) =>
        new(new ImageEditorCanvas.TileKey(1, index, 0), new Rectangle(index * 16, 0, 16, 16), 0);

    private static Task Schedule(TestCanvas canvas, int index = 0) =>
        Assert.IsAssignableFrom<Task>(canvas.ScheduleTileLoad(Request(index)));

    private static TaskCompletionSource<T> Signal<T>() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Bitmap MakeBitmap(TaskCompletionSource<Bitmap> created)
    {
        var bitmap = new Bitmap(16, 16);
        created.SetResult(bitmap);
        return bitmap;
    }

    private static void AssertBitmapDisposed(Bitmap bitmap) =>
        Assert.Throws<ArgumentException>(() => bitmap.GetPixel(0, 0));

    private sealed class TestSource(
        Func<Rectangle, Size, CancellationToken, Bitmap>? render = null, int width = 128, int height = 128)
        : IRasterImageSource
    {
        public string SourcePath => "synthetic";
        public int Width => width;
        public int Height => height;
        public float DpiX => 96;
        public float DpiY => 96;
        public bool DpiWasAssumed => false;
        public string DpiInfo => "Synthetic source";
        public Bitmap RenderRegion(Rectangle sourceRectangle, Size outputSize, CancellationToken cancellationToken = default) =>
            render?.Invoke(sourceRectangle, outputSize, cancellationToken) ?? new Bitmap(outputSize.Width, outputSize.Height);
        public void Dispose() { }
    }

    private sealed class TestCanvas(ManualTileScheduler scheduler) : ImageEditorCanvas(scheduler)
    {
        public Func<Action, CancellationToken, Task>? Deliver;
        public string? LastRenderError =>
            (string?)typeof(ImageEditorCanvas).GetField("_lastRenderError", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(this);
        public SemaphoreSlim TileSemaphore =>
            (SemaphoreSlim)typeof(ImageEditorCanvas).GetField("_tileSemaphore", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(this)!;
        private object Generation =>
            typeof(ImageEditorCanvas).GetField("_tileGeneration", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(this)!;
        public Dictionary<TileKey, Task> Loading
        {
            get
            {
                object generation = Generation;
                return (Dictionary<TileKey, Task>)generation.GetType().GetProperty("Loading")!.GetValue(generation)!;
            }
        }
        public int FailedTileCount
        {
            get
            {
                object generation = Generation;
                return ((HashSet<TileKey>)generation.GetType().GetProperty("Failed")!.GetValue(generation)!).Count;
            }
        }

        public void PaintFrame(Action<Bitmap>? inspect = null)
        {
            using var frame = new Bitmap(ClientSize.Width, ClientSize.Height);
            using Graphics graphics = Graphics.FromImage(frame);
            graphics.Clear(Color.White);
            using var args = new PaintEventArgs(graphics, ClientRectangle);
            base.OnPaint(args);
            inspect?.Invoke(frame);
        }

        public void PanFrame()
        {
            base.OnMouseDown(new MouseEventArgs(MouseButtons.Middle, 1, 200, 150, 0));
            base.OnMouseMove(new MouseEventArgs(MouseButtons.Middle, 1, 208, 155, 0));
            base.OnMouseUp(new MouseEventArgs(MouseButtons.Middle, 1, 208, 155, 0));
        }

        public void WheelFrame(int delta) =>
            base.OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, ClientSize.Width / 2, ClientSize.Height / 2, delta));

        public Task InvokeTile(Action callback, CancellationToken token) => base.DispatchTileAsync(callback, token);
        internal override Task DispatchTileAsync(Action callback, CancellationToken token) =>
            Deliver?.Invoke(callback, token) ?? InvokeTile(callback, token);
        public void RecreateWindow() => RecreateHandle();
        protected override void OnPaint(PaintEventArgs e) { } // Tests schedule specific tiles.
    }

    private sealed class ManualTileScheduler : TaskScheduler
    {
        private readonly ConcurrentQueue<Task> _queue = new();
        public int QueuedCount => _queue.Count;
        protected override IEnumerable<Task> GetScheduledTasks() => _queue.ToArray();
        protected override void QueueTask(Task task) => _queue.Enqueue(task);
        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        public Task RunNext()
        {
            Assert.True(_queue.TryDequeue(out Task? next), "Expected a queued tile worker.");
            return Task.Run(() => TryExecuteTask(next));
        }

        public async Task DrainAsync()
        {
            while (_queue.TryDequeue(out Task? next))
                await Task.Run(() => TryExecuteTask(next)).WaitAsync(Timeout);
        }
    }

    private sealed class CanvasHost : IAsyncDisposable
    {
        private readonly TaskCompletionSource<(Control Dispatcher, TestCanvas Canvas)> _ready =
            Signal<(Control, TestCanvas)>();
        private readonly TaskCompletionSource<bool> _stopped = Signal<bool>();
        private readonly List<TaskCompletionSource> _gates = new();
        private readonly Thread _thread;
        public ManualTileScheduler Scheduler { get; } = new();

        public CanvasHost()
        {
            _thread = new Thread(RunMessageLoop) { IsBackground = true };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        public TaskCompletionSource CreateGate()
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _gates.Add(gate);
            return gate;
        }

        public Task OnUi(Action<TestCanvas> action) => OnUi(canvas =>
        {
            action(canvas);
            return true;
        });

        public async Task<T> OnUi<T>(Func<TestCanvas, T> action)
        {
            var (dispatcher, canvas) = await _ready.Task.WaitAsync(Timeout);
            using var timeout = new CancellationTokenSource(Timeout);
            return await dispatcher.InvokeAsync(() => action(canvas), timeout.Token).WaitAsync(Timeout);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (TaskCompletionSource gate in _gates)
                gate.TrySetResult();

            try
            {
                Task cleanup = await OnUi(canvas =>
                {
                    canvas.Dispose();
                    return canvas.TileShutdownCompletion;
                });
                await Scheduler.DrainAsync();
                await cleanup.WaitAsync(Timeout);
            }
            finally
            {
                if (!_stopped.Task.IsCompleted)
                    await OnUi(_ => Application.ExitThread());
                await _stopped.Task.WaitAsync(Timeout);
                Assert.True(_thread.Join(Timeout), "The canvas STA thread did not exit.");
            }
        }

        private void RunMessageLoop()
        {
            try
            {
                using var dispatcher = new Control();
                using var canvas = new TestCanvas(Scheduler);
                _ = dispatcher.Handle;
                _ = canvas.Handle;
                _ready.SetResult((dispatcher, canvas));
                Application.Run();
            }
            catch (Exception ex)
            {
                _ready.TrySetException(ex);
                _stopped.TrySetException(ex);
            }
            finally
            {
                _stopped.TrySetResult(true);
            }
        }
    }
}
