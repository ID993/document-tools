using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace WatermarkApp.Services;

public sealed class SkiaRasterImageSource : IRasterImageSource
{
    private const float FallbackDpi = 300f;

    private readonly object _sync = new();
    private SKBitmap? _bitmap;

    public string SourcePath { get; }
    public int Width { get; }
    public int Height { get; }
    public float DpiX => FallbackDpi;
    public float DpiY => FallbackDpi;
    public bool DpiWasAssumed => true;
    public string DpiInfo => "DPI: 300 × 300 (format ne daje pouzdan DPI; pretpostavljeno)";

    public SkiaRasterImageSource(string filePath)
    {
        SourcePath = filePath;

        _bitmap = SKBitmap.Decode(filePath)
            ?? throw new InvalidOperationException(
                "Sliku nije moguće dekodirati preko SkiaSharp-a.");

        Width = _bitmap.Width;
        Height = _bitmap.Height;
    }

    public Bitmap RenderRegion(
        Rectangle sourceRectangle,
        Size outputSize,
        CancellationToken cancellationToken = default)
    {
        if (outputSize.Width <= 0 || outputSize.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSize));

        Rectangle bounds = new(0, 0, Width, Height);
        Rectangle clipped = Rectangle.Intersect(sourceRectangle, bounds);

        if (clipped.Width <= 0 || clipped.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceRectangle));

        cancellationToken.ThrowIfCancellationRequested();

        lock (_sync)
        {
            if (_bitmap is null)
                throw new ObjectDisposedException(nameof(SkiaRasterImageSource));

            cancellationToken.ThrowIfCancellationRequested();

            var info = new SKImageInfo(
                outputSize.Width,
                outputSize.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Premul);

            using var rendered = new SKBitmap(info);
            using var canvas = new SKCanvas(rendered);
            canvas.Clear(SKColors.White);

            using var paint = new SKPaint
            {
                IsAntialias = true
            };

            var sampling = new SKSamplingOptions(
                SKFilterMode.Linear,
                SKMipmapMode.Linear);

            var sourceRect = new SKRect(
                clipped.Left,
                clipped.Top,
                clipped.Right,
                clipped.Bottom);

            var destinationRect = new SKRect(
                0,
                0,
                outputSize.Width,
                outputSize.Height);

            canvas.DrawBitmap(
                _bitmap,
                sourceRect,
                destinationRect,
                sampling,
                paint);

            canvas.Flush();

            var output = new Bitmap(
                outputSize.Width,
                outputSize.Height,
                PixelFormat.Format32bppArgb);

            output.SetResolution(DpiX, DpiY);

            Rectangle rectangle = new(0, 0, output.Width, output.Height);
            BitmapData data = output.LockBits(
                rectangle,
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);

            try
            {
                IntPtr sourcePtr = rendered.GetPixels();
                int sourceStride = rendered.RowBytes;
                int bytesPerRow = output.Width * 4;
                byte[] row = new byte[bytesPerRow];

                for (int y = 0; y < output.Height; y++)
                {
                    Marshal.Copy(
                        IntPtr.Add(sourcePtr, y * sourceStride),
                        row,
                        0,
                        bytesPerRow);

                    IntPtr destinationPtr =
                        IntPtr.Add(data.Scan0, y * data.Stride);

                    Marshal.Copy(
                        row,
                        0,
                        destinationPtr,
                        bytesPerRow);
                }
            }
            finally
            {
                output.UnlockBits(data);
            }

            return output;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _bitmap?.Dispose();
            _bitmap = null;
        }
    }
}
