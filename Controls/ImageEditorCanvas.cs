using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using WatermarkApp.Services;

namespace WatermarkApp.Controls;

public class ImageEditorCanvas : Control
{
    private const int BaseTilePixels = 512;
    private const int MaxCacheTiles = 96;
    private const int MaxFailedTiles = 96;
    private const int MaxQueuedTiles = 12;
    private const float MaxWatermarkWidthPercentage = 0.30f;
    private const float MaxWatermarkHeightPercentage = 0.20f;

    private IRasterImageSource? _source;

    private readonly Dictionary<TileKey, TileCacheItem>
        _tileCache = new();

    private readonly SemaphoreSlim
        _tileSemaphore = new(2);

    private readonly TaskScheduler _tileScheduler;
    // The control thread owns generation, loading and cache state.
    private readonly List<Task> _retiredTileGenerations = new();
    private TileGeneration? _tileGeneration;
    private bool _tileShutdown;
    internal Task TileShutdownCompletion { get; private set; } = Task.CompletedTask;
    private long _cacheTick;
    private string? _lastRenderError;

    private Image? _watermarkImage;

    private Rectangle _cropRectangle;

    private float _zoom = 1f;
    private PointF _pan;

    private bool _freeCropEnabled;
    private bool _forceNewFreeCrop;

    private CanvasInteraction _interaction =
        CanvasInteraction.None;

    private Point _lastMousePosition;
    private PointF _interactionStartImagePoint;
    private Rectangle _interactionStartCrop;
    private bool _cropChangedDuringInteraction;

    private bool _watermarkPlacementMode;
    private PointF? _watermarkCenter;
    private float _watermarkOpacity = 0.15f;
    private float _watermarkScale = 1f;

    public event EventHandler? CropChanged;
    public event EventHandler? CropCommitted;
    public event EventHandler? WatermarkChanged;

    public Rectangle CropRectangle =>
        _cropRectangle;

    public PointF? WatermarkCenter =>
        _watermarkCenter;

    public bool HasImage =>
        _source is not null;

    public ImageEditorCanvas() : this(TaskScheduler.Default)
    {
    }

    internal ImageEditorCanvas(TaskScheduler tileScheduler)
    {
        _tileScheduler = tileScheduler;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;

        BackColor =
            Color.FromArgb(
                40,
                40,
                43);

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint,
            true);
    }

    // ============================================================
    // SOURCE / TILE CACHE
    // ============================================================

    public void SetSource(
        IRasterImageSource source)
    {
        if (_tileShutdown)
            return;

        RetireTileGeneration();
        if (_tileShutdown)
            return;

        ClearTileCache();

        _source = source;
        StartTileGeneration();

        _cropRectangle =
            new Rectangle(
                0,
                0,
                source.Width,
                source.Height);

        _watermarkCenter = null;
        _watermarkPlacementMode = false;
        _interaction = CanvasInteraction.None;
        _freeCropEnabled = false;
        _forceNewFreeCrop = false;

        FitToView();

        CropChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();
    }

    public void ClearSource()
    {
        if (_tileShutdown)
            return;

        RetireTileGeneration();
        ClearTileCache();

        _source = null;
        _watermarkCenter = null;

        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        StartTileGeneration();
        base.OnHandleCreated(e);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        RetireTileGeneration();
        base.OnHandleDestroyed(e);
    }

    private void StartTileGeneration()
    {
        if (!_tileShutdown && IsHandleCreated && _source is not null)
            _tileGeneration ??= new TileGeneration();
    }

    private void RetireTileGeneration()
    {
        TileGeneration? generation = _tileGeneration;
        _tileGeneration = null;
        _lastRenderError = null;
        if (generation is null)
            return;

        generation.Failed.Clear();
        PruneCompletedTasks(_retiredTileGenerations);
        // Register retirement before callbacks can reenter disposal. Keep the token
        // source alive until both cancellation and the scheduled tasks have settled.
        var cancellationFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _retiredTileGenerations.Add(DisposeAfterTileTasksAsync(
            generation.Cancellation, generation.Workers.Append(cancellationFinished.Task).ToArray()));
        try
        {
            generation.Cancellation.Cancel();
        }
        catch (AggregateException ex)
        {
            Trace.TraceError("Tile cancellation failed: {0}", ex);
        }
        finally
        {
            cancellationFinished.SetResult();
        }
    }

    private static void PruneCompletedTasks(List<Task> tasks) =>
        tasks.RemoveAll(task =>
        {
            if (!task.IsCompleted)
                return false;
            if (task.Exception is { } error)
                Trace.TraceError("Tile worker cleanup failed: {0}", error);
            return true;
        });

    private static async Task DisposeAfterTileTasksAsync(IDisposable resource, Task[] tasks)
    {
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A scheduled task can be cancelled before its worker starts.
        }
        catch (Exception ex)
        {
            Trace.TraceError("Tile worker did not complete successfully: {0}", ex);
        }
        finally
        {
            resource.Dispose();
        }
    }

    private void ClearTileCache()
    {
        foreach (TileCacheItem item
                 in _tileCache.Values)
        {
            item.Bitmap.Dispose();
        }

        _tileCache.Clear();
    }

    // ============================================================
    // CROP
    // ============================================================

    public void SetFreeCropEnabled(
        bool enabled)
    {
        _freeCropEnabled = enabled;
        _forceNewFreeCrop = false;
        Invalidate();
    }

    public void BeginFreeCropSelection()
    {
        if (_source is null)
            return;

        _freeCropEnabled = true;
        _forceNewFreeCrop = true;
        Cursor = Cursors.Cross;
        Focus();
    }

    public void SetCropRectangle(
        Rectangle rectangle,
        bool commit = false)
    {
        if (rectangle.Width <= 0
            || rectangle.Height <= 0)
        {
            return;
        }

        _cropRectangle = rectangle;
        ClearWatermarkIfOutsideCrop();

        CropChanged?.Invoke(
            this,
            EventArgs.Empty);

        if (commit)
        {
            CropCommitted?.Invoke(
                this,
                EventArgs.Empty);
        }

        Invalidate();
    }

    public void SetFixedCropSize(
        Size cropSize)
    {
        if (_source is null)
            return;

        if (cropSize.Width <= 0
            || cropSize.Height <= 0)
        {
            return;
        }

        int centerX =
            _cropRectangle.Width > 0
                ? _cropRectangle.Left
                  + _cropRectangle.Width / 2
                : _source.Width / 2;

        int centerY =
            _cropRectangle.Height > 0
                ? _cropRectangle.Top
                  + _cropRectangle.Height / 2
                : _source.Height / 2;

        Rectangle rectangle =
            new(
                centerX - cropSize.Width / 2,
                centerY - cropSize.Height / 2,
                cropSize.Width,
                cropSize.Height);

        SetCropRectangle(
            rectangle,
            false);
    }

    public void CenterCropOnImage()
    {
        if (_source is null)
            return;

        Rectangle rectangle =
            new(
                (_source.Width - _cropRectangle.Width) / 2,
                (_source.Height - _cropRectangle.Height) / 2,
                _cropRectangle.Width,
                _cropRectangle.Height);

        SetCropRectangle(
            rectangle,
            false);
    }

    public void SetFullImageCrop()
    {
        if (_source is null)
            return;

        SetCropRectangle(
            new Rectangle(
                0,
                0,
                _source.Width,
                _source.Height),
            false);
    }

    // ============================================================
    // WATERMARK
    // ============================================================

    public void SetWatermarkImage(
        Image watermarkImage)
    {
        _watermarkImage = watermarkImage;
        Invalidate();
    }

    public void SetWatermarkOpacity(
        float opacity)
    {
        _watermarkOpacity =
            Math.Clamp(
                opacity,
                0f,
                1f);

        Invalidate();
    }

    public void SetWatermarkScale(
        float scale)
    {
        _watermarkScale =
            Math.Clamp(
                scale,
                0.01f,
                2f);

        Invalidate();
    }

    public void BeginWatermarkPlacement()
    {
        if (_source is null)
            return;

        _watermarkPlacementMode = true;
        _forceNewFreeCrop = false;
        Cursor = Cursors.Cross;
        Focus();
        Invalidate();
    }

    public void ClearWatermark()
    {
        _watermarkCenter = null;
        _watermarkPlacementMode = false;

        Cursor = Cursors.Default;

        WatermarkChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();
    }

    // ============================================================
    // VIEW
    // ============================================================

    public void FitToView()
    {
        if (_source is null
            || ClientSize.Width <= 0
            || ClientSize.Height <= 0)
        {
            return;
        }

        const float padding = 24f;

        float availableWidth =
            Math.Max(
                1f,
                ClientSize.Width - padding * 2f);

        float availableHeight =
            Math.Max(
                1f,
                ClientSize.Height - padding * 2f);

        float zoomX =
            availableWidth / _source.Width;

        float zoomY =
            availableHeight / _source.Height;

        _zoom =
            Math.Clamp(
                Math.Min(zoomX, zoomY),
                0.0001f,
                32f);

        CenterImageInClient();
        if (_tileGeneration is { Failed.Count: > 0 })
        {
            RetireTileGeneration();
            if (_tileShutdown)
                return;

            StartTileGeneration();
        }

        Invalidate();
    }

    public void SetZoom100()
    {
        if (_source is null)
            return;

        _zoom = 1f;
        CenterImageInClient();
        Invalidate();
    }

    private void CenterImageInClient()
    {
        if (_source is null)
            return;

        float displayedWidth =
            _source.Width * _zoom;

        float displayedHeight =
            _source.Height * _zoom;

        _pan =
            new PointF(
                (ClientSize.Width - displayedWidth) / 2f,
                (ClientSize.Height - displayedHeight) / 2f);
    }

    // ============================================================
    // PAINT
    // ============================================================

    protected override void OnPaint(
        PaintEventArgs e)
    {
        base.OnPaint(e);

        if (_source is null)
        {
            DrawEmptyState(e.Graphics);
            return;
        }

        Graphics graphics = e.Graphics;

        graphics.CompositingQuality =
            CompositingQuality.HighSpeed;

        graphics.InterpolationMode =
            InterpolationMode.HighQualityBilinear;

        bool hasVisibleRenderError = DrawTiles(graphics);
        DrawImageBoundary(graphics);
        DrawWhiteCropPadding(graphics);
        DrawCrop(graphics);
        DrawWatermarkPreview(graphics);

        if (_watermarkPlacementMode)
        {
            DrawOverlayMessage(
                graphics,
                "Klikni unutar izreza za poziciju vodenog žiga.");
        }
        else if (_forceNewFreeCrop)
        {
            DrawOverlayMessage(
                graphics,
                "Povuci mišem za novi slobodni izrez.");
        }

        if (hasVisibleRenderError && _lastRenderError is { } renderError)
        {
            DrawErrorMessage(
                graphics,
                renderError);
        }
    }

    private void DrawEmptyState(
        Graphics graphics)
    {
        const string message =
            "Otvori PDF, TIFF, JPG, PNG, BMP, GIF ili WebP datoteku / folder.";

        using var brush =
            new SolidBrush(
                Color.LightGray);

        using var font =
            new Font(
                Font.FontFamily,
                12f);

        SizeF size =
            graphics.MeasureString(
                message,
                font);

        graphics.DrawString(
            message,
            font,
            brush,
            (ClientSize.Width - size.Width) / 2f,
            (ClientSize.Height - size.Height) / 2f);
    }

    private bool DrawTiles(
        Graphics graphics)
    {
        if (_source is null)
            return false;

        RectangleF visibleSource =
            GetVisibleSourceRectangle();

        RectangleF imageBounds =
            new(
                0,
                0,
                _source.Width,
                _source.Height);

        RectangleF visibleImage =
            RectangleF.Intersect(
                visibleSource,
                imageBounds);

        if (visibleImage.Width <= 0
            || visibleImage.Height <= 0)
        {
            return false;
        }

        int level =
            GetLevelScale();

        int sourceTileSize =
            BaseTilePixels * level;

        int firstTileX =
            Math.Max(
                0,
                (int)Math.Floor(
                    visibleImage.Left
                    / sourceTileSize));

        int firstTileY =
            Math.Max(
                0,
                (int)Math.Floor(
                    visibleImage.Top
                    / sourceTileSize));

        int lastTileX =
            Math.Min(
                (_source.Width - 1) / sourceTileSize,
                (int)Math.Floor(
                    (visibleImage.Right - 0.001f)
                    / sourceTileSize));

        int lastTileY =
            Math.Min(
                (_source.Height - 1) / sourceTileSize,
                (int)Math.Floor(
                    (visibleImage.Bottom - 0.001f)
                    / sourceTileSize));

        float visibleCenterX =
            visibleImage.Left
            + visibleImage.Width / 2f;

        float visibleCenterY =
            visibleImage.Top
            + visibleImage.Height / 2f;

        var requestedTiles =
            new List<TileRequest>();
        TileGeneration? generation = _tileGeneration;
        bool failureLimitReached = generation is { Failed.Count: >= MaxFailedTiles };
        bool hasVisibleRenderError = false;

        for (int tileY = firstTileY;
             tileY <= lastTileY;
             tileY++)
        {
            for (int tileX = firstTileX;
                 tileX <= lastTileX;
                 tileX++)
            {
                int sourceX =
                    tileX * sourceTileSize;

                int sourceY =
                    tileY * sourceTileSize;

                Rectangle sourceRectangle =
                    new(
                        sourceX,
                        sourceY,
                        Math.Min(
                            sourceTileSize,
                            _source.Width - sourceX),
                        Math.Min(
                            sourceTileSize,
                            _source.Height - sourceY));

                TileKey key =
                    new(
                        level,
                        tileX,
                        tileY);

                if (_tileCache.TryGetValue(
                    key,
                    out TileCacheItem? cached))
                {
                    cached.LastUsed =
                        ++_cacheTick;

                    RectangleF destination =
                        ImageRectangleToClient(
                            sourceRectangle);

                    graphics.DrawImage(
                        cached.Bitmap,
                        destination);

                    continue;
                }

                if (generation is null)
                    continue;

                if (failureLimitReached || generation.Failed.Contains(key))
                {
                    hasVisibleRenderError = true;
                    continue;
                }

                float centerX =
                    sourceRectangle.Left
                    + sourceRectangle.Width / 2f;

                float centerY =
                    sourceRectangle.Top
                    + sourceRectangle.Height / 2f;

                double distance =
                    Math.Pow(
                        centerX - visibleCenterX,
                        2)
                    +
                    Math.Pow(
                        centerY - visibleCenterY,
                        2);

                requestedTiles.Add(
                    new TileRequest(
                        key,
                        sourceRectangle,
                        distance));
            }
        }

        if (generation is null)
            return false;

        PruneTileLoads(generation);
        foreach (TileRequest request in requestedTiles.OrderBy(item => item.DistanceFromCenter))
        {
            if (generation.Loading.Count >= MaxQueuedTiles)
                break;

            ScheduleTileLoad(request);
        }

        return hasVisibleRenderError;
    }

    internal Task? ScheduleTileLoad(TileRequest request)
    {
        if (_tileShutdown || !IsHandleCreated || _source is not { } source
            || _tileGeneration is not { } generation)
        {
            return null;
        }

        PruneTileLoads(generation);
        if (generation.Loading.Count >= MaxQueuedTiles
            || generation.Failed.Count >= MaxFailedTiles
            || generation.Failed.Contains(request.Key)
            || generation.Loading.ContainsKey(request.Key)
            || _tileCache.ContainsKey(request.Key))
        {
            return null;
        }

        CancellationToken token = generation.Cancellation.Token;
        int level = request.Key.Level;
        Size outputSize = new(
            Math.Max(1, (int)Math.Ceiling(request.SourceRectangle.Width / (double)level)),
            Math.Max(1, (int)Math.Ceiling(request.SourceRectangle.Height / (double)level)));

        // Track the scheduled task even when cancellation keeps its delegate from starting.
        Task worker = Task.Factory.StartNew(
            () => LoadTileAsync(generation, source, request, outputSize, token),
            token, TaskCreationOptions.DenyChildAttach, _tileScheduler).Unwrap();
        generation.Workers.Add(worker);
        generation.Loading.Add(request.Key, worker);
        return worker;
    }

    private void PruneTileLoads(TileGeneration generation)
    {
        PruneCompletedTasks(_retiredTileGenerations);
        PruneCompletedTasks(generation.Workers);
        // A posting failure may complete a worker without a UI callback.
        foreach (var loading in generation.Loading)
        {
            if (loading.Value.IsCompleted)
                generation.Loading.Remove(loading.Key);
        }
    }

    private async Task LoadTileAsync(
        TileGeneration generation,
        IRasterImageSource source,
        TileRequest request,
        Size outputSize,
        CancellationToken token)
    {
        Bitmap? bitmap = null;
        Exception? renderError = null;
        try
        {
            try
            {
                await _tileSemaphore.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    bitmap = source.RenderRegion(request.SourceRectangle, outputSize, token);
                }
                finally
                {
                    _tileSemaphore.Release();
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                renderError = ex;
            }

            token.ThrowIfCancellationRequested();
            await DispatchTileAsync(() =>
            {
                if (_tileShutdown || IsDisposed || Disposing || !IsHandleCreated
                    || !ReferenceEquals(generation, _tileGeneration) || token.IsCancellationRequested)
                {
                    return;
                }

                generation.Loading.Remove(request.Key);
                if (renderError is not null)
                {
                    // Already scheduled workers can fail after new loads have been paused.
                    if (generation.Failed.Count >= MaxFailedTiles)
                        return;

                    generation.Failed.Add(request.Key);
                    _lastRenderError = string.IsNullOrWhiteSpace(renderError.Message)
                        ? "Nije moguće prikazati dio dokumenta."
                        : renderError.Message;
                }
                else
                {
                    Bitmap? owned = Interlocked.Exchange(ref bitmap, null);
                    try
                    {
                        if (owned is not null
                            && _tileCache.TryAdd(request.Key, new TileCacheItem(owned, ++_cacheTick)))
                        {
                            owned = null; // The cache owns the bitmap from this point.
                            PruneTileCache();
                        }
                    }
                    finally
                    {
                        owned?.Dispose();
                    }
                }

                Invalidate();
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (InvalidOperationException) when (token.IsCancellationRequested)
        {
            // The handle can disappear before an invocation is posted.
        }
        catch (Exception ex)
        {
            Trace.TraceError("Tile delivery failed: {0}", ex);
        }
        finally
        {
            // An invoke can complete without running the callback. Whoever claims the
            // bitmap atomically owns it, including when cancellation and delivery race.
            Interlocked.Exchange(ref bitmap, null)?.Dispose();
        }
    }

    internal virtual Task DispatchTileAsync(Action callback, CancellationToken token) =>
        InvokeAsync(callback, token);

    private void PruneTileCache()
    {
        if (_tileCache.Count <= MaxCacheTiles)
            return;

        int removeCount =
            _tileCache.Count - MaxCacheTiles;

        foreach (TileKey key
                 in _tileCache
                     .OrderBy(pair =>
                         pair.Value.LastUsed)
                     .Take(removeCount)
                     .Select(pair => pair.Key)
                     .ToList())
        {
            _tileCache[key].Bitmap.Dispose();
            _tileCache.Remove(key);
        }
    }

    private int GetLevelScale()
    {
        double sourcePixelsPerScreenPixel =
            1.0 / Math.Max(_zoom, 0.0001f);

        int level = 1;

        while (level < 64
               && level * 2
               <= sourcePixelsPerScreenPixel)
        {
            level *= 2;
        }

        return level;
    }

    private RectangleF GetVisibleSourceRectangle()
    {
        PointF topLeft =
            ClientToImage(
                Point.Empty);

        PointF bottomRight =
            ClientToImage(
                new Point(
                    ClientSize.Width,
                    ClientSize.Height));

        float left =
            Math.Min(
                topLeft.X,
                bottomRight.X);

        float top =
            Math.Min(
                topLeft.Y,
                bottomRight.Y);

        float right =
            Math.Max(
                topLeft.X,
                bottomRight.X);

        float bottom =
            Math.Max(
                topLeft.Y,
                bottomRight.Y);

        return RectangleF.FromLTRB(
            left,
            top,
            right,
            bottom);
    }

    private void DrawImageBoundary(
        Graphics graphics)
    {
        if (_source is null)
            return;

        RectangleF imageRectangle =
            ImageRectangleToClient(
                new Rectangle(
                    0,
                    0,
                    _source.Width,
                    _source.Height));

        using var pen =
            new Pen(
                Color.FromArgb(
                    150,
                    180,
                    180,
                    180),
                1f);

        graphics.DrawRectangle(
            pen,
            imageRectangle.X,
            imageRectangle.Y,
            imageRectangle.Width,
            imageRectangle.Height);
    }

    private void DrawWhiteCropPadding(
        Graphics graphics)
    {
        if (_source is null)
            return;

        RectangleF cropClient =
            ImageRectangleToClient(
                _cropRectangle);

        RectangleF sourceClient =
            ImageRectangleToClient(
                new Rectangle(
                    0,
                    0,
                    _source.Width,
                    _source.Height));

        using var outsideRegion =
            new Region(cropClient);

        outsideRegion.Exclude(
            sourceClient);

        using var brush =
            new SolidBrush(
                Color.White);

        graphics.FillRegion(
            brush,
            outsideRegion);
    }

    private void DrawCrop(
        Graphics graphics)
    {
        RectangleF cropClient =
            ImageRectangleToClient(
                _cropRectangle);

        using var cropPen =
            new Pen(
                Color.LimeGreen,
                2f)
            {
                DashStyle =
                    DashStyle.Dash
            };

        graphics.DrawRectangle(
            cropPen,
            cropClient.X,
            cropClient.Y,
            cropClient.Width,
            cropClient.Height);

        if (_freeCropEnabled)
        {
            DrawResizeHandles(
                graphics,
                cropClient);
        }
    }

    private static void DrawOverlayMessage(
        Graphics graphics,
        string message)
    {
        using var background =
            new SolidBrush(
                Color.FromArgb(
                    180,
                    0,
                    0,
                    0));

        using var textBrush =
            new SolidBrush(
                Color.White);

        Rectangle rectangle =
            new(
                12,
                12,
                430,
                34);

        graphics.FillRectangle(
            background,
            rectangle);

        using var font =
            CreateUiFont();

        graphics.DrawString(
            message,
            font,
            textBrush,
            20,
            20);
    }

    private static void DrawErrorMessage(
        Graphics graphics,
        string message)
    {
        using var background =
            new SolidBrush(
                Color.FromArgb(
                    210,
                    80,
                    0,
                    0));

        using var textBrush =
            new SolidBrush(
                Color.White);

        Rectangle rectangle =
            new(
                12,
                54,
                650,
                52);

        graphics.FillRectangle(
            background,
            rectangle);

        using var font =
            CreateUiFont();

        graphics.DrawString(
            $"Za ponovni pokušaj odaberi „Prilagodi prikazu”.\nGreška prikaza: {message}",
            font,
            textBrush,
            new RectangleF(
                20,
                62,
                630,
                40));
    }

    private static Font CreateUiFont()
    {
        Font? systemFont =
            SystemFonts.MessageBoxFont
            ?? SystemFonts.DefaultFont;

        return systemFont is not null
            ? (Font)systemFont.Clone()
            : new Font(
                FontFamily.GenericSansSerif,
                9f,
                FontStyle.Regular,
                GraphicsUnit.Point);
    }

    // ============================================================
    // FREE CROP HANDLES
    // ============================================================

    private static void DrawResizeHandles(
        Graphics graphics,
        RectangleF cropClient)
    {
        foreach (RectangleF handle
                 in GetHandleRectangles(
                     cropClient)
                     .Select(pair =>
                         pair.Rectangle))
        {
            using var fill =
                new SolidBrush(
                    Color.White);

            using var border =
                new Pen(
                    Color.LimeGreen,
                    1.5f);

            graphics.FillRectangle(
                fill,
                handle);

            graphics.DrawRectangle(
                border,
                handle.X,
                handle.Y,
                handle.Width,
                handle.Height);
        }
    }

    private static IEnumerable<HandleRectangle>
        GetHandleRectangles(
            RectangleF rectangle)
    {
        const float size = 10f;
        float half = size / 2f;

        float centerX =
            rectangle.Left
            + rectangle.Width / 2f;

        float centerY =
            rectangle.Top
            + rectangle.Height / 2f;

        yield return new HandleRectangle(
            CanvasInteraction.ResizeTopLeft,
            new RectangleF(
                rectangle.Left - half,
                rectangle.Top - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeTop,
            new RectangleF(
                centerX - half,
                rectangle.Top - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeTopRight,
            new RectangleF(
                rectangle.Right - half,
                rectangle.Top - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeRight,
            new RectangleF(
                rectangle.Right - half,
                centerY - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeBottomRight,
            new RectangleF(
                rectangle.Right - half,
                rectangle.Bottom - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeBottom,
            new RectangleF(
                centerX - half,
                rectangle.Bottom - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeBottomLeft,
            new RectangleF(
                rectangle.Left - half,
                rectangle.Bottom - half,
                size,
                size));

        yield return new HandleRectangle(
            CanvasInteraction.ResizeLeft,
            new RectangleF(
                rectangle.Left - half,
                centerY - half,
                size,
                size));
    }

    private CanvasInteraction HitTestHandle(
        Point clientPoint)
    {
        if (!_freeCropEnabled)
            return CanvasInteraction.None;

        RectangleF cropClient =
            ImageRectangleToClient(
                _cropRectangle);

        foreach (HandleRectangle handle
                 in GetHandleRectangles(
                     cropClient))
        {
            if (handle.Rectangle.Contains(
                clientPoint))
            {
                return handle.Interaction;
            }
        }

        return CanvasInteraction.None;
    }

    // ============================================================
    // MOUSE
    // ============================================================

    protected override void OnMouseEnter(
        EventArgs e)
    {
        base.OnMouseEnter(e);
        Focus();
    }

    protected override void OnMouseDown(
        MouseEventArgs e)
    {
        base.OnMouseDown(e);

        Focus();

        if (_source is null)
            return;

        PointF imagePoint =
            ClientToImage(
                e.Location);

        if (e.Button == MouseButtons.Left
            && _watermarkPlacementMode)
        {
            if (Contains(
                _cropRectangle,
                imagePoint))
            {
                _watermarkCenter = imagePoint;
                _watermarkPlacementMode = false;
                Cursor = Cursors.Default;

                WatermarkChanged?.Invoke(
                    this,
                    EventArgs.Empty);

                Invalidate();
            }

            return;
        }

        if (e.Button == MouseButtons.Right
            || e.Button == MouseButtons.Middle)
        {
            _interaction = CanvasInteraction.Pan;
            _lastMousePosition = e.Location;
            Cursor = Cursors.Hand;
            return;
        }

        if (e.Button != MouseButtons.Left)
            return;

        _interactionStartImagePoint =
            imagePoint;

        _interactionStartCrop =
            _cropRectangle;

        _cropChangedDuringInteraction = false;

        if (_freeCropEnabled)
        {
            CanvasInteraction handle =
                HitTestHandle(
                    e.Location);

            if (handle != CanvasInteraction.None)
            {
                _interaction = handle;
                return;
            }

            if (_forceNewFreeCrop
                || !Contains(
                    _cropRectangle,
                    imagePoint))
            {
                _forceNewFreeCrop = false;
                _interaction =
                    CanvasInteraction.CreateFreeCrop;

                _cropRectangle =
                    new Rectangle(
                        (int)Math.Round(imagePoint.X),
                        (int)Math.Round(imagePoint.Y),
                        1,
                        1);

                Cursor = Cursors.Cross;

                RaiseCropChanged();
                return;
            }
        }

        if (Contains(
            _cropRectangle,
            imagePoint))
        {
            _interaction =
                CanvasInteraction.MoveCrop;
        }
    }

    protected override void OnMouseMove(
        MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_source is null)
            return;

        if (_interaction == CanvasInteraction.Pan)
        {
            int deltaX =
                e.X - _lastMousePosition.X;

            int deltaY =
                e.Y - _lastMousePosition.Y;

            _pan =
                new PointF(
                    _pan.X + deltaX,
                    _pan.Y + deltaY);

            _lastMousePosition = e.Location;
            Invalidate();
            return;
        }

        if (_interaction == CanvasInteraction.None)
        {
            UpdateHoverCursor(e.Location);
            return;
        }

        PointF current =
            ClientToImage(
                e.Location);

        Rectangle next =
            _interaction switch
            {
                CanvasInteraction.MoveCrop =>
                    MoveCrop(
                        _interactionStartCrop,
                        _interactionStartImagePoint,
                        current),

                CanvasInteraction.CreateFreeCrop =>
                    NormalizeRectangle(
                        _interactionStartImagePoint,
                        current),

                CanvasInteraction.ResizeLeft
                or CanvasInteraction.ResizeRight
                or CanvasInteraction.ResizeTop
                or CanvasInteraction.ResizeBottom
                or CanvasInteraction.ResizeTopLeft
                or CanvasInteraction.ResizeTopRight
                or CanvasInteraction.ResizeBottomLeft
                or CanvasInteraction.ResizeBottomRight =>
                    ResizeCrop(
                        _interactionStartCrop,
                        current,
                        _interaction),

                _ => _cropRectangle
            };

        if (next.Width <= 0
            || next.Height <= 0)
        {
            return;
        }

        if (next != _cropRectangle)
        {
            _cropRectangle = next;
            _cropChangedDuringInteraction = true;
            ClearWatermarkIfOutsideCrop();
            RaiseCropChanged();
        }
    }

    protected override void OnMouseUp(
        MouseEventArgs e)
    {
        base.OnMouseUp(e);

        bool cropInteraction =
            _interaction is
                CanvasInteraction.MoveCrop
                or CanvasInteraction.CreateFreeCrop
                or CanvasInteraction.ResizeLeft
                or CanvasInteraction.ResizeRight
                or CanvasInteraction.ResizeTop
                or CanvasInteraction.ResizeBottom
                or CanvasInteraction.ResizeTopLeft
                or CanvasInteraction.ResizeTopRight
                or CanvasInteraction.ResizeBottomLeft
                or CanvasInteraction.ResizeBottomRight;

        _interaction = CanvasInteraction.None;

        Cursor =
            _watermarkPlacementMode
            || _forceNewFreeCrop
                ? Cursors.Cross
                : Cursors.Default;

        if (cropInteraction
            && _cropChangedDuringInteraction)
        {
            CropCommitted?.Invoke(
                this,
                EventArgs.Empty);
        }

        _cropChangedDuringInteraction = false;
    }

    protected override void OnMouseWheel(
        MouseEventArgs e)
    {
        base.OnMouseWheel(e);

        if (_source is null)
            return;

        PointF imagePointBeforeZoom =
            ClientToImage(
                e.Location);

        float factor =
            e.Delta > 0
                ? 1.20f
                : 1f / 1.20f;

        _zoom =
            Math.Clamp(
                _zoom * factor,
                0.0001f,
                32f);

        _pan =
            new PointF(
                e.X
                - imagePointBeforeZoom.X
                  * _zoom,
                e.Y
                - imagePointBeforeZoom.Y
                  * _zoom);

        Invalidate();
    }

    private void UpdateHoverCursor(
        Point location)
    {
        if (_watermarkPlacementMode
            || _forceNewFreeCrop)
        {
            Cursor = Cursors.Cross;
            return;
        }

        CanvasInteraction handle =
            HitTestHandle(location);

        Cursor =
            handle switch
            {
                CanvasInteraction.ResizeLeft
                or CanvasInteraction.ResizeRight =>
                    Cursors.SizeWE,

                CanvasInteraction.ResizeTop
                or CanvasInteraction.ResizeBottom =>
                    Cursors.SizeNS,

                CanvasInteraction.ResizeTopLeft
                or CanvasInteraction.ResizeBottomRight =>
                    Cursors.SizeNWSE,

                CanvasInteraction.ResizeTopRight
                or CanvasInteraction.ResizeBottomLeft =>
                    Cursors.SizeNESW,

                _ => Cursors.Default
            };
    }

    private Rectangle MoveCrop(
        Rectangle original,
        PointF start,
        PointF current)
    {
        int deltaX =
            (int)Math.Round(
                current.X - start.X);

        int deltaY =
            (int)Math.Round(
                current.Y - start.Y);

        return new Rectangle(
            original.X + deltaX,
            original.Y + deltaY,
            original.Width,
            original.Height);
    }

    private Rectangle ResizeCrop(
        Rectangle original,
        PointF current,
        CanvasInteraction interaction)
    {
        int left = original.Left;
        int top = original.Top;
        int right = original.Right;
        int bottom = original.Bottom;

        int currentX =
            (int)Math.Round(current.X);

        int currentY =
            (int)Math.Round(current.Y);

        int minimum =
            Math.Max(
                1,
                (int)Math.Ceiling(
                    8f / Math.Max(_zoom, 0.0001f)));

        if (interaction is
            CanvasInteraction.ResizeLeft
            or CanvasInteraction.ResizeTopLeft
            or CanvasInteraction.ResizeBottomLeft)
        {
            left =
                Math.Min(
                    currentX,
                    right - minimum);
        }

        if (interaction is
            CanvasInteraction.ResizeRight
            or CanvasInteraction.ResizeTopRight
            or CanvasInteraction.ResizeBottomRight)
        {
            right =
                Math.Max(
                    currentX,
                    left + minimum);
        }

        if (interaction is
            CanvasInteraction.ResizeTop
            or CanvasInteraction.ResizeTopLeft
            or CanvasInteraction.ResizeTopRight)
        {
            top =
                Math.Min(
                    currentY,
                    bottom - minimum);
        }

        if (interaction is
            CanvasInteraction.ResizeBottom
            or CanvasInteraction.ResizeBottomLeft
            or CanvasInteraction.ResizeBottomRight)
        {
            bottom =
                Math.Max(
                    currentY,
                    top + minimum);
        }

        return Rectangle.FromLTRB(
            left,
            top,
            right,
            bottom);
    }

    private static Rectangle NormalizeRectangle(
        PointF first,
        PointF second)
    {
        int left =
            (int)Math.Floor(
                Math.Min(
                    first.X,
                    second.X));

        int top =
            (int)Math.Floor(
                Math.Min(
                    first.Y,
                    second.Y));

        int right =
            (int)Math.Ceiling(
                Math.Max(
                    first.X,
                    second.X));

        int bottom =
            (int)Math.Ceiling(
                Math.Max(
                    first.Y,
                    second.Y));

        if (right <= left)
            right = left + 1;

        if (bottom <= top)
            bottom = top + 1;

        return Rectangle.FromLTRB(
            left,
            top,
            right,
            bottom);
    }

    private void RaiseCropChanged()
    {
        CropChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();
    }

    // ============================================================
    // WATERMARK PREVIEW
    // ============================================================

    private void DrawWatermarkPreview(
        Graphics graphics)
    {
        if (_watermarkCenter is null
            || _watermarkImage is null)
        {
            return;
        }

        float widthScale =
            (_cropRectangle.Width
             * MaxWatermarkWidthPercentage)
            / _watermarkImage.Width;

        float heightScale =
            (_cropRectangle.Height
             * MaxWatermarkHeightPercentage)
            / _watermarkImage.Height;

        float baseScale =
            Math.Min(
                widthScale,
                heightScale);

        float finalScale =
            baseScale * _watermarkScale;

        float watermarkWidth =
            _watermarkImage.Width * finalScale;

        float watermarkHeight =
            _watermarkImage.Height * finalScale;

        var sourceRectangle =
            new RectangleF(
                _watermarkCenter.Value.X
                - watermarkWidth / 2f,
                _watermarkCenter.Value.Y
                - watermarkHeight / 2f,
                watermarkWidth,
                watermarkHeight);

        RectangleF destination =
            ImageRectangleToClient(
                sourceRectangle);

        Rectangle destinationRectangle =
            Rectangle.Round(destination);

        if (destinationRectangle.Width <= 0
            || destinationRectangle.Height <= 0)
        {
            return;
        }

        using var attributes =
            new ImageAttributes();

        var matrix =
            new ColorMatrix
            {
                Matrix00 = 1f,
                Matrix11 = 1f,
                Matrix22 = 1f,
                Matrix33 = _watermarkOpacity,
                Matrix44 = 1f
            };

        attributes.SetColorMatrix(
            matrix,
            ColorMatrixFlag.Default,
            ColorAdjustType.Bitmap);

        graphics.DrawImage(
            _watermarkImage,
            destinationRectangle,
            0,
            0,
            _watermarkImage.Width,
            _watermarkImage.Height,
            GraphicsUnit.Pixel,
            attributes);
    }

    // ============================================================
    // COORDINATES
    // ============================================================

    private PointF ClientToImage(
        Point point)
    {
        return new PointF(
            (point.X - _pan.X)
            / _zoom,
            (point.Y - _pan.Y)
            / _zoom);
    }

    private RectangleF ImageRectangleToClient(
        Rectangle rectangle)
    {
        return new RectangleF(
            _pan.X
            + rectangle.X * _zoom,
            _pan.Y
            + rectangle.Y * _zoom,
            rectangle.Width * _zoom,
            rectangle.Height * _zoom);
    }

    private RectangleF ImageRectangleToClient(
        RectangleF rectangle)
    {
        return new RectangleF(
            _pan.X
            + rectangle.X * _zoom,
            _pan.Y
            + rectangle.Y * _zoom,
            rectangle.Width * _zoom,
            rectangle.Height * _zoom);
    }

    private static bool Contains(
        Rectangle rectangle,
        PointF point)
    {
        return point.X >= rectangle.Left
            && point.X <= rectangle.Right
            && point.Y >= rectangle.Top
            && point.Y <= rectangle.Bottom;
    }

    private void ClearWatermarkIfOutsideCrop()
    {
        if (_watermarkCenter is null)
            return;

        if (!Contains(
            _cropRectangle,
            _watermarkCenter.Value))
        {
            _watermarkCenter = null;

            WatermarkChanged?.Invoke(
                this,
                EventArgs.Empty);
        }
    }

    protected override void Dispose(
        bool disposing)
    {
        if (disposing && !_tileShutdown)
        {
            _tileShutdown = true;
            RetireTileGeneration();
            TileShutdownCompletion = DisposeAfterTileTasksAsync(
                _tileSemaphore, _retiredTileGenerations.ToArray());
            _retiredTileGenerations.Clear();
            _source = null;
            ClearTileCache();
        }

        base.Dispose(disposing);
    }

    private enum CanvasInteraction
    {
        None,
        Pan,
        MoveCrop,
        CreateFreeCrop,
        ResizeLeft,
        ResizeRight,
        ResizeTop,
        ResizeBottom,
        ResizeTopLeft,
        ResizeTopRight,
        ResizeBottomLeft,
        ResizeBottomRight
    }

    internal readonly record struct TileKey(
        int Level,
        int X,
        int Y);

    private sealed class TileCacheItem
    {
        public Bitmap Bitmap { get; }
        public long LastUsed { get; set; }

        public TileCacheItem(
            Bitmap bitmap,
            long lastUsed)
        {
            Bitmap = bitmap;
            LastUsed = lastUsed;
        }
    }

    private sealed class TileGeneration
    {
        public CancellationTokenSource Cancellation { get; } = new();
        public List<Task> Workers { get; } = new();
        public Dictionary<TileKey, Task> Loading { get; } = new();
        public HashSet<TileKey> Failed { get; } = new();
    }

    internal readonly record struct TileRequest(
        TileKey Key,
        Rectangle SourceRectangle,
        double DistanceFromCenter);

    private readonly record struct HandleRectangle(
        CanvasInteraction Interaction,
        RectangleF Rectangle);
}
