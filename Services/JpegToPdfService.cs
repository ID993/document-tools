using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace WatermarkApp.Services;

public class JpegToPdfService
{
    public void ConvertImage(
        string inputPath,
        string outputPath)
    {
        if (!File.Exists(inputPath))
        {
            throw new FileNotFoundException(
                "Ulazna datoteka ne postoji.",
                inputPath);
        }

        string extension =
            Path.GetExtension(inputPath)
                .ToLowerInvariant();

        if (extension is not (".jpg" or ".jpeg"))
        {
            throw new NotSupportedException(
                "Podržane su samo JPG i JPEG datoteke.");
        }

        if (File.Exists(outputPath))
        {
            throw new IOException(
                "Izlazna datoteka već postoji.");
        }

        using var document = new PdfDocument();

        using var image = XImage.FromFile(inputPath);

        PdfPage page = document.AddPage();

        double width = image.PointWidth;

        double height =
            width * image.PixelHeight / image.PixelWidth;

        page.Width = XUnit.FromPoint(width);
        page.Height = XUnit.FromPoint(height);


        using (var graphics = XGraphics.FromPdfPage(page))
        {
            graphics.DrawImage(
                image,
                0,
                0,
                width,
                height);
        }

        string temporaryPath =
            outputPath + "." + Guid.NewGuid() + ".tmp";

        try
        {
            document.Save(temporaryPath);

            File.Move(temporaryPath, outputPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public (
    int Converted,
    int Skipped,
    List<string> Errors
) ConvertFolder(
    string inputFolder,
    string outputFolder,
    IProgress<int>? progress = null)
    {
        if (!Directory.Exists(inputFolder))
        {
            throw new DirectoryNotFoundException(
                "Ulazni folder ne postoji.");
        }

        string[] imagePaths = Directory
            .EnumerateFiles(inputFolder)
            .Where(path =>
                Path.GetExtension(path)
                    .ToLowerInvariant() is ".jpg" or ".jpeg")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (imagePaths.Length == 0)
        {
            throw new InvalidOperationException(
                "Ulazni folder ne sadrži JPEG datoteke.");
        }

        Directory.CreateDirectory(outputFolder);

        int converted = 0;
        int skipped = 0;
        int processed = 0;

        var errors = new List<string>();

        progress?.Report(0);

        foreach (string imagePath in imagePaths)
        {
            string fileName =
                Path.GetFileNameWithoutExtension(imagePath);

            string outputPath =
                Path.Combine(outputFolder, $"{fileName}.pdf");

            try
            {
                if (File.Exists(outputPath))
                {
                    skipped++;
                }
                else
                {
                    ConvertImage(imagePath, outputPath);
                    converted++;
                }
            }
            catch (Exception ex)
            {
                errors.Add(
                    $"{Path.GetFileName(imagePath)}: {ex.Message}");
            }
            finally
            {
                processed++;

                int percentage =
                    (int)(processed * 100.0 / imagePaths.Length);

                progress?.Report(percentage);
            }
        }

        return (converted, skipped, errors);
    }
}