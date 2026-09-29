using System.Drawing;

namespace WatermarkApp.Services;

public interface IRasterImageSource : IDisposable
{
    string SourcePath { get; }
    int Width { get; }
    int Height { get; }
    float DpiX { get; }
    float DpiY { get; }
    bool DpiWasAssumed { get; }
    string DpiInfo { get; }

    Bitmap RenderRegion(
        Rectangle sourceRectangle,
        Size outputSize,
        CancellationToken cancellationToken = default);
}
