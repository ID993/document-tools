using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using WatermarkApp.Models;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

internal sealed class TestFiles : IDisposable
{
    private const string Prefix = "documenttools-tests-";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory(Prefix);

    public string PathFor(string relativePath)
    {
        string path = Path.GetFullPath(relativePath, _root.FullName);
        string rootWithSeparator = _root.FullName + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Fixture paths must stay inside the test directory.", nameof(relativePath));

        return path;
    }

    public string CreatePdf(string name = "source.pdf")
    {
        string path = PathFor(name);
        using var document = new PdfDocument();
        PdfPage page = document.AddPage();
        using (var graphics = XGraphics.FromPdfPage(page))
        {
            double width = page.Width.Point;
            double height = page.Height.Point;
            graphics.DrawRectangle(XBrushes.Blue, width / 4, height / 4, width / 2, height / 2);
        }

        document.Save(path);
        return path;
    }

    public GdiRasterImageSource CreateRasterSource()
    {
        string path = PathFor("source.jpg");
        using var bitmap = new Bitmap(100, 100);
        bitmap.SetResolution(300, 300);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.Clear(Color.DarkBlue);
        bitmap.Save(path, ImageFormat.Jpeg);
        return new GdiRasterImageSource(path);
    }

    public static void SaveCrop(
        IRasterImageSource source,
        string outputPath,
        CancellationToken cancellationToken,
        bool overwritePdf = false)
    {
        using var watermark = new Bitmap(1, 1);
        new CropExportService().SaveCrop(
            source, new Rectangle(0, 0, 50, 50), outputPath, ExportProfile.Archive,
            null, watermark, 0.15f, 1f, cancellationToken, overwritePdf);
    }

    public static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public static void AssertReadablePdf(string path)
    {
        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        Assert.Equal(1, document.PageCount);
    }

    public void AssertNoTemporaryFiles() =>
        Assert.Empty(_root.EnumerateFiles("*.tmp", SearchOption.AllDirectories));

    public void Dispose()
    {
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!string.Equals(_root.Parent?.FullName, parent, StringComparison.OrdinalIgnoreCase)
            || !_root.Name.StartsWith(Prefix, StringComparison.Ordinal)
            || (_root.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException($"Unexpected test directory: {_root.FullName}");
        }

        _root.Delete(recursive: true);
    }
}
