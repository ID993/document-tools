using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using WatermarkApp.Models;

namespace WatermarkApp.Services;

public sealed class CropExportService
{
    private readonly ImageEditorService _imageEditorService = new();

    public void SaveCrop(
        IRasterImageSource source,
        Rectangle cropRectangle,
        string outputPath,
        ExportProfile profile,
        PointF? watermarkCenterInSource,
        Image watermarkImage,
        float opacity,
        float watermarkScale,
        CancellationToken cancellationToken = default,
        bool overwrite = false)
    {
        if (cropRectangle.Width <= 0
            || cropRectangle.Height <= 0)
        {
            throw new InvalidOperationException(
                "Izrez mora imati širinu i visinu veću od nule.");
        }

        outputPath = Path.GetFullPath(outputPath);
        if (IsOriginalPath(outputPath, source.SourcePath))
            throw new IOException("Originalna datoteka se ne smije prepisati. Odaberi drugi naziv.");

        ExportSettings settings =
            GetSettings(
                profile,
                source.DpiX,
                source.DpiY);

        double scaleX =
            settings.OutputDpiX
            / source.DpiX;

        double scaleY =
            settings.OutputDpiY
            / source.DpiY;

        int outputWidth =
            Math.Max(
                1,
                (int)Math.Round(
                    cropRectangle.Width * scaleX));

        int outputHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    cropRectangle.Height * scaleY));

        using var output =
            new Bitmap(
                outputWidth,
                outputHeight,
                PixelFormat.Format24bppRgb);

        output.SetResolution(
            settings.OutputDpiX,
            settings.OutputDpiY);

        using (Graphics graphics =
               Graphics.FromImage(output))
        {
            graphics.Clear(Color.White);
        }

        Rectangle imageBounds =
            new(0, 0, source.Width, source.Height);

        Rectangle intersection =
            Rectangle.Intersect(
                cropRectangle,
                imageBounds);

        if (intersection.Width > 0
            && intersection.Height > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int renderedWidth =
                Math.Max(
                    1,
                    (int)Math.Round(
                        intersection.Width * scaleX));

            int renderedHeight =
                Math.Max(
                    1,
                    (int)Math.Round(
                        intersection.Height * scaleY));

            using Bitmap rendered =
                source.RenderRegion(
                    intersection,
                    new Size(
                        renderedWidth,
                        renderedHeight),
                    cancellationToken);

            int destinationX =
                (int)Math.Round(
                    (intersection.X - cropRectangle.X)
                    * scaleX);

            int destinationY =
                (int)Math.Round(
                    (intersection.Y - cropRectangle.Y)
                    * scaleY);

            using Graphics graphics =
                Graphics.FromImage(output);

            graphics.CompositingMode =
                CompositingMode.SourceCopy;

            graphics.CompositingQuality =
                CompositingQuality.HighQuality;

            graphics.InterpolationMode =
                InterpolationMode.HighQualityBicubic;

            graphics.PixelOffsetMode =
                PixelOffsetMode.HighQuality;

            graphics.DrawImage(
                rendered,
                new Rectangle(
                    destinationX,
                    destinationY,
                    renderedWidth,
                    renderedHeight));
        }

        PointF? watermarkCenterInOutput =
            null;

        if (watermarkCenterInSource is not null)
        {
            watermarkCenterInOutput =
                new PointF(
                    (float)(
                        (watermarkCenterInSource.Value.X
                         - cropRectangle.X)
                        * scaleX),
                    (float)(
                        (watermarkCenterInSource.Value.Y
                         - cropRectangle.Y)
                        * scaleY));
        }

        _imageEditorService.ApplyWatermark(
            output,
            watermarkCenterInOutput,
            watermarkImage,
            opacity,
            watermarkScale);

        cancellationToken.ThrowIfCancellationRequested();

        string extension =
            Path.GetExtension(outputPath)
                .ToLowerInvariant();

        switch (extension)
        {
            case ".jpg":
            case ".jpeg":
                StagedFile.Save(
                    outputPath, stream => SaveJpegToStream(output, stream, settings.JpegQuality),
                    overwrite, cancellationToken);
                break;

            case ".tif":
            case ".tiff":
                StagedFile.Save(
                    outputPath, stream => SaveTiff(output, stream), overwrite, cancellationToken);
                break;

            case ".png":
                StagedFile.Save(
                    outputPath, stream => output.Save(stream, ImageFormat.Png), overwrite, cancellationToken);
                break;

            case ".pdf":
                SavePdf(
                    output,
                    outputPath,
                    cropRectangle,
                    source.DpiX,
                    source.DpiY,
                    profile,
                    settings.JpegQuality,
                    overwrite,
                    cancellationToken);
                break;

            default:
                throw new NotSupportedException(
                    $"Nepodržani izlazni format: {extension}");
        }
    }

    internal static bool IsOriginalPath(string outputPath, string? sourcePath) =>
        sourcePath is not null && string.Equals(
            Path.GetFullPath(outputPath), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase);

    private static ExportSettings GetSettings(
        ExportProfile profile,
        float sourceDpiX,
        float sourceDpiY)
    {
        return profile switch
        {
            ExportProfile.Archive =>
                new ExportSettings(
                    sourceDpiX,
                    sourceDpiY,
                    95L),

            ExportProfile.Standard =>
                new ExportSettings(
                    Math.Min(sourceDpiX, 300f),
                    Math.Min(sourceDpiY, 300f),
                    90L),

            ExportProfile.Compact =>
                new ExportSettings(
                    Math.Min(sourceDpiX, 200f),
                    Math.Min(sourceDpiY, 200f),
                    75L),

            _ => throw new ArgumentOutOfRangeException(
                nameof(profile))
        };
    }

    private static void SaveTiff(
        Image image,
        Stream stream)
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
            stream,
            tiffEncoder,
            encoderParameters);
    }

    private static void SavePdf(
        Bitmap image,
        string outputPath,
        Rectangle cropRectangle,
        float sourceDpiX,
        float sourceDpiY,
        ExportProfile profile,
        long jpegQuality,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        double widthPoints =
            cropRectangle.Width
            / sourceDpiX
            * 72.0;

        double heightPoints =
            cropRectangle.Height
            / sourceDpiY
            * 72.0;

        using var imageStream =
            new MemoryStream();

        if (profile == ExportProfile.Archive)
        {
            image.Save(
                imageStream,
                ImageFormat.Png);
        }
        else
        {
            SaveJpegToStream(
                image,
                imageStream,
                jpegQuality);
        }

        imageStream.Position = 0;

        using var document =
            new PdfDocument();

        PdfPage page =
            document.AddPage();

        page.Width =
            XUnit.FromPoint(widthPoints);

        page.Height =
            XUnit.FromPoint(heightPoints);

        using XGraphics graphics =
            XGraphics.FromPdfPage(page);

        using XImage pdfImage =
            XImage.FromStream(imageStream);

        graphics.DrawImage(
            pdfImage,
            0,
            0,
            widthPoints,
            heightPoints);

        StagedPdf.Save(document, outputPath, overwrite, cancellationToken);
    }

    private static void SaveJpegToStream(
        Image image,
        Stream stream,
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

        image.Save(
            stream,
            jpegEncoder,
            encoderParameters);
    }

    private sealed record ExportSettings(
        float OutputDpiX,
        float OutputDpiY,
        long JpegQuality);
}
