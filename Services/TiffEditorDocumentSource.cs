using BitMiracle.LibTiff.Classic;

namespace WatermarkApp.Services;

public sealed class TiffEditorDocumentSource : IEditorDocumentSource
{
    public string SourcePath { get; }
    public string DisplayName => Path.GetFileName(SourcePath);
    public int PageCount { get; }
    public string FormatDescription => "TIFF";

    public TiffEditorDocumentSource(string filePath)
    {
        SourcePath = filePath;

        using Tiff tif =
            Tiff.Open(filePath, "r")
            ?? throw new InvalidOperationException(
                "TIFF nije moguće otvoriti.");

        PageCount = Math.Max(1, (int)tif.NumberOfDirectories());
    }

    public IRasterImageSource OpenPage(int pageIndex)
    {
        if (pageIndex < 0 || pageIndex >= PageCount)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));

        return new TiffRasterImageSource(SourcePath, pageIndex);
    }

    public void Dispose()
    {
    }
}
