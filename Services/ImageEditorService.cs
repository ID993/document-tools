using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using WatermarkApp.Models;

namespace WatermarkApp.Services;

public class ImageEditorService
{
    private const float MaxWatermarkWidthPercentage = 0.30f;
    private const float MaxWatermarkHeightPercentage = 0.20f;

    public Size GetCropPixelSize(
        PaperFormat format,
        PaperOrientation orientation,
        float dpiX,
        float dpiY)
    {
        if (dpiX <= 0 || dpiY <= 0)
        {
            throw new ArgumentException(
                "DPI mora biti veći od nule.");
        }

        (double widthMm, double heightMm) =
            format switch
            {
                PaperFormat.A4 => (210.0, 297.0),
                PaperFormat.A3 => (297.0, 420.0),
                PaperFormat.A2 => (420.0, 594.0),
                PaperFormat.A1 => (594.0, 841.0),

                _ => throw new ArgumentException(
                    "Odabrani format nema fiksnu fizičku veličinu.")
            };

        if (orientation == PaperOrientation.Landscape)
        {
            (widthMm, heightMm) =
                (heightMm, widthMm);
        }

        int widthPixels =
            Math.Max(
                1,
                (int)Math.Round(
                    widthMm / 25.4 * dpiX));

        int heightPixels =
            Math.Max(
                1,
                (int)Math.Round(
                    heightMm / 25.4 * dpiY));

        return new Size(
            widthPixels,
            heightPixels);
    }

    public void ApplyWatermark(
        Bitmap outputBitmap,
        PointF? watermarkCenterInOutput,
        Image watermarkImage,
        float opacity,
        float watermarkScale)
    {
        if (watermarkCenterInOutput is null)
            return;

        if (opacity < 0f || opacity > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(opacity),
                "Opacity mora biti između 0 i 1.");
        }

        if (watermarkScale <= 0f || watermarkScale > 2f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(watermarkScale),
                "Veličina vodenog žiga mora biti između 1% i 200%.");
        }

        using Graphics graphics =
            Graphics.FromImage(outputBitmap);

        graphics.CompositingMode =
            CompositingMode.SourceOver;

        graphics.CompositingQuality =
            CompositingQuality.HighQuality;

        graphics.InterpolationMode =
            InterpolationMode.HighQualityBicubic;

        graphics.SmoothingMode =
            SmoothingMode.HighQuality;

        graphics.PixelOffsetMode =
            PixelOffsetMode.HighQuality;

        float widthScale =
            (outputBitmap.Width
             * MaxWatermarkWidthPercentage)
            / watermarkImage.Width;

        float heightScale =
            (outputBitmap.Height
             * MaxWatermarkHeightPercentage)
            / watermarkImage.Height;

        float baseScale =
            Math.Min(
                widthScale,
                heightScale);

        float finalScale =
            baseScale * watermarkScale;

        int watermarkWidth =
            Math.Max(
                1,
                (int)Math.Round(
                    watermarkImage.Width * finalScale));

        int watermarkHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    watermarkImage.Height * finalScale));

        int x =
            (int)Math.Round(
                watermarkCenterInOutput.Value.X
                - watermarkWidth / 2f);

        int y =
            (int)Math.Round(
                watermarkCenterInOutput.Value.Y
                - watermarkHeight / 2f);

        using var imageAttributes =
            new ImageAttributes();

        var colorMatrix =
            new ColorMatrix
            {
                Matrix00 = 1f,
                Matrix11 = 1f,
                Matrix22 = 1f,
                Matrix33 = opacity,
                Matrix44 = 1f
            };

        imageAttributes.SetColorMatrix(
            colorMatrix,
            ColorMatrixFlag.Default,
            ColorAdjustType.Bitmap);

        graphics.DrawImage(
            watermarkImage,
            new Rectangle(
                x,
                y,
                watermarkWidth,
                watermarkHeight),
            0,
            0,
            watermarkImage.Width,
            watermarkImage.Height,
            GraphicsUnit.Pixel,
            imageAttributes);
    }
}
