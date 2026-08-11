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
                "Slika nema ispravnu DPI vrijednost.");
        }

        (double widthMm, double heightMm) = format switch
        {
            PaperFormat.A4 => (210.0, 297.0),
            PaperFormat.A3 => (297.0, 420.0),
            PaperFormat.A2 => (420.0, 594.0),
            PaperFormat.A1 => (594.0, 841.0),

            _ => throw new ArgumentException(
                "Za cijelu sliku nije potrebno računati crop format.")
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
        float opacity)
    {
        if (cropRectangle.X < 0
            || cropRectangle.Y < 0
            || cropRectangle.Right > sourceImage.Width
            || cropRectangle.Bottom > sourceImage.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cropRectangle),
                "Crop područje izlazi izvan originalne slike.");
        }

        if (opacity < 0f || opacity > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(opacity),
                "Prozirnost mora biti između 0 i 1.");
        }

        Bitmap outputBitmap =
            sourceImage.Clone(
                cropRectangle,
                PixelFormat.Format24bppRgb);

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

        float scale =
            Math.Min(
                widthScale,
                heightScale);

        int watermarkWidth =
            (int)(watermarkImage.Width * scale);

        int watermarkHeight =
            (int)(watermarkImage.Height * scale);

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

    public void SaveInSameFormat(
        Bitmap image,
        string originalPath,
        string outputPath)
    {
        string extension =
            Path.GetExtension(originalPath)
                .ToLowerInvariant();

        if (extension is ".jpg" or ".jpeg")
        {
            SaveJpeg(
                image,
                outputPath,
                100L);

            return;
        }

        if (extension is ".tif" or ".tiff")
        {
            SaveTiff(
                image,
                outputPath);

            return;
        }

        throw new NotSupportedException(
            $"Nepodržani format: {extension}");
    }

    private static void SaveJpeg(
        Image image,
        string outputPath,
        long quality)
    {
        ImageCodecInfo encoder =
            ImageCodecInfo
                .GetImageEncoders()
                .First(codec =>
                    codec.FormatID
                    == ImageFormat.Jpeg.Guid);

        using var parameters =
            new EncoderParameters(1);

        parameters.Param[0] =
            new EncoderParameter(
                Encoder.Quality,
                quality);

        image.Save(
            outputPath,
            encoder,
            parameters);
    }

    private static void SaveTiff(
        Image image,
        string outputPath)
    {
        ImageCodecInfo encoder =
            ImageCodecInfo
                .GetImageEncoders()
                .First(codec =>
                    codec.FormatID
                    == ImageFormat.Tiff.Guid);

        using var parameters =
            new EncoderParameters(1);

        parameters.Param[0] =
            new EncoderParameter(
                Encoder.Compression,
                (long)EncoderValue.CompressionLZW);

        image.Save(
            outputPath,
            encoder,
            parameters);
    }
}