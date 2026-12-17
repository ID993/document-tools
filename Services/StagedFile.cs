namespace WatermarkApp.Services;

internal sealed class StagedFile : IDisposable
{
    private string? _temporaryPath;
    private readonly string _outputPath;

    private StagedFile(string temporaryPath, string outputPath)
    {
        _temporaryPath = temporaryPath;
        _outputPath = outputPath;
    }

    public static void CheckDestination(string outputPath)
    {
        if (DestinationExists(outputPath))
            throw DestinationConflict(outputPath);
    }

    public static void Save(
        string outputPath,
        Action<Stream> write,
        bool overwrite = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!overwrite)
            CheckDestination(outputPath);

        using var staged = Create(outputPath, write);
        cancellationToken.ThrowIfCancellationRequested();
        staged.Publish(overwrite);
    }

    public static StagedFile Create(string outputPath, Action<Stream> write)
    {
        outputPath = Path.GetFullPath(outputPath);
        string temporaryPath = Path.Combine(
            Path.GetDirectoryName(outputPath)!,
            $".{Guid.NewGuid():N}.tmp");

        // A failed exclusive create does not give this operation ownership of the path.
        var stream = new FileStream(
            temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            write(stream);
            stream.Dispose();
            return new StagedFile(temporaryPath, outputPath);
        }
        catch
        {
            try
            {
                stream.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Preserve the original generation error if closing the stream also fails.
            }

            TryDelete(temporaryPath);
            throw;
        }
    }

    public void Publish(bool overwrite = false)
    {
        string temporaryPath = _temporaryPath
            ?? throw new InvalidOperationException("The staged file is no longer available.");
        try
        {
            File.Move(temporaryPath, _outputPath, overwrite);
            _temporaryPath = null;
        }
        catch (IOException ex) when (!overwrite && DestinationExists(_outputPath))
        {
            throw DestinationConflict(_outputPath, ex);
        }
    }

    public void Dispose()
    {
        string? temporaryPath = _temporaryPath;
        _temporaryPath = null;
        if (temporaryPath is not null)
            TryDelete(temporaryPath);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Preserve the original save error if cleanup fails.
        }
    }
}
