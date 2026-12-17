using System.Drawing;
using System.Drawing.Imaging;
using WatermarkApp;
using WatermarkApp.Models;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class RasterSavingTests
{
    [Theory]
    [InlineData(".jpg", ExportProfile.Archive, 400, 95L)]
    [InlineData(".jpeg", ExportProfile.Standard, 300, 90L)]
    [InlineData(".jpg", ExportProfile.Compact, 200, 75L)]
    [InlineData(".png", ExportProfile.Standard, 300, 90L)]
    [InlineData(".tif", ExportProfile.Archive, 400, 95L)]
    [InlineData(".tiff", ExportProfile.Compact, 200, 75L)]
    public void RasterBytesMatchPreviousFileEncoder(string extension, ExportProfile profile, int dpi, long quality)
    {
        using var files = new TestFiles();
        using var watermark = new Bitmap(1, 1);
        using var source = new SolidRasterSource(files.PathFor("source.png"));
        string target = files.PathFor("crop" + extension);
        string reference = files.PathFor("reference" + extension);

        new CropExportService().SaveCrop(
            source, new Rectangle(0, 0, 80, 60), target, profile, null, watermark, 0.15f, 1f,
            TestContext.Current.CancellationToken);

        var expectedSize = new Size(80 * dpi / 400, 60 * dpi / 400);
        using (var expected = source.RenderRegion(Rectangle.Empty, expectedSize, TestContext.Current.CancellationToken))
        {
            expected.SetResolution(dpi, dpi);
            SaveUsingPreviousFileEncoder(expected, reference, extension, quality);
        }

        Assert.Equal(TestFiles.Hash(reference), TestFiles.Hash(target));
        using var output = Image.FromFile(target);
        Assert.Equal(expectedSize, output.Size);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(2, ".tif")]
    [InlineData(3, ".tiff")]
    [InlineData(4, ".png")]
    [InlineData(5, ".jpg")]
    [InlineData(6, ".jpeg")]
    public void RasterCreatedAfterDestinationSelectionIsNotOverwritten(int filter, string extension)
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.PathFor("crop" + extension);
        var result = EditorForm.SelectExportDestination(
            target, filter, source.SourcePath, _ => throw new InvalidOperationException("Unexpected overwrite prompt."));
        Assert.Equal((target, false, false), result);

        File.WriteAllText(target, "Late destination");
        string before = TestFiles.Hash(target);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<IOException>(() => TestFiles.SaveCrop(source, result.OutputPath!, token, result.Overwrite));
        Assert.Throws<IOException>(() => TestFiles.SaveCrop(source, target, token));
        Assert.Equal(before, TestFiles.Hash(target));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(1, ".pdf")]
    [InlineData(2, ".tif")]
    [InlineData(3, ".tiff")]
    [InlineData(4, ".png")]
    [InlineData(5, ".jpg")]
    [InlineData(6, ".jpeg")]
    public void OriginalPathRemainsBlockedEvenWithDirectOverwriteAuthorization(int filter, string extension)
    {
        using var files = new TestFiles();
        string original = files.PathFor("Source" + extension);
        using var source = new SolidRasterSource(original);
        if (extension == ".pdf")
        {
            files.CreatePdf("Source.pdf");
        }
        else
        {
            using var image = source.RenderRegion(Rectangle.Empty, new Size(10, 10), TestContext.Current.CancellationToken);
            SaveUsingPreviousFileEncoder(image, original, extension, 95L);
        }

        string before = TestFiles.Hash(original);
        var result = EditorForm.SelectExportDestination(
            files.PathFor("source.bmp"), filter, original,
            _ => throw new InvalidOperationException("The original must be blocked before prompting."));
        Assert.Equal((null, false, true), result);
        IOException error = Assert.Throws<IOException>(() =>
            TestFiles.SaveCrop(source, files.PathFor("source" + extension), TestContext.Current.CancellationToken, overwrite: true));
        Assert.Contains("Originalna datoteka", error.Message);
        Assert.Equal(before, TestFiles.Hash(original));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".jpeg")]
    [InlineData(".png")]
    [InlineData(".tif")]
    [InlineData(".tiff")]
    public void ApprovedReplacementPreservesLockedRasterAndSucceedsAfterUnlock(string extension)
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.PathFor("crop" + extension);
        var token = TestContext.Current.CancellationToken;
        TestFiles.SaveCrop(source, target, token);
        string before = TestFiles.Hash(target);

        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => TestFiles.SaveCrop(source, target, token, overwrite: true));
            Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
            Assert.Equal(before, TestFiles.Hash(target));
            files.AssertNoTemporaryFiles();
        }

        // A different source image and fresh export prove replacement after unlocking.
        using var replacement = new SolidRasterSource(files.PathFor("replacement.png"));
        TestFiles.SaveCrop(replacement, target, token, overwrite: true);
        Assert.NotEqual(before, TestFiles.Hash(target));
        using var export = Image.FromFile(target);
        Assert.Equal(new Size(50, 50), export.Size);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData("missing/crop.png", false)]
    [InlineData("crop.png", true)]
    [InlineData("bad<name>.png", false)]
    public void InvalidDestinationLeavesNoOutputOrTemporaryFile(string name, bool directoryExists)
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.PathFor(name);
        if (directoryExists)
            Directory.CreateDirectory(target);

        var error = Record.Exception(() =>
            TestFiles.SaveCrop(source, target, TestContext.Current.CancellationToken, overwrite: true));
        Assert.True(error is IOException or UnauthorizedAccessException or ArgumentException, error?.ToString());
        Assert.False(File.Exists(target));
        Assert.Equal(directoryExists, Directory.Exists(target));
        files.AssertNoTemporaryFiles();
    }

    private static void SaveUsingPreviousFileEncoder(Bitmap image, string path, string extension, long quality)
    {
        if (extension == ".png")
        {
            image.Save(path, ImageFormat.Png);
            return;
        }

        bool jpeg = extension is ".jpg" or ".jpeg";
        ImageFormat format = jpeg ? ImageFormat.Jpeg : ImageFormat.Tiff;
        ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().Single(item => item.FormatID == format.Guid);
        using var settings = new EncoderParameters(1);
        settings.Param[0] = jpeg
            ? new EncoderParameter(Encoder.Quality, quality)
            : new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionLZW);
        image.Save(path, codec, settings);
    }

    private sealed class SolidRasterSource(string path) : IRasterImageSource
    {
        public string SourcePath => path;
        public int Width => 100;
        public int Height => 100;
        public float DpiX => 400;
        public float DpiY => 400;
        public bool DpiWasAssumed => false;
        public string DpiInfo => "400 DPI";

        public Bitmap RenderRegion(Rectangle sourceRectangle, Size size, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
            using Graphics graphics = Graphics.FromImage(image);
            graphics.Clear(Color.DarkOrange);
            return image;
        }

        public void Dispose()
        {
        }
    }
}
