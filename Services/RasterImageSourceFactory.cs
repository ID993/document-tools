namespace WatermarkApp.Services;

public static class RasterImageSourceFactory
{
    public static IRasterImageSource Open(string filePath)
    {
        string extension = Path.GetExtension(filePath).ToLowerInvariant();

        return extension switch
        {
            ".jpg" or ".jpeg" or ".jfif" or ".png" or ".bmp" or ".gif" =>
                new GdiRasterImageSource(filePath),

            ".webp" =>
                new SkiaRasterImageSource(filePath),

            _ => throw new NotSupportedException(
                $"Nepodržani format slike: {extension}")
        };
    }
}
