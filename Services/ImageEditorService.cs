using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using WatermarkApp.Models;

namespace WatermarkApp.Services;

public class ImageEditorService
{
    private const float MaxWatermarkWidthPercentage = 0.30f;
    private const float MaxWatermarkHeightPercentage = 0.20f;

    // 100 je stvarao nepotrebno velike JPEG datoteke.
    // 92 daje vrlo visoku kvalitetu uz razumniju kompresiju.
    private const long JpegQuality = 80L;

    public Size GetCropPixelSize(
        PaperFormat format,
        PaperOrientation orientation,
        float dpiX,
        float dpiY)
    {
        if (dpiX <= 0 || dpiY <= 0)
        {
            throw new ArgumentException(
                "Slika nema ispravnu DPI vrijednost.");
        }

        (double widthMm, double heightMm) = format switch
        {
            PaperFormat.A4 => (210.0, 297.0),
            PaperFormat.A3 => (297.0, 420.0),
            PaperFormat.A2 => (420.0, 594.0),
            PaperFormat.A1 => (594.0, 841.0),

            _ => throw new ArgumentException(
                "Za cijelu sliku nije potrebno računati izrez.")
        };

        if (orientation == PaperOrientation.Landscape)
        {
            (widthMm, heightMm) =
                (heightMm, widthMm);
        }

        int widthPixels =
            (int)Math.Round(
                widthMm / 25.4 * dpiX);

        int heightPixels =
            (int)Math.Round(
                heightMm / 25.4 * dpiY);

        return new Size(
            widthPixels,
            heightPixels);
    }

    public Bitmap CreateEditedBitmap(
        Bitmap sourceImage,
        Rectangle cropRectangle,
        PointF? watermarkCenterInSource,
        Image watermarkImage,
        float opacity,
        float watermarkScale)
    {
        if (cropRectangle.X < 0
            || cropRectangle.Y < 0
            || cropRectangle.Right > sourceImage.Width
            || cropRectangle.Bottom > sourceImage.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cropRectangle),
                "Područje izreza izlazi izvan originalne slike.");
        }

        if (opacity < 0f || opacity > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(opacity),
                "Opacity mora biti između 0 i 1.");
        }

        if (watermarkScale <= 0f
            || watermarkScale > 2f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(watermarkScale),
                "Veličina vodenog žiga mora biti između 1% i 200%.");
        }

        // Izrez se radi direktno iz originalne slike.
        // Ne mijenjamo dimenzije piksela.
        Bitmap outputBitmap =
            sourceImage.Clone(
                cropRectangle,
                PixelFormat.Format24bppRgb);

        // Čuvamo DPI originala.
        if (sourceImage.HorizontalResolution > 0
            && sourceImage.VerticalResolution > 0)
        {
            outputBitmap.SetResolution(
                sourceImage.HorizontalResolution,
                sourceImage.VerticalResolution);
        }

        if (watermarkCenterInSource is null)
        {
            return outputBitmap;
        }

        using var graphics =
            Graphics.FromImage(
                outputBitmap);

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
            baseScale
            * watermarkScale;

        int watermarkWidth =
            Math.Max(
                1,
                (int)Math.Round(
                    watermarkImage.Width
                    * finalScale));

        int watermarkHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    watermarkImage.Height
                    * finalScale));

        float localCenterX =
            watermarkCenterInSource.Value.X
            - cropRectangle.X;

        float localCenterY =
            watermarkCenterInSource.Value.Y
            - cropRectangle.Y;

        int x =
            (int)Math.Round(
                localCenterX
                - watermarkWidth / 2f);

        int y =
            (int)Math.Round(
                localCenterY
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

        return outputBitmap;
    }

    // ============================================================
    // SAVE IMAGE
    // ============================================================

    public void SaveImage(
        Bitmap image,
        string outputPath)
    {
        string extension =
            Path.GetExtension(outputPath)
                .ToLowerInvariant();

        switch (extension)
        {
            case ".jpg":
            case ".jpeg":

                SaveJpeg(
                    image,
                    outputPath);

                return;

            case ".tif":
            case ".tiff":

                SaveTiff(
                    image,
                    outputPath);

                return;

            case ".png":

                image.Save(
                    outputPath,
                    ImageFormat.Png);

                return;

            default:

                throw new NotSupportedException(
                    $"Nepodržani izlazni format: {extension}");
        }
    }

    // ============================================================
    // JPEG
    // ============================================================

    private static void SaveJpeg(
        Image image,
        string outputPath)
    {
        ImageCodecInfo jpegEncoder =
            ImageCodecInfo
                .GetImageEncoders()
                .First(codec =>
                    codec.FormatID
                    == ImageFormat.Jpeg.Guid);

        using var encoderParameters =
            new EncoderParameters(1);

        encoderParameters.Param[0] =
            new EncoderParameter(
                Encoder.Quality,
                JpegQuality);

        image.Save(
            outputPath,
            jpegEncoder,
            encoderParameters);
    }

    // ============================================================
    // TIFF
    // ============================================================

    private static void SaveTiff(
        Image image,
        string outputPath)
    {
        ImageCodecInfo tiffEncoder =
            ImageCodecInfo
                .GetImageEncoders()
                .First(codec =>
                    codec.FormatID
                    == ImageFormat.Tiff.Guid);

        using var encoderParameters =
            new EncoderParameters(1);

        encoderParameters.Param[0] =
            new EncoderParameter(
                Encoder.Compression,
                (long)EncoderValue.CompressionLZW);

        image.Save(
            outputPath,
            tiffEncoder,
            encoderParameters);
    }
}