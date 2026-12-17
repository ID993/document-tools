using System.Drawing;
using System.Drawing.Imaging;
using BitMiracle.LibTiff.Classic;
using WatermarkApp.Models;
using WatermarkApp.Services;
using TiffOrientation = BitMiracle.LibTiff.Classic.Orientation;

namespace DocumentTools.Tests;

public sealed class TiffRasterImageSourceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(8, false)]
    [InlineData(100_000_000, false)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    public void RendersExactPixelsForStripAndTileEdges(int rowsPerStrip, bool tiled)
    {
        using var files = new TestFiles();
        string path = files.PathFor("pattern.tiff");
        using (Tiff writer = OpenTiff(path, "w"))
            WriteRgbPage(writer, new Size(37, 21), 144, 96, Pattern, rowsPerStrip, tiled);

        if (rowsPerStrip > 0)
        {
            using Tiff reader = OpenTiff(path, "r");
            Assert.Equal(rowsPerStrip, reader.GetField(TiffTag.ROWSPERSTRIP)[0].ToInt());
        }

        using var source = new TiffRasterImageSource(path);
        Assert.False(source.DpiWasAssumed);
        // With the default -1 strip tag, the pinned decoder reports success without filling the raster.
        Func<int, int, Color> expected = rowsPerStrip == 0 && !tiled ? (_, _) => Color.Black : Pattern;
        AssertPixels(source, new Rectangle(0, 0, 37, 21), new Size(37, 21), expected);
        AssertPixels(source, new Rectangle(5, 3, 32, 18), new Size(11, 9), expected);
        AssertFileReleased(path);
    }

    [Fact]
    public void SelectedDirectoryKeepsItsOwnDimensionsPixelsAndDpi()
    {
        using var files = new TestFiles();
        string path = files.PathFor("multipage.tif");
        using (Tiff writer = OpenTiff(path, "w"))
        {
            WriteRgbPage(writer, new Size(37, 21), 144, 96, Pattern, rowsPerStrip: 8);
            WriteRgbPage(writer, new Size(29, 17), 300, 240, SecondPattern, tiled: true);
        }

        using var document = EditorDocumentFactory.Open(path);
        Assert.Equal(2, document.PageCount);
        AssertPage(0, 37, 21, 144, 96, Pattern);
        AssertPage(1, 29, 17, 300, 240, SecondPattern);
        AssertPage(0, 37, 21, 144, 96, Pattern);
        AssertFileReleased(path);

        void AssertPage(int index, int width, int height, float dpiX, float dpiY, Func<int, int, Color> color)
        {
            using IRasterImageSource source = document.OpenPage(index);
            Assert.Equal(new Size(width, height), new Size(source.Width, source.Height));
            Assert.Equal(dpiX, source.DpiX);
            Assert.Equal(dpiY, source.DpiY);
            AssertPixels(source, new Rectangle(0, 0, width, height), new Size(7, 5), color);
        }
    }

    [Theory]
    [InlineData(65_536, 65_536)]
    [InlineData(536_870_912, 1)]
    public void RejectsUnrepresentableOutputWithoutAllocatingTheRaster(int width, int height)
    {
        using var files = new TestFiles();
        string path = WriteSmallSource(files);
        using var source = new TiffRasterImageSource(path);

        Assert.Throws<InvalidOperationException>(() =>
            source.RenderRegion(new Rectangle(0, 0, 1, 1), new Size(width, height), TestContext.Current.CancellationToken));

        AssertPixels(source, new Rectangle(0, 0, 2, 2), new Size(2, 2), Pattern);
        AssertFileReleased(path);
    }

    [Fact]
    public void ClipsARequestWhoseFarEdgeExceedsInt32()
    {
        using var files = new TestFiles();
        using var source = new TiffRasterImageSource(WriteSmallSource(files));
        using Bitmap result = source.RenderRegion(
            new Rectangle(1, 1, int.MaxValue, int.MaxValue), new Size(2, 2), TestContext.Current.CancellationToken);

        Assert.Equal(Pattern(5, 4).ToArgb(), result.GetPixel(0, 0).ToArgb());
        Assert.Equal(Pattern(13, 10).ToArgb(), result.GetPixel(1, 1).ToArgb());
    }

    [Fact]
    public void ReusesOneStripRasterAcrossADownsampledPage()
    {
        using var files = new TestFiles();
        string path = files.PathFor("allocation.tiff");
        var sourceSize = new Size(4096, 4096);
        using (Tiff writer = OpenTiff(path, "w"))
        {
            SetPageFields(writer, sourceSize, 144, 96, 8, 1, Photometric.MINISBLACK);
            Assert.True(writer.SetField(TiffTag.ROWSPERSTRIP, 64));
            var scanline = new byte[sourceSize.Width];
            for (int x = 0; x < scanline.Length; x++)
                scanline[x] = (byte)(x / 32);
            for (int y = 0; y < sourceSize.Height; y++)
                Assert.True(writer.WriteScanline(scanline, y));
            Assert.True(writer.WriteDirectory());
        }

        using var source = new TiffRasterImageSource(path);
        var region = new Rectangle(Point.Empty, sourceSize);
        var previewSize = new Size(512, 512);
        var token = TestContext.Current.CancellationToken;
        using (source.RenderRegion(region, previewSize, token))
        {
            // Warm the render path and LZW decoder before measuring allocations.
        }

        long start = GC.GetAllocatedBytesForCurrentThread();
        using Bitmap preview = source.RenderRegion(region, previewSize, token);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        output.WriteLine($"Managed bytes for a warmed 64-strip render: {allocated:N0} ({allocated / 1048576d:F2} MiB).");

        // The old caller alone allocated 64 MiB in strip arrays. Leave room for decoder scratch.
        Assert.InRange(allocated, 0, 48L * 1024 * 1024);
        Assert.Equal(Color.FromArgb(64, 64, 64).ToArgb(), preview.GetPixel(256, 511).ToArgb());
        AssertFileReleased(path);
    }

    [Fact]
    public void CanceledRenderReleasesTheFileAndCanBeRetried()
    {
        using var files = new TestFiles();
        string path = WriteSmallSource(files);
        using var source = new TiffRasterImageSource(path);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            source.RenderRegion(new Rectangle(0, 0, 17, 13), new Size(8, 6), cancellation.Token));

        AssertFileReleased(path);
        AssertPixels(source, new Rectangle(0, 0, 17, 13), new Size(8, 6), Pattern);
    }

    [Fact]
    public void RejectedDecodeReleasesTheTiffAndDoesNotPublishAnExport()
    {
        using var files = new TestFiles();
        string path = files.PathFor("unsupported-sample-depth.tiff");
        using (Tiff writer = OpenTiff(path, "w"))
        {
            SetPageFields(writer, new Size(16, 8), 144, 96, 32, 1, Photometric.MINISBLACK);
            Assert.True(writer.SetField(TiffTag.ROWSPERSTRIP, 4));
            var scanline = new byte[16 * sizeof(int)];
            for (int y = 0; y < 8; y++)
                Assert.True(writer.WriteScanline(scanline, y));
            Assert.True(writer.WriteDirectory());
        }

        using var source = new TiffRasterImageSource(path);
        string destination = files.PathFor("crop.tiff");
        string before = TestFiles.Hash(path);
        var error = Assert.Throws<InvalidOperationException>(() =>
            TestFiles.SaveCrop(source, destination, TestContext.Current.CancellationToken));

        Assert.Contains("dekodirati", error.Message);
        Assert.False(File.Exists(destination));
        Assert.Equal(before, TestFiles.Hash(path));
        AssertFileReleased(path);
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void NonTopLeftOrientationRemainsUnsupportedAndReleasesTheFile()
    {
        using var files = new TestFiles();
        string path = files.PathFor("orientation.tiff");
        using (Tiff writer = OpenTiff(path, "w"))
            WriteRgbPage(writer, new Size(17, 13), 144, 96, Pattern, orientation: TiffOrientation.BOTRIGHT);

        Assert.Throws<NotSupportedException>(() => new TiffRasterImageSource(path).Dispose());
        AssertFileReleased(path);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CropExportPreservesSyntheticWatermarkAndLzwTiff(bool wide, bool tiled)
    {
        using var files = new TestFiles();
        string input = files.PathFor("white.tiff");
        string destination = files.PathFor("crop.tiff");
        using (Tiff writer = OpenTiff(input, "w"))
            WriteRgbPage(writer, new Size(288, 240), 144, 96, (_, _) => Color.White, rowsPerStrip: 32, tiled: tiled);

        string before = TestFiles.Hash(input);
        using var source = new TiffRasterImageSource(input);
        using Bitmap logo = CreateLogo(wide);
        new CropExportService().SaveCrop(
            source, new Rectangle(30, 20, 240, 200), destination, ExportProfile.Archive,
            new PointF(130, 110), logo, opacity: 0.6f, watermarkScale: 0.5f,
            cancellationToken: TestContext.Current.CancellationToken);

        using Tiff encoded = OpenTiff(destination, "r");
        Assert.Equal((int)Compression.LZW, encoded.GetField(TiffTag.COMPRESSION)[0].ToInt());
        using var decoded = new TiffRasterImageSource(destination);
        Assert.Equal(new Size(240, 200), new Size(decoded.Width, decoded.Height));
        Assert.Equal(144f, decoded.DpiX);
        Assert.Equal(96f, decoded.DpiY);
        using Bitmap actual = decoded.RenderRegion(
            new Rectangle(0, 0, 240, 200), new Size(240, 200), TestContext.Current.CancellationToken);

        using var reference = new Bitmap(240, 200, PixelFormat.Format24bppRgb);
        using (Graphics graphics = Graphics.FromImage(reference))
            graphics.Clear(Color.White);
        reference.SetResolution(144, 96);
        new ImageEditorService().ApplyWatermark(reference, new PointF(100, 90), logo, 0.6f, 0.5f);
        Assert.NotEqual(Color.White.ToArgb(), actual.GetPixel(100, 90).ToArgb());
        Assert.Equal(Color.White.ToArgb(), actual.GetPixel(80, 65).ToArgb());
        for (int y = 72; y <= 108; y++)
        {
            for (int x = 78; x <= 122; x++)
                Assert.Equal(reference.GetPixel(x, y).ToArgb(), actual.GetPixel(x, y).ToArgb());
        }

        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    private static void AssertPixels(
        IRasterImageSource source, Rectangle region, Size size, Func<int, int, Color> color)
    {
        using Bitmap rendered = source.RenderRegion(region, size, TestContext.Current.CancellationToken);
        Assert.Equal(size, rendered.Size);
        Assert.Equal(PixelFormat.Format32bppArgb, rendered.PixelFormat);
        Assert.Equal(source.DpiX, rendered.HorizontalResolution);
        Assert.Equal(source.DpiY, rendered.VerticalResolution);
        for (int y = 0; y < size.Height; y++)
        {
            for (int x = 0; x < size.Width; x++)
            {
                int sourceX = region.X + (2 * x + 1) * region.Width / (2 * size.Width);
                int sourceY = region.Y + (2 * y + 1) * region.Height / (2 * size.Height);
                Assert.Equal(color(sourceX, sourceY).ToArgb(), rendered.GetPixel(x, y).ToArgb());
            }
        }
    }

    private static string WriteSmallSource(TestFiles files)
    {
        string path = files.PathFor("small.tiff");
        using Tiff writer = OpenTiff(path, "w");
        WriteRgbPage(writer, new Size(17, 13), 144, 96, Pattern, rowsPerStrip: 4);
        return path;
    }

    private static Tiff OpenTiff(string path, string mode) => Assert.IsType<Tiff>(Tiff.Open(path, mode));

    private static void WriteRgbPage(
        Tiff writer, Size size, float dpiX, float dpiY, Func<int, int, Color> color,
        int rowsPerStrip = 0, bool tiled = false, TiffOrientation orientation = TiffOrientation.TOPLEFT)
    {
        SetPageFields(writer, size, dpiX, dpiY, 8, 3, Photometric.RGB, orientation);
        if (tiled)
        {
            const int tileSize = 16;
            Assert.True(writer.SetField(TiffTag.TILEWIDTH, tileSize));
            Assert.True(writer.SetField(TiffTag.TILELENGTH, tileSize));
            var tile = new byte[tileSize * tileSize * 3];
            for (int top = 0; top < size.Height; top += tileSize)
            {
                for (int left = 0; left < size.Width; left += tileSize)
                {
                    for (int y = 0; y < tileSize; y++)
                    {
                        for (int x = 0; x < tileSize; x++)
                            WriteColor(tile, (y * tileSize + x) * 3, color(left + x, top + y));
                    }

                    int index = writer.ComputeTile(left, top, 0, 0);
                    Assert.Equal(tile.Length, writer.WriteEncodedTile(index, tile, tile.Length));
                }
            }
        }
        else
        {
            if (rowsPerStrip > 0)
                Assert.True(writer.SetField(TiffTag.ROWSPERSTRIP, rowsPerStrip));
            var scanline = new byte[size.Width * 3];
            for (int y = 0; y < size.Height; y++)
            {
                for (int x = 0; x < size.Width; x++)
                    WriteColor(scanline, x * 3, color(x, y));
                Assert.True(writer.WriteScanline(scanline, y));
            }
        }

        Assert.True(writer.WriteDirectory());
    }

    private static void SetPageFields(
        Tiff writer, Size size, float dpiX, float dpiY, int bits, int samples, Photometric photometric,
        TiffOrientation orientation = TiffOrientation.TOPLEFT)
    {
        Assert.True(writer.SetField(TiffTag.IMAGEWIDTH, size.Width));
        Assert.True(writer.SetField(TiffTag.IMAGELENGTH, size.Height));
        Assert.True(writer.SetField(TiffTag.BITSPERSAMPLE, bits));
        Assert.True(writer.SetField(TiffTag.SAMPLESPERPIXEL, samples));
        Assert.True(writer.SetField(TiffTag.COMPRESSION, Compression.LZW));
        Assert.True(writer.SetField(TiffTag.PHOTOMETRIC, photometric));
        Assert.True(writer.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG));
        Assert.True(writer.SetField(TiffTag.ORIENTATION, orientation));
        Assert.True(writer.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH));
        Assert.True(writer.SetField(TiffTag.XRESOLUTION, dpiX));
        Assert.True(writer.SetField(TiffTag.YRESOLUTION, dpiY));
    }

    private static Color Pattern(int x, int y) =>
        Color.FromArgb((x * 11 + y * 3) % 256, (x * 5 + y * 17) % 256, (x * 7 + y * 13 + 19) % 256);

    private static Color SecondPattern(int x, int y) => Pattern(y + 17, x + 9);

    private static void WriteColor(byte[] buffer, int offset, Color color)
    {
        buffer[offset] = color.R;
        buffer[offset + 1] = color.G;
        buffer[offset + 2] = color.B;
    }

    private static Bitmap CreateLogo(bool wide)
    {
        var bitmap = new Bitmap(wide ? 24 : 8, wide ? 8 : 24, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using var brush = new SolidBrush(wide ? Color.FromArgb(160, Color.Red) : Color.FromArgb(120, Color.Blue));
        graphics.FillRectangle(brush, wide ? new Rectangle(2, 1, 20, 6) : new Rectangle(1, 2, 6, 20));
        return bitmap;
    }

    private static void AssertFileReleased(string path)
    {
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.CanRead);
    }
}
