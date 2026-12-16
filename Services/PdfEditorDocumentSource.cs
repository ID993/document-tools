using System.Diagnostics;
using PDFiumCore;

namespace WatermarkApp.Services;

public sealed class PdfEditorDocumentSource : IEditorDocumentSource
{
    private readonly HashSet<PdfPageRasterImageSource> _openPages = new();
    private FpdfDocumentT? _document;

    public string SourcePath { get; }
    public string DisplayName => Path.GetFileName(SourcePath);
    public int PageCount { get; }
    public string FormatDescription => "PDF";

    public PdfEditorDocumentSource(string filePath)
    {
        SourcePath = filePath;
        lock (PdfiumRuntime.SyncRoot)
        {
            PdfiumRuntime.EnsureInitialized();
            FpdfDocumentT document = fpdfview.FPDF_LoadDocument(filePath, null);
            if (document is null)
                throw new InvalidOperationException("PDFium nije mogao otvoriti PDF dokument.");

            try
            {
                PageCount = fpdfview.FPDF_GetPageCount(document);
                if (PageCount <= 0)
                    throw new InvalidOperationException("PDF nema čitljivih stranica.");

                _document = document;
            }
            catch
            {
                fpdfview.FPDF_CloseDocument(document);
                throw;
            }
        }
    }

    public IRasterImageSource OpenPage(int pageIndex)
    {
        lock (PdfiumRuntime.SyncRoot)
        {
            GetDocumentLocked();

            if (pageIndex < 0 || pageIndex >= PageCount)
                throw new ArgumentOutOfRangeException(nameof(pageIndex));

            return new PdfPageRasterImageSource(this, pageIndex);
        }
    }

    internal FpdfDocumentT GetDocumentLocked()
    {
        Debug.Assert(Monitor.IsEntered(PdfiumRuntime.SyncRoot));
        return _document ?? throw new ObjectDisposedException(nameof(PdfEditorDocumentSource));
    }

    internal void RegisterPageLocked(PdfPageRasterImageSource page)
    {
        Debug.Assert(Monitor.IsEntered(PdfiumRuntime.SyncRoot));
        _openPages.Add(page);
    }

    internal void UnregisterPageLocked(PdfPageRasterImageSource page)
    {
        Debug.Assert(Monitor.IsEntered(PdfiumRuntime.SyncRoot));
        _openPages.Remove(page);
    }

    public void Dispose()
    {
        lock (PdfiumRuntime.SyncRoot)
        {
            if (_document is null)
                return;

            // Closing a page here leaves the collection intact until iteration is complete.
            foreach (PdfPageRasterImageSource page in _openPages)
                page.CloseLocked();

            _openPages.Clear();
            fpdfview.FPDF_CloseDocument(_document);
            _document = null;
        }
    }
}
