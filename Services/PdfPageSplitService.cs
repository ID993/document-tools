using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace WatermarkApp.Services;

public class PdfPageSplitService
{
    public void SplitPage(
        string inputPath,
        int pageNumber,
        string leftOutputPath,
        string rightOutputPath)
    {
        StagedPdf.CheckDestination(leftOutputPath);
        StagedPdf.CheckDestination(rightOutputPath);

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

        PdfPage sourcePage =
            inputDocument.Pages[pageNumber - 1];

        PdfRectangle visibleBox =
            sourcePage.EffectiveCropBoxReadOnly;

        double x1 = visibleBox.X1;
        double y1 = visibleBox.Y1;
        double x2 = visibleBox.X2;
        double y2 = visibleBox.Y2;

        double middleX =
            x1 + ((x2 - x1) / 2.0);

        var leftRectangle = new PdfRectangle(
            new XPoint(x1, y1),
            new XPoint(middleX, y2));

        var rightRectangle = new PdfRectangle(
            new XPoint(middleX, y1),
            new XPoint(x2, y2));

        using var left = StageCroppedPdf(
            sourcePage,
            leftRectangle,
            leftOutputPath);

        using var right = StageCroppedPdf(
            sourcePage,
            rightRectangle,
            rightOutputPath);

        left.Publish();
        try
        {
            right.Publish();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"Lijevi PDF je spremljen:\n{leftOutputPath}\n\n" +
                $"Desni PDF nije spremljen:\n{rightOutputPath}\n\n{ex.Message}",
                ex);
        }
    }

    private static StagedPdf StageCroppedPdf(
        PdfPage sourcePage,
        PdfRectangle cropRectangle,
        string outputPath)
    {
        using var outputDocument =
            new PdfDocument();

        PdfPage page =
            outputDocument.AddPage(sourcePage);

        page.MediaBox = cropRectangle;
        page.CropBox = cropRectangle;
        page.TrimBox = cropRectangle;
        page.BleedBox = cropRectangle;
        page.ArtBox = cropRectangle;

        return StagedPdf.Create(outputDocument, outputPath);
    }
}