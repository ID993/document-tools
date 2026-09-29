namespace WatermarkApp.Services;

public interface IEditorDocumentSource : IDisposable
{
    string SourcePath { get; }
    string DisplayName { get; }
    int PageCount { get; }
    string FormatDescription { get; }

    IRasterImageSource OpenPage(int pageIndex);
}
