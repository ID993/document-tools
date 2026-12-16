using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace WatermarkApp.Services;

public class PdfExportService
{
    // Photoshop-like:
    //
    // Bicubic downsampling to 300 ppi
    // for images above 450 ppi.
    private const float DownsampleThresholdDpi = 450f;
    private const float TargetDpi = 300f;

    // Aproksimacija Photoshop "JPEG / Medium".
    private const long PdfJpegQuality = 50L;

    public void SaveBitmapAsPdf(
        Bitmap image,
        string outputPath)
    {
        if (image.HorizontalResolution <= 0
            || image.VerticalResolution <= 0)
        {
            throw new InvalidOperationException(
                "Slika nema ispravnu DPI vrijednost.");
        }

        Bitmap? downsampledImage =
            null;

        try
        {
            Image imageForPdf =
                image;

            if (ShouldDownsample(
                image))
            {
                downsampledImage =
                    DownsampleImage(
                        image);

                imageForPdf =
                    downsampledImage;
            }

            // Fizička veličina stranice mora ostati ista.
            //
            // px / DPI = inch
            // inch * 72 = PDF points
            double widthPoints =
                imageForPdf.Width
                / (double)imageForPdf.HorizontalResolution
                * 72.0;

            double heightPoints =
                imageForPdf.Height
                / (double)imageForPdf.VerticalResolution
                * 72.0;

            using var jpegStream =
                CreateJpegStream(
                    imageForPdf,
                    PdfJpegQuality);

            using var document =
                new PdfDocument();

            var page =
                document.AddPage();

            page.Width =
                XUnit.FromPoint(
                    widthPoints);

            page.Height =
                XUnit.FromPoint(
                    heightPoints);

            using var graphics =
                XGraphics.FromPdfPage(
                    page);

            using var pdfImage =
                XImage.FromStream(
                    jpegStream);

            graphics.DrawImage(
                pdfImage,
                0,
                0,
                widthPoints,
                heightPoints);

            StagedPdf.Save(
                document,
                outputPath);
        }
        finally
        {
            downsampledImage?.Dispose();
        }
    }

    // ============================================================
    // DOWNSAMPLING
    // ============================================================

    private static bool ShouldDownsample(
        Image image)
    {
        return
            image.HorizontalResolution
                > DownsampleThresholdDpi

            ||

            image.VerticalResolution
                > DownsampleThresholdDpi;
    }

    private static Bitmap DownsampleImage(
        Image source)
    {
        float sourceDpiX =
            source.HorizontalResolution;

        float sourceDpiY =
            source.VerticalResolution;

        float outputDpiX =
            sourceDpiX
                > DownsampleThresholdDpi
                ? TargetDpi
                : sourceDpiX;

        float outputDpiY =
            sourceDpiY
                > DownsampleThresholdDpi
                ? TargetDpi
                : sourceDpiY;

        // Fizička veličina mora ostati identična.
        double widthInches =
            source.Width
            / sourceDpiX;

        double heightInches =
            source.Height
            / sourceDpiY;

        int newWidth =
            Math.Max(
                1,
                (int)Math.Round(
                    widthInches
                    * outputDpiX));

        int newHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    heightInches
                    * outputDpiY));

        var output =
            new Bitmap(
                newWidth,
                newHeight,
                PixelFormat.Format24bppRgb);

        output.SetResolution(
            outputDpiX,
            outputDpiY);

        using var graphics =
            Graphics.FromImage(
                output);

        graphics.CompositingMode =
            CompositingMode.SourceCopy;

        graphics.CompositingQuality =
            CompositingQuality.HighQuality;

        graphics.InterpolationMode =
            InterpolationMode.HighQualityBicubic;

        graphics.SmoothingMode =
            SmoothingMode.HighQuality;

        graphics.PixelOffsetMode =
            PixelOffsetMode.HighQuality;

        graphics.DrawImage(
            source,
            new Rectangle(
                0,
                0,
                newWidth,
                newHeight),
            0,
            0,
            source.Width,
            source.Height,
            GraphicsUnit.Pixel);

        return output;
    }

    // ============================================================
    // JPEG MEDIUM
    // ============================================================

    private static MemoryStream CreateJpegStream(
        Image image,
        long quality)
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
                quality);

        var stream =
            new MemoryStream();

        image.Save(
            stream,
            jpegEncoder,
            encoderParameters);

        stream.Position =
            0;

        return stream;
    }
}