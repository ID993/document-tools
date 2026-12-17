using System.Collections.Concurrent;
using System.Drawing;
using WatermarkApp;
using WatermarkApp.Controls;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class EditorExportLifecycleTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseAndOverlappingExportAreRejectedUntilWorkerCompletes(bool fail)
    {
        using var files = new TestFiles();
        string output = files.PathFor("crop.pdf");
        var document = new TestDocument(files.PathFor("source.pdf")) { FailExport = fail };
        await using var host = new EditorHost(document);

        Task export = await host.OnUi(editor => editor.Export(() => (output, false)));
        await document.Entered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await host.OnUi(editor =>
        {
            Assert.False(editor.SaveButton.Enabled);
            editor.Press(Keys.Control | Keys.S);
            int overlappingAttempts = 0;
            Task overlapping = editor.Export(() =>
            {
                overlappingAttempts++;
                return (null, false);
            });
            Assert.True(overlapping.IsCompletedSuccessfully);
            Assert.Equal(0, overlappingAttempts);
            editor.Close();
            Assert.False(editor.IsDisposed);
            Assert.Contains(editor.ControlsOfType<Label>(), label => label.Text.StartsWith("Pričekaj"));
            Assert.True(editor.RequestClose(CloseReason.FormOwnerClosing));
            Assert.True(editor.RequestClose(CloseReason.ApplicationExitCall));
            Assert.Empty(editor.Notifications);
        });
        Assert.False(export.IsCompleted);

        document.Release.TrySetResult();
        await export.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await host.OnUi(editor =>
        {
            Assert.False(editor.IsDisposed);
            Assert.True(editor.SaveButton.Enabled);
            Assert.Equal(fail ? MessageBoxIcon.Error : MessageBoxIcon.Information, Assert.Single(editor.Notifications));
            Assert.Equal(!fail, editor.ControlsOfType<Label>().Any(label => label.Text.Contains("✓ obrađena")));
            editor.Close();
            Assert.True(editor.IsDisposed);
        });
        Assert.Equal(1, document.ExportCount);
        if (fail)
            Assert.False(File.Exists(output));
        else
            TestFiles.AssertReadablePdf(output);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReservationIsRestoredAfterDialogCancellationOrSetupFailure(bool fail)
    {
        using var files = new TestFiles();
        var document = new TestDocument(files.PathFor("source.pdf"));
        await using var host = new EditorHost(document);

        bool disabledDuringSelection = false;
        bool closeVetoed = false;
        int overlappingAttempts = 0;
        await (await host.OnUi(editor => editor.Export(() =>
        {
            disabledDuringSelection = !editor.SaveButton.Enabled;
            closeVetoed = editor.RequestClose(CloseReason.UserClosing);
            _ = editor.Export(() =>
            {
                overlappingAttempts++;
                return (null, false);
            });
            if (fail)
                throw new IOException("Synthetic setup failure.");

            return (null, false);
        }))).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.True(disabledDuringSelection);
        Assert.True(closeVetoed);
        Assert.Equal(0, overlappingAttempts);
        await host.OnUi(editor =>
        {
            Assert.True(editor.SaveButton.Enabled);
            Assert.True(editor.FolderList.Enabled);
            if (fail)
                Assert.Equal(MessageBoxIcon.Error, Assert.Single(editor.Notifications));
            else
                Assert.Empty(editor.Notifications);

            int subsequentAttempts = 0;
            Task subsequent = editor.Export(() =>
            {
                subsequentAttempts++;
                return (null, false);
            });
            Assert.True(subsequent.IsCompletedSuccessfully);
            Assert.Equal(1, subsequentAttempts);
            Assert.False(editor.RequestClose(CloseReason.UserClosing));
        });
        Assert.Equal(0, document.ExportCount);
    }

    [Fact]
    public async Task NavigationAndOpeningLeaveSelectionAndProcessedMarkersIntact()
    {
        using var files = new TestFiles();
        string folder = files.PathFor("documents");
        Directory.CreateDirectory(folder);
        string source = files.CreatePdf("documents/first.pdf");
        files.CreatePdf("documents/second.pdf");
        string other = files.CreatePdf("other.pdf");
        string output = files.PathFor("crop.pdf");
        var document = new TestDocument(source);
        await using var host = new EditorHost(document, folder);

        document.Release.TrySetResult();
        Task export = await host.OnUi(editor => editor.Export(() => (output, false)));
        await export.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await host.OnUi(editor =>
        {
            editor.Show();
            string[] entries = editor.FolderList.Items.Cast<string>().ToArray();
            Assert.Equal(2, entries.Length);
            Assert.StartsWith("✓", entries[0]);
            Assert.Equal(0, editor.FolderList.SelectedIndex);
            Assert.True(editor.Button("Datoteka →").Enabled);
            Assert.True(editor.Button("Stranica →").Enabled);

            bool listDisabled = false;
            int openAttempts = 0;
            Task reserved = editor.Export(() =>
            {
                listDisabled = !editor.FolderList.Enabled;
                editor.Button("Datoteka →").PerformClick();
                editor.Button("Stranica →").PerformClick();
                editor.Press(Keys.PageDown);
                editor.Drop(other);
                editor.Drop(Path.GetDirectoryName(other)!);
                editor.OpenDocument(other, 0, path =>
                {
                    openAttempts++;
                    return EditorDocumentFactory.Open(path);
                });
                return (null, false);
            });

            Assert.True(reserved.IsCompletedSuccessfully);
            Assert.True(listDisabled);
            Assert.Equal(0, openAttempts);
            Assert.Equal(entries, editor.FolderList.Items.Cast<string>().ToArray());
            Assert.Equal(0, editor.FolderList.SelectedIndex);
            Assert.Contains(editor.ControlsOfType<Label>(), label => label.Text == "Datoteka: 1 / 2");
            Assert.Contains(editor.ControlsOfType<Label>(), label => label.Text == "Stranica: 1 / 2   ✓ obrađena");
            Assert.Equal(MessageBoxIcon.Information, Assert.Single(editor.Notifications));

            editor.Button("Datoteka →").PerformClick();
            Assert.Equal(1, editor.FolderList.SelectedIndex);
            Assert.Contains(editor.ControlsOfType<Label>(), label => label.Text == "Datoteka: 2 / 2");
        });
        Assert.Equal(1, document.PagesOpened);
        Assert.Equal(1, document.ExportCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposalBeforeWorkerStartsPreventsExportAndCompletionFeedback(bool duringPreparation)
    {
        using var files = new TestFiles();
        string output = files.PathFor("crop.pdf");
        var document = new TestDocument(files.PathFor("source.pdf"));
        await using var host = new EditorHost(document);

        await (await host.OnUi(editor =>
        {
            if (duringPreparation)
            {
                Label status = Assert.Single(editor.ControlsOfType<Label>(),
                    label => label.Text.StartsWith("Datoteka je otvorena."));
                status.TextChanged += (_, _) => editor.Dispose();
            }

            return editor.Export(() =>
            {
                if (!duringPreparation)
                    editor.Dispose();
                return (output, false);
            });
        })).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        await host.OnUi(editor =>
        {
            Assert.True(editor.IsDisposed);
            Assert.Empty(editor.Notifications);
        });
        Assert.Equal(0, document.ExportCount);
        Assert.Equal(new[] { "source", "document" }, document.DisposalOrder.ToArray());
        Assert.False(File.Exists(output));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DirectDisposalDefersResourceCleanupUntilExportEnds(bool stopMessageLoop, bool fail)
    {
        using var files = new TestFiles();
        string output = files.PathFor("crop.pdf");
        var document = new TestDocument(files.PathFor("source.pdf")) { FailExport = fail };
        await using var host = new EditorHost(document);

        Task export = await host.OnUi(editor => editor.Export(() => (output, false)));
        await document.Entered.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var lateUpdates = new ConcurrentQueue<string>();
        TestEditor disposedEditor = await host.OnUi(editor =>
        {
            Label status = Assert.Single(editor.ControlsOfType<Label>(),
                label => label.Text.StartsWith("Spremam izrez"));
            Label page = Assert.Single(editor.ControlsOfType<Label>(),
                label => label.Text.StartsWith("Stranica:"));
            editor.Dispose();
            editor.Dispose();
            status.TextChanged += (_, _) => lateUpdates.Enqueue(status.Text);
            page.TextChanged += (_, _) => lateUpdates.Enqueue(page.Text);
            Assert.True(editor.IsDisposed);
            Assert.Empty(document.DisposalOrder);
            Assert.Empty(editor.Notifications);
            return editor;
        });

        if (stopMessageLoop)
            await host.StopAsync();

        document.Release.TrySetResult();
        await document.Disposed.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        if (!stopMessageLoop)
            await export.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.Empty(disposedEditor.Notifications);
        Assert.Empty(lateUpdates);
        Assert.Equal(new[] { "source", "document" }, document.DisposalOrder.ToArray());
        if (fail)
            Assert.False(File.Exists(output));
        else
            TestFiles.AssertReadablePdf(output);
        files.AssertNoTemporaryFiles();
    }

    private sealed class TestEditor : EditorForm
    {
        public ConcurrentQueue<MessageBoxIcon> Notifications { get; } = new();
        public Button SaveButton => Button("Spremi izrez kao... (Ctrl+S)");
        public ListBox FolderList => ControlsOfType<ListBox>().Single();

        public Task Export(Func<(string?, bool)> selectDestination) =>
            SaveAsAsync(_ => selectDestination(), (_, _, icon) => Notifications.Enqueue(icon));

        public void Press(Keys key) => OnKeyDown(new KeyEventArgs(key));

        public void Drop(string path)
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            OnDragDrop(new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy));
        }

        public bool RequestClose(CloseReason reason)
        {
            var args = new FormClosingEventArgs(reason, false);
            OnFormClosing(args);
            return args.Cancel;
        }

        public Button Button(string text) => ControlsOfType<Button>().Single(button => button.Text == text);

        public IEnumerable<T> ControlsOfType<T>() where T : Control => Descendants(this).OfType<T>();

        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control descendant in Descendants(child))
                    yield return descendant;
            }
        }
    }

    private sealed class TestDocument(string path) : IEditorDocumentSource
    {
        public string SourcePath => path;
        public string DisplayName => Path.GetFileName(path);
        public int PageCount => 2;
        public string FormatDescription => "Synthetic raster";
        public bool FailExport { get; init; }
        public int PagesOpened { get; private set; }
        public int ExportCount => Volatile.Read(ref _exportCount);
        public ConcurrentQueue<string> DisposalOrder { get; } = new();
        public TaskCompletionSource Entered { get; } = Signal();
        public TaskCompletionSource Release { get; } = Signal();
        public TaskCompletionSource Disposed { get; } = Signal();

        private int _exportCount;

        public IRasterImageSource OpenPage(int pageIndex)
        {
            PagesOpened++;
            return new TestRasterSource(this);
        }

        public void Dispose()
        {
            DisposalOrder.Enqueue("document");
            Disposed.TrySetResult();
        }

        private sealed class TestRasterSource(TestDocument document) : IRasterImageSource
        {
            public string SourcePath => document.SourcePath;
            public int Width => 100;
            public int Height => 100;
            public float DpiX => 300;
            public float DpiY => 300;
            public bool DpiWasAssumed => false;
            public string DpiInfo => "300 DPI";

            public Bitmap RenderRegion(Rectangle sourceRectangle, Size outputSize, CancellationToken cancellationToken)
            {
                // The Canvas supplies a generation token. Save As uses the exporter's default token.
                if (!cancellationToken.CanBeCanceled)
                {
                    Interlocked.Increment(ref document._exportCount);
                    document.Entered.TrySetResult();
                    document.Release.Task.WaitAsync(Timeout).GetAwaiter().GetResult();
                    if (!document.DisposalOrder.IsEmpty)
                        throw new ObjectDisposedException(nameof(TestRasterSource));
                    if (document.FailExport)
                        throw new IOException("Synthetic render failure.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                return new Bitmap(outputSize.Width, outputSize.Height);
            }

            public void Dispose() => document.DisposalOrder.Enqueue("source");
        }
    }

    private sealed class EditorHost : IAsyncDisposable
    {
        private readonly TestDocument _document;
        private readonly Thread _thread;
        private readonly TaskCompletionSource<(Control Dispatcher, TestEditor Editor)> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopped = Signal();

        public EditorHost(TestDocument document, string? folder = null)
        {
            _document = document;
            _thread = new Thread(() => RunMessageLoop(folder)) { IsBackground = true };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        public Task OnUi(Action<TestEditor> action) => OnUi(editor =>
        {
            action(editor);
            return true;
        });

        public async Task<T> OnUi<T>(Func<TestEditor, T> action)
        {
            var (dispatcher, editor) = await _ready.Task.WaitAsync(Timeout);
            using var timeout = new CancellationTokenSource(Timeout);
            return await dispatcher.InvokeAsync(() => action(editor), timeout.Token).WaitAsync(Timeout);
        }

        public async Task StopAsync()
        {
            if (!_stopped.Task.IsCompleted)
                await OnUi(_ => Application.ExitThread());
            await _stopped.Task.WaitAsync(Timeout);
            Assert.True(_thread.Join(Timeout), "The Editor STA thread did not exit.");
        }

        public async ValueTask DisposeAsync()
        {
            _document.Release.TrySetResult();
            try
            {
                await StopAsync();
            }
            finally
            {
                await _document.Disposed.Task.WaitAsync(Timeout);
            }
        }

        private void RunMessageLoop(string? folder)
        {
            try
            {
                using var dispatcher = new Control();
                using var editor = new TestEditor { ShowInTaskbar = false, Opacity = 0 };
                _ = dispatcher.Handle;
                _ = editor.Handle;
                if (folder is not null)
                    editor.Drop(folder);
                editor.OpenDocument(_document.SourcePath, 0, _ => _document);
                editor.ControlsOfType<ImageEditorCanvas>().Single().SetCropRectangle(new Rectangle(0, 0, 50, 50));
                _ready.SetResult((dispatcher, editor));
                Application.Run();
            }
            catch (Exception ex)
            {
                _ready.TrySetException(ex);
                _stopped.TrySetException(ex);
            }
            finally
            {
                _stopped.TrySetResult();
            }
        }
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
