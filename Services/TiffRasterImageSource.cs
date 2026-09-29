using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using BitMiracle.LibTiff.Classic;
using TiffOrientation = BitMiracle.LibTiff.Classic.Orientation;

namespace WatermarkApp.Services;

public sealed class TiffRasterImageSource : IRasterImageSource
{
    private const float FallbackDpi = 300f;

    private bool _disposed;

    public string SourcePath { get; }
    public int PageIndex { get; }
    public int Width { get; }
    public int Height { get; }
    public float DpiX { get; }
    public float DpiY { get; }
    public bool DpiWasAssumed { get; }
    public string DpiInfo =>
        DpiWasAssumed
            ? $"DPI: {DpiX:0.##} × {DpiY:0.##} (pretpostavljeno)"
            : $"DPI: {DpiX:0.##} × {DpiY:0.##}";

    public TiffRasterImageSource(string filePath, int pageIndex = 0)
    {
        SourcePath = filePath;
        PageIndex = pageIndex;

        using Tiff tif =
            Tiff.Open(filePath, "r")
            ?? throw new InvalidOperationException(
                "TIFF nije moguće otvoriti.");

        short directoryCount = tif.NumberOfDirectories();

        if (pageIndex < 0 || pageIndex >= directoryCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                $"TIFF ima {directoryCount} stranica/direktorija.");
        }

        if (!tif.SetDirectory((short)pageIndex))
        {
            throw new InvalidOperationException(
                $"TIFF stranicu {pageIndex + 1} nije moguće otvoriti.");
        }

        Width = GetRequiredIntTag(
            tif,
            TiffTag.IMAGEWIDTH,
            "TIFF nema IMAGEWIDTH podatak.");

        Height = GetRequiredIntTag(
            tif,
            TiffTag.IMAGELENGTH,
            "TIFF nema IMAGELENGTH podatak.");

        TiffOrientation orientation =
            GetOrientation(tif);

        if (orientation != TiffOrientation.TOPLEFT)
        {
            throw new NotSupportedException(
                $"Ovaj TIFF koristi orijentaciju {orientation}. " +
                "Tile preglednik trenutačno očekuje TOPLEFT orijentaciju. " +
                "Datoteku prvo spremi s normaliziranom orijentacijom.");
        }

        (float dpiX, float dpiY, bool assumed) =
            ReadDpi(tif);

        DpiX = dpiX;
        DpiY = dpiY;
        DpiWasAssumed = assumed;
    }

    public Bitmap RenderRegion(
        Rectangle sourceRectangle,
        Size outputSize,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (outputSize.Width <= 0 || outputSize.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(outputSize),
                "Izlazna veličina mora biti veća od nule.");
        }

        Rectangle bounds =
            new(0, 0, Width, Height);

        Rectangle region =
            Rectangle.Intersect(
                sourceRectangle,
                bounds);

        if (region.Width <= 0 || region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourceRectangle),
                "Traženo područje ne siječe TIFF sliku.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        using Tiff tif =
            Tiff.Open(SourcePath, "r")
            ?? throw new InvalidOperationException(
                "TIFF nije moguće ponovno otvoriti za prikaz.");

        if (!tif.SetDirectory((short)PageIndex))
        {
            throw new InvalidOperationException(
                $"TIFF stranicu {PageIndex + 1} nije moguće ponovno otvoriti.");
        }

        int[] pixels =
            new int[outputSize.Width * outputSize.Height];

        Array.Fill(
            pixels,
            unchecked((int)0xFFFFFFFF));

        if (tif.IsTiled())
        {
            RenderTiled(
                tif,
                region,
                outputSize,
                pixels,
                cancellationToken);
        }
        else
        {
            RenderStripped(
                tif,
                region,
                outputSize,
                pixels,
                cancellationToken);
        }

        return CreateBitmapFromArgb(
            pixels,
            outputSize.Width,
            outputSize.Height);
    }

    private static void RenderStripped(
        Tiff tif,
        Rectangle region,
        Size outputSize,
        int[] output,
        CancellationToken cancellationToken)
    {
        int imageWidth =
            GetRequiredIntTag(
                tif,
                TiffTag.IMAGEWIDTH,
                "TIFF nema širinu.");

        int imageHeight =
            GetRequiredIntTag(
                tif,
                TiffTag.IMAGELENGTH,
                "TIFF nema visinu.");

        int rowsPerStrip =
            GetOptionalIntTag(
                tif,
                TiffTag.ROWSPERSTRIP,
                imageHeight);

        if (rowsPerStrip <= 0)
            rowsPerStrip = imageHeight;

        int currentStripStart = -1;
        int currentActualRows = 0;
        int[]? stripRaster = null;

        for (int outputY = 0;
             outputY < outputSize.Height;
             outputY++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int sourceY =
                SampleCoordinate(
                    region.Top,
                    region.Height,
                    outputY,
                    outputSize.Height);

            int stripStart =
                sourceY / rowsPerStrip * rowsPerStrip;

            if (stripStart != currentStripStart)
            {
                currentStripStart = stripStart;

                currentActualRows =
                    Math.Min(
                        rowsPerStrip,
                        imageHeight - stripStart);

                stripRaster =
                    new int[imageWidth * rowsPerStrip];

                if (!tif.ReadRGBAStrip(
                    stripStart,
                    stripRaster))
                {
                    throw new InvalidOperationException(
                        $"TIFF strip koji počinje u retku {stripStart} nije moguće dekodirati.");
                }
            }

            int localY =
                sourceY - currentStripStart;

            int rasterY =
                currentActualRows - 1 - localY;

            rasterY =
                Math.Clamp(
                    rasterY,
                    0,
                    rowsPerStrip - 1);

            int rasterRowOffset =
                rasterY * imageWidth;

            int outputRowOffset =
                outputY * outputSize.Width;

            for (int outputX = 0;
                 outputX < outputSize.Width;
                 outputX++)
            {
                int sourceX =
                    SampleCoordinate(
                        region.Left,
                        region.Width,
                        outputX,
                        outputSize.Width);

                int rgba =
                    stripRaster![
                        rasterRowOffset + sourceX];

                output[
                    outputRowOffset + outputX] =
                    ToArgb(rgba);
            }
        }
    }

    private static void RenderTiled(
        Tiff tif,
        Rectangle region,
        Size outputSize,
        int[] output,
        CancellationToken cancellationToken)
    {
        int tileWidth =
            GetRequiredIntTag(
                tif,
                TiffTag.TILEWIDTH,
                "TIFF nema TILEWIDTH podatak.");

        int tileHeight =
            GetRequiredIntTag(
                tif,
                TiffTag.TILELENGTH,
                "TIFF nema TILELENGTH podatak.");

        int currentTileY = -1;

        var tileRowCache =
            new Dictionary<int, int[]>();

        for (int outputY = 0;
             outputY < outputSize.Height;
             outputY++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int sourceY =
                SampleCoordinate(
                    region.Top,
                    region.Height,
                    outputY,
                    outputSize.Height);

            int tileY =
                sourceY / tileHeight * tileHeight;

            if (tileY != currentTileY)
            {
                tileRowCache.Clear();
                currentTileY = tileY;
            }

            int outputRowOffset =
                outputY * outputSize.Width;

            for (int outputX = 0;
                 outputX < outputSize.Width;
                 outputX++)
            {
                int sourceX =
                    SampleCoordinate(
                        region.Left,
                        region.Width,
                        outputX,
                        outputSize.Width);

                int tileX =
                    sourceX / tileWidth * tileWidth;

                if (!tileRowCache.TryGetValue(
                    tileX,
                    out int[]? tileRaster))
                {
                    tileRaster =
                        new int[tileWidth * tileHeight];

                    if (!tif.ReadRGBATile(
                        tileX,
                        tileY,
                        tileRaster))
                    {
                        throw new InvalidOperationException(
                            $"TIFF tile na X={tileX}, Y={tileY} nije moguće dekodirati.");
                    }

                    tileRowCache[
                        tileX] =
                        tileRaster;
                }

                int localX =
                    sourceX - tileX;

                int localYTop =
                    sourceY - tileY;

                int rasterY =
                    tileHeight - 1 - localYTop;

                rasterY =
                    Math.Clamp(
                        rasterY,
                        0,
                        tileHeight - 1);

                int rgba =
                    tileRaster[
                        rasterY * tileWidth
                        + localX];

                output[
                    outputRowOffset + outputX] =
                    ToArgb(rgba);
            }
        }
    }

    private static int SampleCoordinate(
        int start,
        int length,
        int outputIndex,
        int outputLength)
    {
        double normalized =
            (outputIndex + 0.5)
            / outputLength;

        int coordinate =
            start
            + (int)Math.Floor(
                normalized * length);

        return Math.Clamp(
            coordinate,
            start,
            start + length - 1);
    }

    private static int ToArgb(int rgba)
    {
        int r = Tiff.GetR(rgba);
        int g = Tiff.GetG(rgba);
        int b = Tiff.GetB(rgba);
        int a = Tiff.GetA(rgba);

        if (a <= 0)
            a = 255;

        return
            (a << 24)
            | (r << 16)
            | (g << 8)
            | b;
    }

    private Bitmap CreateBitmapFromArgb(
        int[] pixels,
        int width,
        int height)
    {
        var bitmap =
            new Bitmap(
                width,
                height,
                PixelFormat.Format32bppArgb);

        bitmap.SetResolution(
            DpiX,
            DpiY);

        Rectangle rectangle =
            new(0, 0, width, height);

        BitmapData data =
            bitmap.LockBits(
                rectangle,
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);

        try
        {
            if (data.Stride == width * 4)
            {
                Marshal.Copy(
                    pixels,
                    0,
                    data.Scan0,
                    pixels.Length);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    IntPtr rowPtr =
                        IntPtr.Add(
                            data.Scan0,
                            y * data.Stride);

                    Marshal.Copy(
                        pixels,
                        y * width,
                        rowPtr,
                        width);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    private static int GetRequiredIntTag(
        Tiff tif,
        TiffTag tag,
        string errorMessage)
    {
        FieldValue[]? values =
            tif.GetField(tag);

        if (values is null || values.Length == 0)
        {
            throw new InvalidOperationException(
                errorMessage);
        }

        return values[0].ToInt();
    }

    private static int GetOptionalIntTag(
        Tiff tif,
        TiffTag tag,
        int fallback)
    {
        FieldValue[]? values =
            tif.GetField(tag);

        if (values is null || values.Length == 0)
            return fallback;

        return values[0].ToInt();
    }

    private static TiffOrientation GetOrientation(Tiff tif)
    {
        FieldValue[]? values =
            tif.GetField(TiffTag.ORIENTATION);

        if (values is null || values.Length == 0)
            return TiffOrientation.TOPLEFT;

        return (TiffOrientation)values[0].ToInt();
    }

    private static (float DpiX, float DpiY, bool Assumed)
        ReadDpi(Tiff tif)
    {
        FieldValue[]? xValues =
            tif.GetField(TiffTag.XRESOLUTION);

        FieldValue[]? yValues =
            tif.GetField(TiffTag.YRESOLUTION);

        if (xValues is null
            || xValues.Length == 0
            || yValues is null
            || yValues.Length == 0)
        {
            return (
                FallbackDpi,
                FallbackDpi,
                true);
        }

        float x =
            xValues[0].ToFloat();

        float y =
            yValues[0].ToFloat();

        FieldValue[]? unitValues =
            tif.GetField(TiffTag.RESOLUTIONUNIT);

        ResUnit unit =
            unitValues is { Length: > 0 }
                ? (ResUnit)unitValues[0].ToInt()
                : ResUnit.INCH;

        if (unit == ResUnit.CENTIMETER)
        {
            x *= 2.54f;
            y *= 2.54f;
        }

        bool valid =
            x > 1f
            && y > 1f
            && float.IsFinite(x)
            && float.IsFinite(y);

        if (!valid)
        {
            return (
                FallbackDpi,
                FallbackDpi,
                true);
        }

        return (x, y, false);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(
                nameof(TiffRasterImageSource));
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
