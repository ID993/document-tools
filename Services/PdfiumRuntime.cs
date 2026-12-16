using PDFiumCore;

namespace WatermarkApp.Services;

internal static class PdfiumRuntime
{
    // All PDFium calls and native handle state use this monitor.
    internal static object SyncRoot { get; } = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        lock (SyncRoot)
        {
            if (_initialized)
                return;

            fpdfview.FPDF_InitLibrary();
            _initialized = true;
        }
    }
}
