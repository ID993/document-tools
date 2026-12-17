using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace WatermarkApp.Services;

public class PdfPageSplitService
{
    private const string InvalidPageBounds = "PDF stranica nema valjane vidljive granice.";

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

        var (leftRectangle, rightRectangle) = GetSplitRectangles(sourcePage);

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

    private static (PdfRectangle Left, PdfRectangle Right) GetSplitRectangles(PdfPage page)
    {
        PdfRectangle mediaBox = page.MediaBoxReadOnly;
        PdfRectangle cropBox = page.EffectiveCropBoxReadOnly;
        if (!HasValidBounds(mediaBox) || !HasValidBounds(cropBox))
            throw new InvalidDataException(InvalidPageBounds);

        double x1 = Math.Max(Math.Min(mediaBox.X1, mediaBox.X2), Math.Min(cropBox.X1, cropBox.X2));
        double y1 = Math.Max(Math.Min(mediaBox.Y1, mediaBox.Y2), Math.Min(cropBox.Y1, cropBox.Y2));
        double x2 = Math.Min(Math.Max(mediaBox.X1, mediaBox.X2), Math.Max(cropBox.X1, cropBox.X2));
        double y2 = Math.Min(Math.Max(mediaBox.Y1, mediaBox.Y2), Math.Max(cropBox.Y1, cropBox.Y2));
        if (x1 >= x2 || y1 >= y2)
            throw new InvalidDataException(InvalidPageBounds);

        int rotation = GetNormalizedRotation(page);
        // A quarter turn makes the displayed horizontal axis follow the PDF's Y axis.
        bool splitAlongX = rotation is 0 or 180;
        double start = splitAlongX ? x1 : y1;
        double end = splitAlongX ? x2 : y2;
        double middle = start + (end - start) / 2.0;
        if (middle <= start || middle >= end)
            throw new InvalidDataException(InvalidPageBounds);

        var lower = new PdfRectangle(
            new XPoint(x1, y1),
            splitAlongX ? new XPoint(middle, y2) : new XPoint(x2, middle));
        var higher = new PdfRectangle(
            splitAlongX ? new XPoint(middle, y1) : new XPoint(x1, middle),
            new XPoint(x2, y2));

        return rotation is 180 or 270 ? (higher, lower) : (lower, higher);
    }

    private static bool HasValidBounds(PdfRectangle box)
    {
        double width = box.X2 - box.X1;
        double height = box.Y2 - box.Y1;
        return double.IsFinite(width) && width != 0 && double.IsFinite(height) && height != 0;
    }

    private static int GetNormalizedRotation(PdfPage page)
    {
        int rotation;
        try
        {
            rotation = page.Rotate;
        }
        catch (InvalidCastException ex)
        {
            throw new InvalidDataException("PDF stranica nema valjanu rotaciju.", ex);
        }

        if (rotation % 90 != 0)
            throw new InvalidDataException($"Rotacija PDF stranice od {rotation}° nije podržana.");

        return (rotation % 360 + 360) % 360;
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
