namespace WatermarkApp.Services;

public static class EditorDocumentFactory
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf",
            ".tif",
            ".tiff",
            ".jpg",
            ".jpeg",
            ".jfif",
            ".png",
            ".bmp",
            ".gif",
            ".webp"
        };

    public static string OpenFileDialogFilter =>
        "Podržane datoteke|*.pdf;*.tif;*.tiff;*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.webp|" +
        "PDF|*.pdf|" +
        "TIFF|*.tif;*.tiff|" +
        "JPEG|*.jpg;*.jpeg;*.jfif|" +
        "PNG|*.png|" +
        "BMP|*.bmp|" +
        "GIF|*.gif|" +
        "WebP|*.webp";

    public static bool IsSupportedFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        return SupportedExtensions.Contains(
            Path.GetExtension(filePath));
    }

    public static IEditorDocumentSource Open(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Datoteka ne postoji.", filePath);

        string extension = Path.GetExtension(filePath).ToLowerInvariant();

        return extension switch
        {
            ".pdf" => new PdfEditorDocumentSource(filePath),
            ".tif" or ".tiff" => new TiffEditorDocumentSource(filePath),
            ".jpg" or ".jpeg" or ".jfif" or ".png" or ".bmp" or ".gif" or ".webp" =>
                new SingleImageDocumentSource(filePath),
            _ => throw new NotSupportedException(
                $"Editor ne podržava datoteke tipa {extension}.")
        };
    }
}
