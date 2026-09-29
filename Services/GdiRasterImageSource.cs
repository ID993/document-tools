using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WatermarkApp.Services;

public sealed class GdiRasterImageSource : IRasterImageSource
{
    private const float FallbackDpi = 300f;

    private readonly object _sync = new();
    private Bitmap? _image;

    public string SourcePath { get; }
    public int Width { get; }
    public int Height { get; }
    public float DpiX { get; }
    public float DpiY { get; }
    public bool DpiWasAssumed { get; }
    public string DpiInfo =>
        DpiWasAssumed
            ? $"DPI: {DpiX:0.##} × {DpiY:0.##} (pretpostavljeno)"
            : $"DPI: {DpiX:0.##} × {DpiY:0.##}";

    public GdiRasterImageSource(string filePath)
    {
        SourcePath = filePath;

        _image = new Bitmap(filePath);

        Width = _image.Width;
        Height = _image.Height;

        float dpiX = _image.HorizontalResolution;
        float dpiY = _image.VerticalResolution;

        bool validDpi =
            dpiX > 1f
            && dpiY > 1f
            && float.IsFinite(dpiX)
            && float.IsFinite(dpiY);

        if (validDpi)
        {
            DpiX = dpiX;
            DpiY = dpiY;
            DpiWasAssumed = false;
        }
        else
        {
            DpiX = FallbackDpi;
            DpiY = FallbackDpi;
            DpiWasAssumed = true;
        }
    }

    public Bitmap RenderRegion(
        Rectangle sourceRectangle,
        Size outputSize,
        CancellationToken cancellationToken = default)
    {
        if (outputSize.Width <= 0 || outputSize.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(outputSize),
                "Izlazna veličina mora biti veća od nule.");
        }

        Rectangle bounds = new(0, 0, Width, Height);
        Rectangle clipped = Rectangle.Intersect(sourceRectangle, bounds);

        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourceRectangle),
                "Traženo područje ne siječe sliku.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var output = new Bitmap(
            outputSize.Width,
            outputSize.Height,
            PixelFormat.Format32bppArgb);

        output.SetResolution(DpiX, DpiY);

        try
        {
            lock (_sync)
            {
                if (_image is null)
                    throw new ObjectDisposedException(nameof(GdiRasterImageSource));

                cancellationToken.ThrowIfCancellationRequested();

                using Graphics graphics = Graphics.FromImage(output);
                graphics.Clear(Color.White);

                bool downsampling =
                    outputSize.Width < clipped.Width
                    || outputSize.Height < clipped.Height;

                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.CompositingQuality =
                    downsampling
                        ? CompositingQuality.HighQuality
                        : CompositingQuality.HighSpeed;
                graphics.InterpolationMode =
                    downsampling
                        ? InterpolationMode.HighQualityBicubic
                        : InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode =
                    downsampling
                        ? PixelOffsetMode.HighQuality
                        : PixelOffsetMode.Half;

                graphics.DrawImage(
                    _image,
                    new Rectangle(0, 0, output.Width, output.Height),
                    clipped,
                    GraphicsUnit.Pixel);
            }

            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _image?.Dispose();
            _image = null;
        }
    }
}
