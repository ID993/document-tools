using System.Drawing.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace WatermarkApp.Services;

public class PdfWatermarkService
{
    private const double MaxWatermarkWidthPercentage = 0.15;
    private const double MaxWatermarkHeightPercentage = 0.10;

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

        using var document = PdfReader.Open(
            inputPath,
            PdfDocumentOpenMode.Modify);

        using var watermarkStream = CreateTransparentWatermark(opacity);

        using var watermarkImage =
            XImage.FromStream(watermarkStream);

        foreach (var page in document.Pages)
        {
            DrawWatermark(page, watermarkImage);
        }

        StagedPdf.Save(document, outputPath);
    }

    public void ExtractPageAndApplyWatermark(
        string inputPath,
        string outputPath,
        int pageNumber,
        float opacity = 0.15f)
    {
        using var inputDocument = PdfReader.Open(
            inputPath,
            PdfDocumentOpenMode.Import);

        if (pageNumber < 1 || pageNumber > inputDocument.PageCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                $"PDF ima {inputDocument.PageCount} stranica. " +
                $"Broj stranice mora biti između 1 i {inputDocument.PageCount}.");
        }

        using var outputDocument = new PdfDocument();

        PdfPage sourcePage =
            inputDocument.Pages[pageNumber - 1];

        PdfPage importedPage =
            outputDocument.AddPage(sourcePage);

        using var watermarkStream = CreateTransparentWatermark(opacity);

        using var watermarkImage =
            XImage.FromStream(watermarkStream);

        DrawWatermark(
            importedPage,
            watermarkImage);

        StagedPdf.Save(outputDocument, outputPath);
    }

    public int GetPageCount(string inputPath)
    {
        using var document = PdfReader.Open(
            inputPath,
            PdfDocumentOpenMode.Import);

        return document.PageCount;
    }

    private static void DrawWatermark(PdfPage page, XImage watermarkImage)
    {
        using var graphics = XGraphics.FromPdfPage(
            page,
            XGraphicsPdfPageOptions.Append);

        PdfRectangle visibleBox =
            page.EffectiveCropBoxReadOnly;

        double visibleX =
            visibleBox.X1;

        double visibleY =
            visibleBox.Y1;

        double visibleWidth =
            visibleBox.X2 - visibleBox.X1;

        double visibleHeight =
            visibleBox.Y2 - visibleBox.Y1;

        double widthScale =
            (visibleWidth * MaxWatermarkWidthPercentage)
            / watermarkImage.PointWidth;

        double heightScale =
            (visibleHeight * MaxWatermarkHeightPercentage)
            / watermarkImage.PointHeight;

        double scale =
            Math.Min(widthScale, heightScale);

        double watermarkWidth =
            watermarkImage.PointWidth * scale;

        double watermarkHeight =
            watermarkImage.PointHeight * scale;

        double x =
            visibleX +
            (visibleWidth - watermarkWidth) / 2;

        double y =
            visibleY +
            (visibleHeight - watermarkHeight) / 2;

        graphics.DrawImage(
            watermarkImage,
            x,
            y,
            watermarkWidth,
            watermarkHeight);
    }

    private static MemoryStream CreateTransparentWatermark(float opacity)
    {
        using var watermarkStream =
        EmbeddedResourceHelper.GetWatermarkStream();

        using var originalWatermark =
            Image.FromStream(watermarkStream);

        using var transparentBitmap = new Bitmap(
            originalWatermark.Width,
            originalWatermark.Height,
            PixelFormat.Format32bppArgb);

        using var graphics =
            Graphics.FromImage(transparentBitmap);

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

        graphics.DrawImage(
            originalWatermark,
            new Rectangle(
                0,
                0,
                originalWatermark.Width,
                originalWatermark.Height),
            0,
            0,
            originalWatermark.Width,
            originalWatermark.Height,
            GraphicsUnit.Pixel,
            imageAttributes);

        var stream = new MemoryStream();

        transparentBitmap.Save(
            stream,
            ImageFormat.Png);

        stream.Position = 0;

        return stream;
    }
}