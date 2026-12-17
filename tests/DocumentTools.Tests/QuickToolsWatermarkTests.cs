using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WatermarkApp.Models;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class QuickToolsWatermarkTests
{
    [Theory]
    [InlineData(true, 0.5f)]
    [InlineData(false, 0.75f)]
    public void PngPreservesCenteredFitColorsAndAlpha(bool wide, float opacity)
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("source_watermarked.png");
        string before = TestFiles.Hash(input);
        using var logo = CreateLogoStream(wide);
        var service = new ImageWatermarkService(() => logo);

        service.ApplyWatermark(input, output, opacity);

        Assert.False(logo.CanRead);
        using var original = Image.FromFile(input);
        using var result = new Bitmap(output);
        Assert.Equal(ImageFormat.Png.Guid, result.RawFormat.Guid);
        Assert.Equal(original.Size, result.Size);
        AssertResolution(original, result, 0.1f);
        Color tint = LogoColor(wide);
        if (wide)
        {
            // The width limit gives a centered 60 × 20 logo.
            AssertBlend(result.GetPixel(180, 150), tint, opacity);
            AssertBlend(result.GetPixel(200, 150), tint, opacity * 128 / 255);
            AssertBlend(result.GetPixel(220, 150), tint, 0);
            AssertBlend(result.GetPixel(168, 150), tint, 0);
            AssertBlend(result.GetPixel(180, 138), tint, 0);
        }
        else
        {
            // The height limit gives a centered 10 × 30 logo.
            AssertBlend(result.GetPixel(200, 140), tint, opacity);
            AssertBlend(result.GetPixel(200, 150), tint, opacity * 128 / 255);
            AssertBlend(result.GetPixel(200, 160), tint, 0);
            AssertBlend(result.GetPixel(193, 140), tint, 0);
            AssertBlend(result.GetPixel(200, 133), tint, 0);
        }

        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(".jpg", true)]
    [InlineData(".JPEG", false)]
    public void JpegKeepsQuality80DimensionsAndResolution(string extension, bool wide)
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("source_watermarked" + extension);
        string reference = files.PathFor("quality80.jpg");
        string before = TestFiles.Hash(input);
        var service = new ImageWatermarkService(() => CreateLogoStream(wide));

        service.ApplyWatermark(input, output, opacity: 1);

        using var original = Image.FromFile(input);
        ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().Single(item => item.FormatID == ImageFormat.Jpeg.Guid);
        using var settings = new EncoderParameters(1);
        settings.Param[0] = new EncoderParameter(Encoder.Quality, 80L);
        original.Save(reference, codec, settings);

        Assert.Equal(ReadJpegQuantizationTables(reference), ReadJpegQuantizationTables(output));
        using var result = new Bitmap(output);
        Assert.Equal(ImageFormat.Jpeg.Guid, result.RawFormat.Guid);
        Assert.Equal(original.Size, result.Size);
        AssertResolution(original, result, 1f);
        Color colored = wide ? result.GetPixel(180, 150) : result.GetPixel(200, 140);
        Assert.True(wide ? colored.R > colored.B + 100 : colored.B > colored.R + 100);
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingDestinationIsPreservedWhetherLockedOrUnlocked(bool locked)
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("source_watermarked.png");
        File.Copy(input, output);
        string before = TestFiles.Hash(output);
        using var handle = locked ? File.Open(output, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        var service = new ImageWatermarkService(() => throw new InvalidOperationException("The destination should be rejected before rendering."));

        IOException error = Assert.Throws<IOException>(() => service.ApplyWatermark(input, output));

        Assert.Contains(output, error.Message);
        Assert.Equal(before, TestFiles.Hash(output));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void NormalizedOriginalPathIsRejectedBeforeRendering()
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = Path.Combine(Path.GetDirectoryName(input)!, "subdirectory", "..", "SOURCE.PNG");
        string before = TestFiles.Hash(input);
        var service = new ImageWatermarkService(() => throw new InvalidOperationException("The original should be rejected before rendering."));

        IOException error = Assert.Throws<IOException>(() => service.ApplyWatermark(input, output));

        Assert.Contains("Originalna datoteka", error.Message);
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".jpeg")]
    [InlineData(".png")]
    public void LateDestinationIsPreservedByTheService(string extension)
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("source_watermarked" + extension);
        string before = TestFiles.Hash(input);
        using var logo = CreateLogoStream(wide: true);
        var service = new ImageWatermarkService(() =>
        {
            File.WriteAllText(output, "Created after the destination check");
            return logo;
        });

        IOException error = Assert.Throws<IOException>(() => service.ApplyWatermark(input, output));

        Assert.Contains(output, error.Message);
        Assert.Equal("Created after the destination check", File.ReadAllText(output));
        Assert.Equal(before, TestFiles.Hash(input));
        Assert.False(logo.CanRead);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CorruptInputOrLogoLeavesNoOutputAndReleasesResources(bool corruptLogo)
    {
        using var files = new TestFiles();
        string input = files.PathFor("source.png");
        if (corruptLogo)
            CreateSource(files);
        else
            File.WriteAllText(input, "Not a PNG image");

        string output = files.PathFor("source_watermarked.png");
        string before = TestFiles.Hash(input);
        using var corruptStream = new MemoryStream([1, 2, 3]);
        var service = new ImageWatermarkService(() => corruptLogo
            ? corruptStream
            : throw new InvalidOperationException("An invalid input should fail before the logo is loaded."));

        Exception? error = Record.Exception(() => service.ApplyWatermark(input, output));

        Assert.True(error is ArgumentException or ExternalException or OutOfMemoryException, error?.ToString());
        Assert.Equal(!corruptLogo, corruptStream.CanRead);
        using (File.Open(input, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(File.Exists(output));
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void MissingDestinationDirectoryLeavesNoOutputAndReleasesLogo()
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("missing/source_watermarked.png");
        string before = TestFiles.Hash(input);
        using var logo = CreateLogoStream(wide: false);
        var service = new ImageWatermarkService(() => logo);

        Assert.Throws<DirectoryNotFoundException>(() => service.ApplyWatermark(input, output));

        Assert.False(File.Exists(output));
        Assert.False(logo.CanRead);
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EditorCropPublishesAnActiveSyntheticWatermark(bool wide)
    {
        using var files = new TestFiles();
        string input = CreateSource(files);
        string output = files.PathFor("crop.png");
        string before = TestFiles.Hash(input);
        using var source = new GdiRasterImageSource(input);
        using var logo = CreateLogo(wide);

        new CropExportService().SaveCrop(
            source, new Rectangle(40, 20, 240, 200), output, ExportProfile.Archive,
            new PointF(140, 110), logo, opacity: 0.5f, watermarkScale: 0.5f,
            cancellationToken: TestContext.Current.CancellationToken);

        using var result = new Bitmap(output);
        Color tint = LogoColor(wide);
        Assert.Equal(new Size(240, 200), result.Size);
        AssertBlend(wide ? result.GetPixel(88, 90) : result.GetPixel(100, 83), tint, 0.5f);
        AssertBlend(result.GetPixel(100, 90), tint, 0.5f * 128 / 255);
        AssertBlend(wide ? result.GetPixel(112, 90) : result.GetPixel(100, 96), tint, 0);
        AssertBlend(result.GetPixel(120, 90), tint, 0);
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    private static string CreateSource(TestFiles files)
    {
        string path = files.PathFor("source.png");
        using var bitmap = new Bitmap(400, 300, PixelFormat.Format32bppArgb);
        bitmap.SetResolution(144, 96);
        using (Graphics graphics = Graphics.FromImage(bitmap))
            graphics.Clear(Color.White);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    private static Color LogoColor(bool wide) =>
        wide ? Color.FromArgb(240, 30, 40) : Color.FromArgb(20, 60, 220);

    private static Bitmap CreateLogo(bool wide)
    {
        var logo = new Bitmap(wide ? 120 : 20, wide ? 40 : 60, PixelFormat.Format32bppArgb);
        int stripeWidth = (wide ? logo.Width : logo.Height) / 3;
        Color tint = LogoColor(wide);
        for (int y = 0; y < logo.Height; y++)
        {
            for (int x = 0; x < logo.Width; x++)
            {
                int stripe = (wide ? x : y) / stripeWidth;
                int alpha = stripe switch { 0 => 255, 1 => 128, _ => 0 };
                logo.SetPixel(x, y, Color.FromArgb(alpha, tint));
            }
        }

        return logo;
    }

    private static MemoryStream CreateLogoStream(bool wide)
    {
        using var logo = CreateLogo(wide);
        var stream = new MemoryStream();
        logo.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        return stream;
    }

    private static void AssertResolution(Image original, Image actual, float tolerance)
    {
        Assert.InRange(original.HorizontalResolution, 143.9f, 144.1f);
        Assert.InRange(original.VerticalResolution, 95.9f, 96.1f);
        Assert.InRange(Math.Abs(actual.HorizontalResolution - original.HorizontalResolution), 0, tolerance);
        Assert.InRange(Math.Abs(actual.VerticalResolution - original.VerticalResolution), 0, tolerance);
    }

    private static void AssertBlend(Color actual, Color tint, float alpha)
    {
        Assert.Equal(255, actual.A);
        AssertChannel(actual.R, tint.R);
        AssertChannel(actual.G, tint.G);
        AssertChannel(actual.B, tint.B);

        void AssertChannel(byte value, byte foreground)
        {
            // High-quality GDI+ compositing blends the channels in linear light.
            double srgb = foreground / 255.0;
            double linear = srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
            double blended = linear * alpha + 1 - alpha;
            double expected = 255 * (blended <= 0.0031308
                ? 12.92 * blended
                : 1.055 * Math.Pow(blended, 1 / 2.4) - 0.055);
            Assert.InRange(Math.Abs(value - expected), 0, 3);
        }
    }

    private static byte[] ReadJpegQuantizationTables(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var tables = new List<byte>();
        // GDI+ writes length-prefixed JPEG header segments before the start of scan.
        for (int offset = 2; offset + 4 <= bytes.Length && bytes[offset] == 0xff && bytes[offset + 1] != 0xda;)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 2, 2));
            if (bytes[offset + 1] == 0xdb)
                tables.AddRange(bytes.AsSpan(offset + 4, length - 2).ToArray());
            offset += 2 + length;
        }

        Assert.NotEmpty(tables);
        return tables.ToArray();
    }
}
