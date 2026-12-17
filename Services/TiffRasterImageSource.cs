using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using BitMiracle.LibTiff.Classic;
using TiffOrientation = BitMiracle.LibTiff.Classic.Orientation;

namespace WatermarkApp.Services;

public sealed class TiffRasterImageSource : IRasterImageSource
{
    private const float FallbackDpi = 300f;
    private const string InvalidRasterSize = "Dimenzije TIFF rastera nije moguće sigurno obraditi.";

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

        Width = GetRequiredDimension(
            tif,
            TiffTag.IMAGEWIDTH,
            "TIFF nema IMAGEWIDTH podatak.");

        Height = GetRequiredDimension(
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

        int left = Math.Max(0, sourceRectangle.X);
        int top = Math.Max(0, sourceRectangle.Y);
        long right = Math.Min(Width, (long)sourceRectangle.X + sourceRectangle.Width);
        long bottom = Math.Min(Height, (long)sourceRectangle.Y + sourceRectangle.Height);
        if (right <= left || bottom <= top)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourceRectangle),
                "Traženo područje ne siječe TIFF sliku.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        Rectangle region = Rectangle.FromLTRB(left, top, (int)right, (int)bottom);
        int outputLength = GetRasterLength(outputSize.Width, outputSize.Height);
        long rowBytes = (long)outputSize.Width * sizeof(int);
        if (rowBytes > int.MaxValue)
            throw new InvalidOperationException(InvalidRasterSize);

        using Tiff tif =
            Tiff.Open(SourcePath, "r")
            ?? throw new InvalidOperationException(
                "TIFF nije moguće ponovno otvoriti za prikaz.");

        if (!tif.SetDirectory((short)PageIndex))
        {
            throw new InvalidOperationException(
                $"TIFF stranicu {PageIndex + 1} nije moguće ponovno otvoriti.");
        }

        if (GetRequiredDimension(tif, TiffTag.IMAGEWIDTH, "TIFF nema širinu.") != Width
            || GetRequiredDimension(tif, TiffTag.IMAGELENGTH, "TIFF nema visinu.") != Height)
            throw new InvalidOperationException("Dimenzije TIFF stranice promijenile su se nakon otvaranja.");

        int[] pixels = tif.IsTiled()
            ? RenderTiled(tif, region, outputSize, outputLength, cancellationToken)
            : RenderStripped(tif, region, outputSize, outputLength, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return CreateBitmapFromArgb(
            pixels,
            outputSize.Width,
            outputSize.Height,
            (int)rowBytes);
    }

    private int[] RenderStripped(
        Tiff tif,
        Rectangle region,
        Size outputSize,
        int outputLength,
        CancellationToken cancellationToken)
    {
        int rowsPerStrip = tif.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt();
        if (rowsPerStrip == 0)
            throw new InvalidOperationException(InvalidRasterSize);
        if (rowsPerStrip < 0)
            rowsPerStrip = Height; // The unsigned TIFF default appears as -1 to LibTiff's int API.

        int stripLength = GetRasterLength(Width, Math.Min(rowsPerStrip, Height));
        ValidateBlockEnd(SampleCoordinate(region.Top, region.Height, outputSize.Height - 1, outputSize.Height), rowsPerStrip);
        cancellationToken.ThrowIfCancellationRequested();

        var output = new int[outputLength];
        var stripRaster = new int[stripLength];

        int currentStripStart = -1;
        int currentActualRows = 0;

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
                        Height - stripStart);

                // Match a fresh raster even if the decoder leaves some pixels unwritten.
                Array.Clear(stripRaster, 0, Width * currentActualRows);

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

            int rasterY = currentActualRows - 1 - localY;
            int rasterRowOffset =
                rasterY * Width;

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
                    stripRaster[
                        rasterRowOffset + sourceX];

                output[
                    outputRowOffset + outputX] =
                    ToArgb(rgba);
            }
        }

        return output;
    }

    private static int[] RenderTiled(
        Tiff tif,
        Rectangle region,
        Size outputSize,
        int outputLength,
        CancellationToken cancellationToken)
    {
        int tileWidth =
            GetRequiredDimension(
                tif,
                TiffTag.TILEWIDTH,
                "TIFF nema TILEWIDTH podatak.");

        int tileHeight =
            GetRequiredDimension(
                tif,
                TiffTag.TILELENGTH,
                "TIFF nema TILELENGTH podatak.");

        int tileLength = GetRasterLength(tileWidth, tileHeight);
        ValidateBlockEnd(SampleCoordinate(region.Left, region.Width, outputSize.Width - 1, outputSize.Width), tileWidth);
        ValidateBlockEnd(SampleCoordinate(region.Top, region.Height, outputSize.Height - 1, outputSize.Height), tileHeight);
        cancellationToken.ThrowIfCancellationRequested();

        var output = new int[outputLength];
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
                        new int[tileLength];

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

        return output;
    }

    private static int GetRasterLength(int width, int height)
    {
        long length = (long)width * height;
        if (width <= 0 || height <= 0 || length > Array.MaxLength)
            throw new InvalidOperationException(InvalidRasterSize);

        return (int)length;
    }

    private static void ValidateBlockEnd(int lastSample, int blockSize)
    {
        // LibTiff computes the end of the requested strip or tile with signed int arithmetic.
        if ((long)(lastSample / blockSize) * blockSize + blockSize > int.MaxValue)
            throw new InvalidOperationException(InvalidRasterSize);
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
        int height,
        int rowBytes)
    {
        var bitmap =
            new Bitmap(
                width,
                height,
                PixelFormat.Format32bppArgb);

        try
        {
            bitmap.SetResolution(DpiX, DpiY);
            BitmapData data = bitmap.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (data.Scan0 == IntPtr.Zero || Math.Abs((long)data.Stride) < rowBytes)
                    throw new InvalidOperationException("TIFF izlazni raster nema valjanu duljinu retka.");

                long lastRowOffset = (height - 1L) * data.Stride;
                nint scan0 = data.Scan0;
                checked
                {
                    // Address both ends of the buffer, including bitmaps with negative stride.
                    _ = scan0 + (nint)Math.Min(0, lastRowOffset);
                    _ = scan0 + (nint)(Math.Max(0, lastRowOffset) + rowBytes - 1);
                    if (data.Stride == rowBytes)
                    {
                        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                    }
                    else
                    {
                        for (int y = 0; y < height; y++)
                        {
                            nint row = scan0 + (nint)((long)y * data.Stride);
                            Marshal.Copy(pixels, y * width, row, width);
                        }
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private static int GetRequiredDimension(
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

        int dimension = values[0].ToInt();
        if (dimension <= 0)
            throw new InvalidOperationException(InvalidRasterSize);

        return dimension;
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
