using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using PDFiumCore;

namespace WatermarkApp.Services;

public sealed class PdfPageRasterImageSource : IRasterImageSource
{
    // PDF nema jedan "izvorni DPI". Ova vrijednost definira koordinatnu
    // mrežu editora i fizičku veličinu A-formata. Pri zoomu PDFium i dalje
    // ponovno renderira vektore/tekst u traženoj izlaznoj rezoluciji.
    private const float WorkingDpi = 300f;

    private readonly PdfEditorDocumentSource _owner;
    private FpdfPageT? _page;

    public string SourcePath => _owner.SourcePath;
    public int PageIndex { get; }
    public int Width { get; }
    public int Height { get; }
    public float DpiX => WorkingDpi;
    public float DpiY => WorkingDpi;
    public bool DpiWasAssumed => false;
    public string DpiInfo =>
        "PDF radna mreža: 300 DPI (tekst/vektori se ponovno renderiraju pri zoomu)";

    public PdfPageRasterImageSource(
        PdfEditorDocumentSource owner,
        int pageIndex)
    {
        _owner = owner;
        PageIndex = pageIndex;

        lock (PdfiumRuntime.SyncRoot)
        {
            FpdfDocumentT document = _owner.GetDocumentLocked();
            FpdfPageT page = fpdfview.FPDF_LoadPage(document, pageIndex);

            if (page is null)
            {
                throw new InvalidOperationException(
                    $"PDF stranicu {pageIndex + 1} nije moguće otvoriti.");
            }

            try
            {
                double widthPoints = 0;
                double heightPoints = 0;
                int ok = fpdfview.FPDF_GetPageSizeByIndex(
                    document, pageIndex, ref widthPoints, ref heightPoints);

                if (ok == 0 || widthPoints <= 0 || heightPoints <= 0)
                    throw new InvalidOperationException("PDF stranica nema valjane dimenzije.");

                Width = Math.Max(1, (int)Math.Ceiling(widthPoints / 72.0 * WorkingDpi));
                Height = Math.Max(1, (int)Math.Ceiling(heightPoints / 72.0 * WorkingDpi));

                _owner.RegisterPageLocked(this);
                _page = page;
            }
            catch
            {
                fpdfview.FPDF_ClosePage(page);
                throw;
            }
        }
    }

    public Bitmap RenderRegion(
        Rectangle sourceRectangle,
        Size outputSize,
        CancellationToken cancellationToken = default)
    {
        if (outputSize.Width <= 0 || outputSize.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSize));

        Rectangle bounds = new(0, 0, Width, Height);
        Rectangle region = Rectangle.Intersect(sourceRectangle, bounds);

        if (region.Width <= 0 || region.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceRectangle));

        cancellationToken.ThrowIfCancellationRequested();

        double scaleX = outputSize.Width / (double)region.Width;
        double scaleY = outputSize.Height / (double)region.Height;
        int fullPageWidth = Math.Max(1, (int)Math.Ceiling(Width * scaleX));
        int fullPageHeight = Math.Max(1, (int)Math.Ceiling(Height * scaleY));
        int startX = -(int)Math.Round(region.X * scaleX);
        int startY = -(int)Math.Round(region.Y * scaleY);
        int flags = (int)(
            RenderFlags.RenderAnnotations
            | RenderFlags.OptimizeTextForLcd
            | RenderFlags.LimitImageCacheSize);

        var output = new Bitmap(outputSize.Width, outputSize.Height, PixelFormat.Format32bppArgb);
        try
        {
            output.SetResolution(WorkingDpi, WorkingDpi);
            BitmapData data = output.LockBits(
                new Rectangle(Point.Empty, outputSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[outputSize.Width * 4];

                // Cancellation is checked on both sides of the wait. It cannot interrupt the monitor or a native render.
                cancellationToken.ThrowIfCancellationRequested();
                lock (PdfiumRuntime.SyncRoot)
                {
                    FpdfPageT page = _page ?? throw new ObjectDisposedException(nameof(PdfPageRasterImageSource));
                    cancellationToken.ThrowIfCancellationRequested();

                    FpdfBitmapT bitmap = fpdfview.FPDFBitmapCreateEx(
                        outputSize.Width, outputSize.Height, (int)FPDFBitmapFormat.BGRA, IntPtr.Zero, 0);
                    if (bitmap is null)
                        throw new InvalidOperationException("PDFium nije mogao alocirati bitmapu za prikaz.");

                    try
                    {
                        fpdfview.FPDFBitmapFillRect(
                            bitmap, 0, 0, outputSize.Width, outputSize.Height, 0xFFFFFFFFUL);
                        fpdfview.FPDF_RenderPageBitmap(
                            bitmap, page, startX, startY, fullPageWidth, fullPageHeight, 0, flags);
                        CopyPdfiumBitmapLocked(bitmap, data, outputSize.Height, row);
                    }
                    finally
                    {
                        fpdfview.FPDFBitmapDestroy(bitmap);
                    }
                }
            }
            finally
            {
                output.UnlockBits(data);
            }

            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    private static void CopyPdfiumBitmapLocked(
        FpdfBitmapT source,
        BitmapData destination,
        int height,
        byte[] row)
    {
        Debug.Assert(Monitor.IsEntered(PdfiumRuntime.SyncRoot));
        IntPtr sourceBase =
            fpdfview.FPDFBitmapGetBuffer(source);

        int sourceStride =
            fpdfview.FPDFBitmapGetStride(source);

        if (sourceBase == IntPtr.Zero
            || sourceStride <= 0)
        {
            throw new InvalidOperationException(
                "PDFium nije vratio valjani pixel buffer.");
        }

        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(IntPtr.Add(sourceBase, y * sourceStride), row, 0, row.Length);

            IntPtr destinationRow = destination.Stride >= 0
                ? IntPtr.Add(destination.Scan0, y * destination.Stride)
                : IntPtr.Add(destination.Scan0, (height - 1 - y) * -destination.Stride);
            Marshal.Copy(row, 0, destinationRow, row.Length);
        }
    }

    internal void CloseLocked()
    {
        Debug.Assert(Monitor.IsEntered(PdfiumRuntime.SyncRoot));
        if (_page is null)
            return;

        fpdfview.FPDF_ClosePage(_page);
        _page = null;
    }

    public void Dispose()
    {
        lock (PdfiumRuntime.SyncRoot)
        {
            CloseLocked();
            _owner.UnregisterPageLocked(this);
        }
    }
}
