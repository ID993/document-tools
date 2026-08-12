using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WatermarkApp.Controls;

public class ImageEditorCanvas : Control
{
    private const float MaxWatermarkWidthPercentage = 0.30f;
    private const float MaxWatermarkHeightPercentage = 0.20f;

    private Image? _previewImage;

    private Size _sourceImageSize;

    private Image? _watermarkImage;

    private Rectangle _cropRectangle;

    private float _zoom = 1f;

    private PointF _pan;

    private bool _draggingCrop;
    private bool _panning;

    private Point _lastMousePosition;

    private PointF _cropDragOffset;

    private bool _watermarkPlacementMode;

    private PointF? _watermarkCenter;

    private float _watermarkOpacity = 0.15f;

    // 100% = 1.0
    private float _watermarkScale = 1f;

    public event EventHandler? CropChanged;
    public event EventHandler? WatermarkChanged;

    public Rectangle CropRectangle =>
        _cropRectangle;

    public PointF? WatermarkCenter =>
        _watermarkCenter;

    public bool HasImage =>
        _previewImage is not null;

    public ImageEditorCanvas()
    {
        DoubleBuffered = true;

        BackColor =
            Color.FromArgb(
                45,
                45,
                48);

        SetStyle(
            ControlStyles.ResizeRedraw,
            true);

        TabStop = true;
    }

    // ============================================================
    // IMAGE
    // ============================================================

    public void SetImage(
        Image previewImage,
        Size sourceImageSize)
    {
        _previewImage =
            previewImage;

        _sourceImageSize =
            sourceImageSize;

        _cropRectangle =
            new Rectangle(
                0,
                0,
                sourceImageSize.Width,
                sourceImageSize.Height);

        _watermarkCenter =
            null;

        _watermarkPlacementMode =
            false;

        Cursor =
            Cursors.Default;

        FitToView();

        Invalidate();
    }

    // ============================================================
    // WATERMARK
    // ============================================================

    public void SetWatermarkImage(
        Image watermarkImage)
    {
        _watermarkImage =
            watermarkImage;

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
        if (_previewImage is null)
            return;

        _watermarkPlacementMode =
            true;

        Cursor =
            Cursors.Cross;

        Focus();

        Invalidate();
    }

    public void ClearWatermark()
    {
        _watermarkCenter =
            null;

        _watermarkPlacementMode =
            false;

        Cursor =
            Cursors.Default;

        WatermarkChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();
    }

    // ============================================================
    // CROP
    // ============================================================

    public bool TrySetCropSize(
        Size cropSize)
    {
        if (_previewImage is null)
            return false;

        if (cropSize.Width <= 0
            || cropSize.Height <= 0
            || cropSize.Width > _sourceImageSize.Width
            || cropSize.Height > _sourceImageSize.Height)
        {
            return false;
        }

        int currentCenterX =
            _cropRectangle.Width > 0
                ? _cropRectangle.X
                  + _cropRectangle.Width / 2
                : _sourceImageSize.Width / 2;

        int currentCenterY =
            _cropRectangle.Height > 0
                ? _cropRectangle.Y
                  + _cropRectangle.Height / 2
                : _sourceImageSize.Height / 2;

        int x =
            currentCenterX
            - cropSize.Width / 2;

        int y =
            currentCenterY
            - cropSize.Height / 2;

        x =
            Math.Clamp(
                x,
                0,
                _sourceImageSize.Width
                - cropSize.Width);

        y =
            Math.Clamp(
                y,
                0,
                _sourceImageSize.Height
                - cropSize.Height);

        _cropRectangle =
            new Rectangle(
                x,
                y,
                cropSize.Width,
                cropSize.Height);

        ClearWatermarkIfOutsideCrop();

        CropChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();

        return true;
    }

    public void SetFullImageCrop()
    {
        if (_previewImage is null)
            return;

        _cropRectangle =
            new Rectangle(
                0,
                0,
                _sourceImageSize.Width,
                _sourceImageSize.Height);

        ClearWatermarkIfOutsideCrop();

        CropChanged?.Invoke(
            this,
            EventArgs.Empty);

        Invalidate();
    }

    // ============================================================
    // VIEW
    // ============================================================

    public void FitToView()
    {
        if (_previewImage is null
            || ClientSize.Width <= 0
            || ClientSize.Height <= 0)
        {
            return;
        }

        const float padding = 20f;

        float availableWidth =
            Math.Max(
                1f,
                ClientSize.Width
                - padding * 2);

        float availableHeight =
            Math.Max(
                1f,
                ClientSize.Height
                - padding * 2);

        float zoomX =
            availableWidth
            / _sourceImageSize.Width;

        float zoomY =
            availableHeight
            / _sourceImageSize.Height;

        _zoom =
            Math.Min(
                zoomX,
                zoomY);

        _zoom =
            Math.Clamp(
                _zoom,
                0.001f,
                20f);

        float displayedWidth =
            _sourceImageSize.Width
            * _zoom;

        float displayedHeight =
            _sourceImageSize.Height
            * _zoom;

        _pan =
            new PointF(
                (ClientSize.Width
                 - displayedWidth) / 2f,

                (ClientSize.Height
                 - displayedHeight) / 2f);

        Invalidate();
    }

    // ============================================================
    // DRAW
    // ============================================================

    protected override void OnPaint(
        PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics graphics =
            e.Graphics;

        if (_previewImage is null)
        {
            using var brush =
                new SolidBrush(
                    Color.LightGray);

            using var font =
                new Font(
                    Font.FontFamily,
                    12f);

            const string message =
                "Povuci JPG/TIFF kartu ovdje ili klikni \"Otvori kartu\".";

            SizeF size =
                graphics.MeasureString(
                    message,
                    font);

            graphics.DrawString(
                message,
                font,
                brush,

                (ClientSize.Width
                 - size.Width) / 2f,

                (ClientSize.Height
                 - size.Height) / 2f);

            return;
        }

        // Brzi preview.
        // Finalni export koristi original.
        graphics.InterpolationMode =
            InterpolationMode.Bilinear;

        graphics.PixelOffsetMode =
            PixelOffsetMode.HighSpeed;

        graphics.CompositingQuality =
            CompositingQuality.HighSpeed;

        var imageRectangle =
            new RectangleF(
                _pan.X,
                _pan.Y,

                _sourceImageSize.Width
                * _zoom,

                _sourceImageSize.Height
                * _zoom);

        graphics.DrawImage(
            _previewImage,
            imageRectangle);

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

        DrawWatermarkPreview(
            graphics);

        if (_watermarkPlacementMode)
        {
            using var brush =
                new SolidBrush(
                    Color.White);

            graphics.DrawString(
                "Klikni unutar izreza za poziciju vodenog žiga.",
                Font,
                brush,
                15,
                15);
        }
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

        if (_previewImage is null)
            return;

        PointF imagePoint =
            ClientToImage(
                e.Location);

        // --------------------------------------------------------
        // POSTAVLJANJE WATERMARKA
        // --------------------------------------------------------

        if (e.Button == MouseButtons.Left
            && _watermarkPlacementMode)
        {
            if (Contains(
                _cropRectangle,
                imagePoint))
            {
                _watermarkCenter =
                    imagePoint;

                _watermarkPlacementMode =
                    false;

                Cursor =
                    Cursors.Default;

                WatermarkChanged?.Invoke(
                    this,
                    EventArgs.Empty);

                Invalidate();
            }

            return;
        }

        // --------------------------------------------------------
        // POMICANJE IZREZA
        // --------------------------------------------------------

        if (e.Button == MouseButtons.Left
            && Contains(
                _cropRectangle,
                imagePoint))
        {
            bool fullImageCrop =
                _cropRectangle.X == 0
                && _cropRectangle.Y == 0
                && _cropRectangle.Width
                    == _sourceImageSize.Width
                && _cropRectangle.Height
                    == _sourceImageSize.Height;

            if (!fullImageCrop)
            {
                _draggingCrop =
                    true;

                _cropDragOffset =
                    new PointF(
                        imagePoint.X
                        - _cropRectangle.X,

                        imagePoint.Y
                        - _cropRectangle.Y);
            }

            return;
        }

        // --------------------------------------------------------
        // PAN
        // --------------------------------------------------------

        if (e.Button == MouseButtons.Right
            || e.Button == MouseButtons.Middle)
        {
            _panning =
                true;

            _lastMousePosition =
                e.Location;

            Cursor =
                Cursors.Hand;
        }
    }

    protected override void OnMouseMove(
        MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_previewImage is null)
            return;

        if (_draggingCrop)
        {
            PointF imagePoint =
                ClientToImage(
                    e.Location);

            int newX =
                (int)Math.Round(
                    imagePoint.X
                    - _cropDragOffset.X);

            int newY =
                (int)Math.Round(
                    imagePoint.Y
                    - _cropDragOffset.Y);

            newX =
                Math.Clamp(
                    newX,
                    0,
                    _sourceImageSize.Width
                    - _cropRectangle.Width);

            newY =
                Math.Clamp(
                    newY,
                    0,
                    _sourceImageSize.Height
                    - _cropRectangle.Height);

            _cropRectangle =
                new Rectangle(
                    newX,
                    newY,
                    _cropRectangle.Width,
                    _cropRectangle.Height);

            ClearWatermarkIfOutsideCrop();

            CropChanged?.Invoke(
                this,
                EventArgs.Empty);

            Invalidate();

            return;
        }

        if (_panning)
        {
            int deltaX =
                e.X
                - _lastMousePosition.X;

            int deltaY =
                e.Y
                - _lastMousePosition.Y;

            _pan =
                new PointF(
                    _pan.X + deltaX,
                    _pan.Y + deltaY);

            _lastMousePosition =
                e.Location;

            Invalidate();
        }
    }

    protected override void OnMouseUp(
        MouseEventArgs e)
    {
        base.OnMouseUp(e);

        _draggingCrop =
            false;

        _panning =
            false;

        Cursor =
            _watermarkPlacementMode
                ? Cursors.Cross
                : Cursors.Default;
    }

    protected override void OnMouseWheel(
        MouseEventArgs e)
    {
        base.OnMouseWheel(e);

        if (_previewImage is null)
            return;

        PointF imagePointBeforeZoom =
            ClientToImage(
                e.Location);

        float factor =
            e.Delta > 0
                ? 1.15f
                : 1f / 1.15f;

        _zoom =
            Math.Clamp(
                _zoom * factor,
                0.001f,
                20f);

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
            baseScale
            * _watermarkScale;

        float watermarkWidth =
            _watermarkImage.Width
            * finalScale;

        float watermarkHeight =
            _watermarkImage.Height
            * finalScale;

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
            Rectangle.Round(
                destination);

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
    // KOORDINATE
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

            rectangle.Width
            * _zoom,

            rectangle.Height
            * _zoom);
    }

    private RectangleF ImageRectangleToClient(
        RectangleF rectangle)
    {
        return new RectangleF(
            _pan.X
            + rectangle.X * _zoom,

            _pan.Y
            + rectangle.Y * _zoom,

            rectangle.Width
            * _zoom,

            rectangle.Height
            * _zoom);
    }

    // ============================================================
    // HELPERS
    // ============================================================

    private static bool Contains(
        Rectangle rectangle,
        PointF point)
    {
        return point.X
               >= rectangle.Left

            && point.X
               <= rectangle.Right

            && point.Y
               >= rectangle.Top

            && point.Y
               <= rectangle.Bottom;
    }

    private void ClearWatermarkIfOutsideCrop()
    {
        if (_watermarkCenter is null)
            return;

        if (!Contains(
            _cropRectangle,
            _watermarkCenter.Value))
        {
            _watermarkCenter =
                null;

            WatermarkChanged?.Invoke(
                this,
                EventArgs.Empty);
        }
    }
}