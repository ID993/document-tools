using System.Drawing;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class PdfiumSmokeTests
{
    [Fact]
    public void EditorRendersSyntheticPdfPage()
    {
        using var files = new TestFiles();
        using var document = EditorDocumentFactory.Open(files.CreatePdf());
        Assert.Equal(1, document.PageCount);

        using var page = document.OpenPage(0);
        var size = new Size(64, 64);
        using var rendered = page.RenderRegion(
            new Rectangle(0, 0, page.Width, page.Height), size, TestContext.Current.CancellationToken);

        Assert.Equal(size, rendered.Size);
        Color center = rendered.GetPixel(32, 32);
        Assert.True(center.B > 200 && center.R < 50 && center.G < 50, $"Expected a blue center, got {center}.");
    }
}
