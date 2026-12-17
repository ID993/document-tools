using System.Drawing.Imaging;

namespace WatermarkApp.Services;

public class ImageWatermarkService
{
    private const float MaxWatermarkWidthPercentage = 0.15f;
    private const float MaxWatermarkHeightPercentage = 0.10f;
    private const long JpegQuality = 80L;
    private readonly Func<Stream> _openWatermark;

    public ImageWatermarkService() : this(EmbeddedResourceHelper.GetWatermarkStream)
    {
    }

    internal ImageWatermarkService(Func<Stream> openWatermark)
    {
        _openWatermark = openWatermark;
    }

    public void ApplyWatermark(
        string inputPath,
        string outputPath,
        float opacity = 0.15f)
    {
        if (opacity < 0f || opacity > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(opacity),
                "Prozirnost mora biti između 0 i 1.");
        }

        inputPath = Path.GetFullPath(inputPath);
        outputPath = Path.GetFullPath(outputPath);
        if (string.Equals(inputPath, outputPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Originalna datoteka se ne smije prepisati.");

        StagedFile.CheckDestination(outputPath);

        using var originalImage =
            Image.FromFile(inputPath);

        using var watermarkStream =
            _openWatermark();

        using var watermarkImage =
            Image.FromStream(watermarkStream);

        using var outputBitmap = new Bitmap(
            originalImage.Width,
            originalImage.Height,
            PixelFormat.Format32bppArgb);

        if (originalImage.HorizontalResolution > 0
            && originalImage.VerticalResolution > 0)
        {
            outputBitmap.SetResolution(
                originalImage.HorizontalResolution,
                originalImage.VerticalResolution);
        }

        using var graphics =
            Graphics.FromImage(outputBitmap);

        graphics.CompositingMode =
            System.Drawing.Drawing2D.CompositingMode.SourceOver;

        graphics.CompositingQuality =
            System.Drawing.Drawing2D.CompositingQuality.HighQuality;

        graphics.InterpolationMode =
            System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

        graphics.SmoothingMode =
            System.Drawing.Drawing2D.SmoothingMode.HighQuality;

        graphics.PixelOffsetMode =
            System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;

        graphics.DrawImage(
            originalImage,
            new Rectangle(
                0,
                0,
                originalImage.Width,
                originalImage.Height),
            0,
            0,
            originalImage.Width,
            originalImage.Height,
            GraphicsUnit.Pixel);

        float widthScale =
            (originalImage.Width * MaxWatermarkWidthPercentage)
            / watermarkImage.Width;

        float heightScale =
            (originalImage.Height * MaxWatermarkHeightPercentage)
            / watermarkImage.Height;

        float scale =
            Math.Min(widthScale, heightScale);

        int watermarkWidth =
            (int)(watermarkImage.Width * scale);

        int watermarkHeight =
            (int)(watermarkImage.Height * scale);

        int x =
            (originalImage.Width - watermarkWidth) / 2;

        int y =
            (originalImage.Height - watermarkHeight) / 2;

        using var imageAttributes =
            new ImageAttributes();

        var colorMatrix = new ColorMatrix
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

        var destinationRectangle =
            new Rectangle(
                x,
                y,
                watermarkWidth,
                watermarkHeight);

        graphics.DrawImage(
            watermarkImage,
            destinationRectangle,
            0,
            0,
            watermarkImage.Width,
            watermarkImage.Height,
            GraphicsUnit.Pixel,
            imageAttributes);

        SaveImage(
            outputBitmap,
            outputPath);
    }

    private static void SaveImage(
        Image image,
        string outputPath)
    {
        string extension =
            Path.GetExtension(outputPath)
                .ToLowerInvariant();

        if (extension is ".jpg" or ".jpeg")
        {
            StagedFile.Save(
                outputPath, stream => SaveJpeg(image, stream, JpegQuality), overwrite: false);

            return;
        }

        if (extension == ".png")
        {
            StagedFile.Save(
                outputPath, stream => image.Save(stream, ImageFormat.Png), overwrite: false);

            return;
        }

        throw new NotSupportedException(
            $"Nepodržani format slike: {extension}");
    }

    private static void SaveJpeg(
        Image image,
        Stream stream,
        long quality)
    {
        ImageCodecInfo jpegEncoder =
            ImageCodecInfo
                .GetImageEncoders()
                .First(codec =>
                    codec.FormatID == ImageFormat.Jpeg.Guid);

        using var encoderParameters =
            new EncoderParameters(1);

        encoderParameters.Param[0] =
            new EncoderParameter(
                Encoder.Quality,
                quality);

        image.Save(
            stream,
            jpegEncoder,
            encoderParameters);
    }
}
