namespace WatermarkApp.Services;

public sealed class SingleImageDocumentSource : IEditorDocumentSource
{
    public string SourcePath { get; }
    public string DisplayName => Path.GetFileName(SourcePath);
    public int PageCount => 1;
    public string FormatDescription { get; }

    public SingleImageDocumentSource(string filePath)
    {
        SourcePath = filePath;
        string extension = Path.GetExtension(filePath).ToLowerInvariant();
        FormatDescription = extension.TrimStart('.').ToUpperInvariant();
    }

    public IRasterImageSource OpenPage(int pageIndex)
    {
        if (pageIndex != 0)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));

        return RasterImageSourceFactory.Open(SourcePath);
    }

    public void Dispose()
    {
    }
}
