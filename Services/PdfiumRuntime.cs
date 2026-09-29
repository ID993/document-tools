using PDFiumCore;

namespace WatermarkApp.Services;

internal static class PdfiumRuntime
{
    private static readonly object Sync = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized)
            return;

        lock (Sync)
        {
            if (_initialized)
                return;

            fpdfview.FPDF_InitLibrary();
            _initialized = true;
        }
    }
}
