using System.Drawing;
using System.Drawing.Imaging;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class PdfiumSynchronizationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("Runtime initialization")]
    [InlineData("Document open")]
    [InlineData("Page open")]
    [InlineData("Page construction")]
    [InlineData("Rendering")]
    [InlineData("Page disposal")]
    [InlineData("Document disposal")]
    public async Task OperationWaitsForProcessWideMonitor(string operation)
    {
        using var files = new TestFiles();
        using var first = new PdfEditorDocumentSource(files.CreatePdf("first.pdf"));
        using var second = new PdfEditorDocumentSource(files.CreatePdf("second.pdf"));
        using var page = second.OpenPage(0);
        string anotherPath = files.CreatePdf("another.pdf");
        var token = TestContext.Current.CancellationToken;

        await RunWhileMonitorIsHeld(() =>
        {
            switch (operation)
            {
                case "Runtime initialization":
                    PdfiumRuntime.EnsureInitialized();
                    break;
                case "Document open":
                    using (var document = new PdfEditorDocumentSource(anotherPath))
                        Assert.Equal(1, document.PageCount);
                    break;
                case "Page open":
                    using (var opened = second.OpenPage(0))
                        Assert.True(opened.Width > 0);
                    break;
                case "Page construction":
                    using (var opened = new PdfPageRasterImageSource(second, 0))
                        Assert.True(opened.Width > 0);
                    break;
                case "Rendering":
                    using (var rendered = Render(page, token))
                        Assert.Equal(new Size(32, 24), rendered.Size);
                    break;
                case "Page disposal":
                    page.Dispose();
                    break;
                case "Document disposal":
                    second.Dispose();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        });

        // The worker has exited before this independent document uses PDFium.
        using var remainingPage = first.OpenPage(0);
        using var remainingImage = Render(remainingPage, token);
        Assert.Equal(Color.Blue.ToArgb(), remainingImage.GetPixel(16, 12).ToArgb());
    }

    [Fact]
    public async Task CancelWhileWaitingPreventsRenderingAfterMonitorIsReleased()
    {
        using var files = new TestFiles();
        using var document = new PdfEditorDocumentSource(files.CreatePdf());
        using var page = document.OpenPage(0);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunWhileMonitorIsHeld(
            () =>
            {
                using var unused = Render(page, cancellation.Token);
            },
            cancellation.Cancel));

        using var rendered = Render(page, TestContext.Current.CancellationToken);
        Assert.Equal(Color.Blue.ToArgb(), rendered.GetPixel(16, 12).ToArgb());
    }

    [Fact]
    public void ParentDisposalClosesEveryOpenPageAndBlocksNewPages()
    {
        using var files = new TestFiles();
        string path = files.CreatePdf();
        using var document = new PdfEditorDocumentSource(path);
        using var first = document.OpenPage(0);
        using var second = new PdfPageRasterImageSource(document, 0);
        var token = TestContext.Current.CancellationToken;

        document.Dispose();
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.OpenPage(0));
        Assert.Throws<ObjectDisposedException>(() => new PdfPageRasterImageSource(document, 0));
        Assert.Throws<ObjectDisposedException>(() => Render(first, token));
        Assert.Throws<ObjectDisposedException>(() => Render(second, token));
        first.Dispose();
        second.Dispose();

        using var reopened = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(reopened.Length > 0);
    }

    [Fact]
    public void PageDisposalIsIdempotentAndDoesNotCloseSiblingPages()
    {
        using var files = new TestFiles();
        using var document = new PdfEditorDocumentSource(files.CreatePdf());
        using var first = document.OpenPage(0);
        using var second = document.OpenPage(0);
        var token = TestContext.Current.CancellationToken;

        first.Dispose();
        first.Dispose();

        Assert.Throws<ObjectDisposedException>(() => Render(first, token));
        using var rendered = Render(second, token);
        Assert.Equal(Color.Blue.ToArgb(), rendered.GetPixel(16, 12).ToArgb());
    }

    [Fact]
    public void RenderedCropRetainsItsPixelsAndMetadataAfterOwnerDisposal()
    {
        using var files = new TestFiles();
        using var document = new PdfEditorDocumentSource(files.CreatePdf());
        using var page = document.OpenPage(0);
        var source = new Rectangle(page.Width / 3, page.Height / 3, page.Width / 6, page.Height / 6);
        var size = new Size(31, 23);
        using var crop = page.RenderRegion(source, size, TestContext.Current.CancellationToken);

        document.Dispose();

        Assert.Equal(size, crop.Size);
        Assert.Equal(PixelFormat.Format32bppArgb, crop.PixelFormat);
        Assert.Equal(300f, crop.HorizontalResolution);
        Assert.Equal(300f, crop.VerticalResolution);
        Assert.Equal(Color.Blue.ToArgb(), crop.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), crop.GetPixel(30, 22).ToArgb());
    }

    [Fact]
    public void FailedOpenDoesNotRetainTheFileOrPreventLaterRendering()
    {
        using var files = new TestFiles();
        string invalid = files.PathFor("invalid.pdf");
        File.WriteAllText(invalid, "This fixture is not a PDF.");

        Assert.Throws<InvalidOperationException>(() => new PdfEditorDocumentSource(invalid));
        using (var reopened = File.Open(invalid, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.True(reopened.Length > 0);

        using var document = new PdfEditorDocumentSource(files.CreatePdf());
        Assert.Throws<InvalidOperationException>(() => new PdfPageRasterImageSource(document, document.PageCount));
        using var page = document.OpenPage(0);
        using var rendered = Render(page, TestContext.Current.CancellationToken);
        Assert.Equal(Color.Blue.ToArgb(), rendered.GetPixel(16, 12).ToArgb());
    }

    private static Bitmap Render(IRasterImageSource page, CancellationToken token) =>
        page.RenderRegion(new Rectangle(0, 0, page.Width, page.Height), new Size(32, 24), token);

    private static async Task RunWhileMonitorIsHeld(Action operation, Action? whileWaiting = null)
    {
        // The test holds only the managed monitor. No native call runs on the holder.
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            ready.SetResult();
            try
            {
                operation();
                finished.SetResult();
            }
            catch (Exception ex)
            {
                finished.SetException(ex);
            }
        }) { IsBackground = true };

        bool observedWaiting;
        try
        {
            lock (PdfiumRuntime.SyncRoot)
            {
                worker.Start();
                // Observe a signaled worker reaching a blocked state while the monitor is held.
                // A completion before release indicates the production call did not wait.
                observedWaiting = SpinWait.SpinUntil(
                    () => ready.Task.IsCompleted && (finished.Task.IsCompleted
                        || (worker.ThreadState & ThreadState.WaitSleepJoin) != 0),
                    Timeout) && !finished.Task.IsCompleted;

                if (observedWaiting)
                    whileWaiting?.Invoke();
            }
        }
        finally
        {
            // Release the monitor before waiting for the worker, even when an assertion fails.
            if (!worker.Join(Timeout))
                throw new TimeoutException("The PDFium test worker did not finish after releasing the monitor.");
        }

        Assert.True(observedWaiting, "The operation did not wait for the process-wide PDFium monitor.");
        await finished.Task.WaitAsync(Timeout);
    }
}
