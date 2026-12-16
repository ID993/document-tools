using PdfSharp.Pdf;

namespace WatermarkApp.Services;

internal sealed class StagedPdf : IDisposable
{
    private readonly string _temporaryPath;
    private readonly string _outputPath;
    private bool _published;

    private StagedPdf(string temporaryPath, string outputPath)
    {
        _temporaryPath = temporaryPath;
        _outputPath = outputPath;
    }

    public static void CheckDestination(string outputPath)
    {
        if (DestinationExists(outputPath))
            throw DestinationConflict(outputPath);
    }

    public static void Save(PdfDocument document, string outputPath, bool overwrite = false)
    {
        if (!overwrite)
            CheckDestination(outputPath);

        using var staged = Create(document, outputPath);
        staged.Publish(overwrite);
    }

    public static StagedPdf Create(PdfDocument document, string outputPath)
    {
        outputPath = Path.GetFullPath(outputPath);
        string temporaryPath = Path.Combine(
            Path.GetDirectoryName(outputPath)!,
            $".{Guid.NewGuid():N}.tmp");

        var stream = new FileStream(
            temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (stream)
                document.Save(stream);

            return new StagedPdf(temporaryPath, outputPath);
        }
        catch
        {
            TryDelete(temporaryPath);
            throw;
        }
    }

    public void Publish(bool overwrite = false)
    {
        try
        {
            File.Move(_temporaryPath, _outputPath, overwrite);
            _published = true;
        }
        catch (IOException ex) when (!overwrite && DestinationExists(_outputPath))
        {
            throw DestinationConflict(_outputPath, ex);
        }
    }

    public void Dispose()
    {
        if (!_published)
            TryDelete(_temporaryPath);
    }

    private static bool DestinationExists(string path) =>
        File.Exists(path) || Directory.Exists(path);

    private static IOException DestinationConflict(string path, Exception? inner = null) =>
        new($"Izlazna datoteka već postoji i nije prepisana:\n{path}", inner);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Preserve the original save error if cleanup fails.
        }
        catch (UnauthorizedAccessException)
        {
            // Preserve the original save error if cleanup fails.
        }
    }
}
