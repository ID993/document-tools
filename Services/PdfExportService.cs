using System.Drawing;
using System.Drawing.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace WatermarkApp.Services;

public class PdfExportService
{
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

        double widthPoints =
            image.Width
            / (double)image.HorizontalResolution
            * 72.0;

        double heightPoints =
            image.Height
            / (double)image.VerticalResolution
            * 72.0;

        using var document =
            new PdfDocument();

        var page =
            document.AddPage();

        page.Width =
            XUnit.FromPoint(widthPoints);

        page.Height =
            XUnit.FromPoint(heightPoints);

        using var graphics =
            XGraphics.FromPdfPage(page);

        using var imageStream =
            new MemoryStream();

        image.Save(
            imageStream,
            ImageFormat.Png);

        imageStream.Position = 0;

        using var pdfImage =
            XImage.FromStream(imageStream);

        graphics.DrawImage(
            pdfImage,
            0,
            0,
            widthPoints,
            heightPoints);

        document.Save(outputPath);
    }
}