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

    private sealed class TestSource(Func<Rectangle, Size, CancellationToken, Bitmap>? render = null) : IRasterImageSource
    {
        public string SourcePath => "synthetic";
        public int Width => 128;
        public int Height => 128;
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
        public Task InvokeTile(Action callback, CancellationToken token) => base.DispatchTileAsync(callback, token);
        internal override Task DispatchTileAsync(Action callback, CancellationToken token) =>
            Deliver?.Invoke(callback, token) ?? InvokeTile(callback, token);
        public void RecreateWindow() => RecreateHandle();
        protected override void OnPaint(PaintEventArgs e) { } // Tests schedule specific tiles.
    }

    private sealed class ManualTileScheduler : TaskScheduler
    {
        private readonly ConcurrentQueue<Task> _queue = new();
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
