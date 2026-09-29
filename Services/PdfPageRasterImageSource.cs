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
    private bool _disposed;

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

        lock (_owner.SyncRoot)
        {
            _page =
                fpdfview.FPDF_LoadPage(
                    _owner.Document,
                    pageIndex);

            if (_page is null)
            {
                throw new InvalidOperationException(
                    $"PDF stranicu {pageIndex + 1} nije moguće otvoriti.");
            }

            double widthPoints = 0;
            double heightPoints = 0;

            int ok =
                fpdfview.FPDF_GetPageSizeByIndex(
                    _owner.Document,
                    pageIndex,
                    ref widthPoints,
                    ref heightPoints);

            if (ok == 0
                || widthPoints <= 0
                || heightPoints <= 0)
            {
                fpdfview.FPDF_ClosePage(_page);
                _page = null;

                throw new InvalidOperationException(
                    "PDF stranica nema valjane dimenzije.");
            }

            Width = Math.Max(
                1,
                (int)Math.Ceiling(
                    widthPoints / 72.0 * WorkingDpi));

            Height = Math.Max(
                1,
                (int)Math.Ceiling(
                    heightPoints / 72.0 * WorkingDpi));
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

        lock (_owner.SyncRoot)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            FpdfPageT page = _page!;

            FpdfBitmapT bitmap =
                fpdfview.FPDFBitmapCreateEx(
                    outputSize.Width,
                    outputSize.Height,
                    (int)FPDFBitmapFormat.BGRA,
                    IntPtr.Zero,
                    0);

            if (bitmap is null)
            {
                throw new InvalidOperationException(
                    "PDFium nije mogao alocirati bitmapu za prikaz.");
            }

            try
            {
                fpdfview.FPDFBitmapFillRect(
                    bitmap,
                    0,
                    0,
                    outputSize.Width,
                    outputSize.Height,
                    0xFFFFFFFFUL);

                double scaleX =
                    outputSize.Width
                    / (double)region.Width;

                double scaleY =
                    outputSize.Height
                    / (double)region.Height;

                int fullPageWidth = Math.Max(
                    1,
                    (int)Math.Ceiling(Width * scaleX));

                int fullPageHeight = Math.Max(
                    1,
                    (int)Math.Ceiling(Height * scaleY));

                int startX =
                    -(int)Math.Round(region.X * scaleX);

                int startY =
                    -(int)Math.Round(region.Y * scaleY);

                int flags =
                    (int)(
                        RenderFlags.RenderAnnotations
                        | RenderFlags.OptimizeTextForLcd
                        | RenderFlags.LimitImageCacheSize);

                fpdfview.FPDF_RenderPageBitmap(
                    bitmap,
                    page,
                    startX,
                    startY,
                    fullPageWidth,
                    fullPageHeight,
                    0,
                    flags);

                return CopyPdfiumBitmap(
                    bitmap,
                    outputSize.Width,
                    outputSize.Height);
            }
            finally
            {
                fpdfview.FPDFBitmapDestroy(bitmap);
            }
        }
    }

    private static Bitmap CopyPdfiumBitmap(
        FpdfBitmapT source,
        int width,
        int height)
    {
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

        var output = new Bitmap(
            width,
            height,
            PixelFormat.Format32bppArgb);

        output.SetResolution(WorkingDpi, WorkingDpi);

        Rectangle rectangle = new(0, 0, width, height);
        BitmapData data = output.LockBits(
            rectangle,
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            int bytesPerRow = width * 4;
            byte[] row = new byte[bytesPerRow];

            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(
                    IntPtr.Add(sourceBase, y * sourceStride),
                    row,
                    0,
                    bytesPerRow);

                IntPtr destinationRow =
                    data.Stride >= 0
                        ? IntPtr.Add(data.Scan0, y * data.Stride)
                        : IntPtr.Add(
                            data.Scan0,
                            (height - 1 - y) * -data.Stride);

                Marshal.Copy(
                    row,
                    0,
                    destinationRow,
                    bytesPerRow);
            }
        }
        finally
        {
            output.UnlockBits(data);
        }

        return output;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed || _page is null)
            throw new ObjectDisposedException(nameof(PdfPageRasterImageSource));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_owner.SyncRoot)
        {
            if (_disposed)
                return;

            if (_page is not null)
            {
                fpdfview.FPDF_ClosePage(_page);
                _page = null;
            }

            _disposed = true;
        }
    }
}
