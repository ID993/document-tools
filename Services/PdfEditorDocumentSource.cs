using PDFiumCore;

namespace WatermarkApp.Services;

public sealed class PdfEditorDocumentSource : IEditorDocumentSource
{
    private bool _disposed;

    internal object SyncRoot { get; } = new();
    internal FpdfDocumentT Document { get; private set; }

    public string SourcePath { get; }
    public string DisplayName => Path.GetFileName(SourcePath);
    public int PageCount { get; }
    public string FormatDescription => "PDF";

    public PdfEditorDocumentSource(string filePath)
    {
        PdfiumRuntime.EnsureInitialized();

        SourcePath = filePath;
        Document = fpdfview.FPDF_LoadDocument(filePath, null);

        if (Document is null)
        {
            throw new InvalidOperationException(
                "PDFium nije mogao otvoriti PDF dokument.");
        }

        PageCount = fpdfview.FPDF_GetPageCount(Document);

        if (PageCount <= 0)
        {
            fpdfview.FPDF_CloseDocument(Document);
            throw new InvalidOperationException(
                "PDF nema čitljivih stranica.");
        }
    }

    public IRasterImageSource OpenPage(int pageIndex)
    {
        ThrowIfDisposed();

        if (pageIndex < 0 || pageIndex >= PageCount)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));

        return new PdfPageRasterImageSource(this, pageIndex);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PdfEditorDocumentSource));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (SyncRoot)
        {
            if (_disposed)
                return;

            fpdfview.FPDF_CloseDocument(Document);
            _disposed = true;
        }
    }
}
