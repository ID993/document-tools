using System.Drawing;
using System.Drawing.Drawing2D;
using WatermarkApp.Controls;
using WatermarkApp.Models;
using WatermarkApp.Services;

namespace WatermarkApp;

public class EditorForm : Form
{
    private readonly ImageEditorService _editorService = new();
    private readonly PdfExportService _pdfExportService = new();

    // Originalna full-resolution slika.
    // SAMO ona se koristi za finalni crop/export.
    private Bitmap? _sourceImage;

    // Smanjena verzija samo za prikaz.
    private Bitmap? _previewImage;

    private Bitmap? _watermarkImage;

    private string? _sourcePath;

    private bool _cropIsValid;

    private readonly ImageEditorCanvas _canvas;

    private readonly Button _openButton;
    private readonly Button _fitButton;

    private readonly ComboBox _paperFormatComboBox;

    private readonly RadioButton _portraitRadioButton;
    private readonly RadioButton _landscapeRadioButton;

    private readonly Label _imageInfoLabel;
    private readonly Label _cropInfoLabel;
    private readonly Label _statusLabel;

    private readonly Label _opacityLabel;
    private readonly TextBox _opacityInput;

    private readonly Button _placeWatermarkButton;
    private readonly Button _clearWatermarkButton;

    private readonly Button _saveImageButton;
    private readonly Button _savePdfButton;

    public EditorForm()
    {
        Text = "Map editor";

        // Editor se odmah otvara maksimiziran.
        WindowState =
            FormWindowState.Maximized;

        MinimumSize =
            new Size(
                1000,
                700);

        StartPosition =
            FormStartPosition.CenterParent;

        AllowDrop = true;

        using (var iconStream =
            EmbeddedResourceHelper.GetAppIconStream())
        {
            using var loadedIcon =
                new Icon(iconStream);

            Icon =
                (Icon)loadedIcon.Clone();
        }

        // --------------------------------------------------------
        // LEFT PANEL
        // --------------------------------------------------------

        var sidePanel =
            new Panel
            {
                Dock =
                    DockStyle.Left,

                Width = 300,

                Padding =
                    new Padding(15),

                AutoScroll = true,

                AllowDrop = true
            };

        // --------------------------------------------------------
        // CANVAS
        // --------------------------------------------------------

        _canvas =
            new ImageEditorCanvas
            {
                Dock =
                    DockStyle.Fill,

                AllowDrop = true
            };

        // Redoslijed je namjeran zbog Dock ponašanja.
        Controls.Add(_canvas);
        Controls.Add(sidePanel);

        // --------------------------------------------------------
        // OPEN
        // --------------------------------------------------------

        _openButton =
            new Button
            {
                Text =
                    "Otvori datoteku",

                Left = 15,
                Top = 20,

                Width = 250,
                Height = 40
            };

        _imageInfoLabel =
            new Label
            {
                Text =
                    "Nije otvorena datoteka.",

                Left = 15,
                Top = 75,

                Width = 250,
                Height = 90
            };

        // --------------------------------------------------------
        // PAPER FORMAT
        // --------------------------------------------------------

        var formatLabel =
            new Label
            {
                Text =
                    "Format:",

                Left = 15,
                Top = 175,

                AutoSize = true
            };

        _paperFormatComboBox =
            new ComboBox
            {
                Left = 15,
                Top = 200,

                Width = 250,

                DropDownStyle =
                    ComboBoxStyle.DropDownList,

                Enabled = false
            };

        _paperFormatComboBox.Items.AddRange(
            new object[]
            {
                "A4",
                "A3",
                "A2",
                "A1",
                "Cijela slika"
            });

        _paperFormatComboBox.SelectedIndex = 0;

        // --------------------------------------------------------
        // ORIENTATION
        // --------------------------------------------------------

        var orientationLabel =
            new Label
            {
                Text =
                    "Orijentacija:",

                Left = 15,
                Top = 240,

                AutoSize = true
            };

        _portraitRadioButton =
            new RadioButton
            {
                Text =
                    "Portret",

                Left = 15,
                Top = 265,

                AutoSize = true,

                Checked = true,

                Enabled = false
            };

        _landscapeRadioButton =
            new RadioButton
            {
                Text =
                    "Pejzaž",

                Left = 110,
                Top = 265,

                AutoSize = true,

                Enabled = false
            };

        // --------------------------------------------------------
        // CROP INFO
        // --------------------------------------------------------

        _cropInfoLabel =
            new Label
            {
                Text = "",

                Left = 15,
                Top = 305,

                Width = 250,
                Height = 80
            };

        // --------------------------------------------------------
        // OPACITY
        // --------------------------------------------------------

        _opacityLabel =
            new Label
            {
                Text =
                    "Prozirnost vodenog žiga (%):",

                Left = 15,
                Top = 395,

                AutoSize = true
            };

        _opacityInput =
            new TextBox
            {
                Text =
                    "15",

                Left = 15,
                Top = 420,

                Width = 100,

                Enabled = false
            };

        // --------------------------------------------------------
        // WATERMARK BUTTONS
        // --------------------------------------------------------

        _placeWatermarkButton =
            new Button
            {
                Text =
                    "Postavi vodeni žig",

                Left = 15,
                Top = 460,

                Width = 250,
                Height = 35,

                Enabled = false
            };

        _clearWatermarkButton =
            new Button
            {
                Text =
                    "Ukloni vodeni žig",

                Left = 15,
                Top = 505,

                Width = 250,
                Height = 35,

                Enabled = false
            };

        // --------------------------------------------------------
        // FIT
        // --------------------------------------------------------

        _fitButton =
            new Button
            {
                Text =
                    "Prilagodi prikazu",

                Left = 15,
                Top = 550,

                Width = 250,
                Height = 35,

                Enabled = false
            };

        // --------------------------------------------------------
        // SAVE
        // --------------------------------------------------------

        _saveImageButton =
            new Button
            {
                Text =
                    "Spremi kao sliku",

                Left = 15,
                Top = 605,

                Width = 250,
                Height = 40,

                Enabled = false
            };

        _savePdfButton =
            new Button
            {
                Text =
                    "Spremi kao PDF",

                Left = 15,
                Top = 655,

                Width = 250,
                Height = 40,

                Enabled = false
            };

        _statusLabel =
            new Label
            {
                Text =
                    "Povuci JPG/TIFF na editor ili klikni \"Otvori datoteku\".",

                Left = 15,
                Top = 710,

                Width = 250,
                Height = 80
            };

        // --------------------------------------------------------
        // ADD CONTROLS
        // --------------------------------------------------------

        sidePanel.Controls.Add(
            _openButton);

        sidePanel.Controls.Add(
            _imageInfoLabel);

        sidePanel.Controls.Add(
            formatLabel);

        sidePanel.Controls.Add(
            _paperFormatComboBox);

        sidePanel.Controls.Add(
            orientationLabel);

        sidePanel.Controls.Add(
            _portraitRadioButton);

        sidePanel.Controls.Add(
            _landscapeRadioButton);

        sidePanel.Controls.Add(
            _cropInfoLabel);

        sidePanel.Controls.Add(
            _opacityLabel);

        sidePanel.Controls.Add(
            _opacityInput);

        sidePanel.Controls.Add(
            _placeWatermarkButton);

        sidePanel.Controls.Add(
            _clearWatermarkButton);

        sidePanel.Controls.Add(
            _fitButton);

        sidePanel.Controls.Add(
            _saveImageButton);

        sidePanel.Controls.Add(
            _savePdfButton);

        sidePanel.Controls.Add(
            _statusLabel);

        // --------------------------------------------------------
        // WATERMARK
        // --------------------------------------------------------

        LoadWatermark();

        // --------------------------------------------------------
        // EVENTS
        // --------------------------------------------------------

        _openButton.Click +=
            OpenButton_Click;

        _paperFormatComboBox.SelectedIndexChanged +=
            CropSettingsChanged;

        _portraitRadioButton.CheckedChanged +=
            CropSettingsChanged;

        _landscapeRadioButton.CheckedChanged +=
            CropSettingsChanged;

        _opacityInput.TextChanged +=
            OpacityInput_TextChanged;

        _placeWatermarkButton.Click +=
            PlaceWatermarkButton_Click;

        _clearWatermarkButton.Click +=
            ClearWatermarkButton_Click;

        _fitButton.Click +=
            (_, _) =>
                _canvas.FitToView();

        _saveImageButton.Click +=
            SaveImageButton_Click;

        _savePdfButton.Click +=
            SavePdfButton_Click;

        _canvas.CropChanged +=
            (_, _) =>
                UpdateCropInfo();

        _canvas.WatermarkChanged +=
            (_, _) =>
                UpdateWatermarkStatus();

        // --------------------------------------------------------
        // DRAG & DROP
        // --------------------------------------------------------

        DragEnter +=
            EditorForm_DragEnter;

        DragDrop +=
            EditorForm_DragDrop;

        _canvas.DragEnter +=
            EditorForm_DragEnter;

        _canvas.DragDrop +=
            EditorForm_DragDrop;

        sidePanel.DragEnter +=
            EditorForm_DragEnter;

        sidePanel.DragDrop +=
            EditorForm_DragDrop;
    }

    // ============================================================
    // WATERMARK RESOURCE
    // ============================================================

    private void LoadWatermark()
    {
        using var stream =
            EmbeddedResourceHelper
                .GetWatermarkStream();

        using var image =
            Image.FromStream(stream);

        _watermarkImage =
            new Bitmap(image);

        _canvas.SetWatermarkImage(
            _watermarkImage);
    }

    // ============================================================
    // OPEN VIA FILE EXPLORER
    // ============================================================

    private void OpenButton_Click(
        object? sender,
        EventArgs e)
    {
        using var dialog =
            new OpenFileDialog
            {
                Title =
                    "Odaberi katastarsku kartu",

                Filter =
                    "Slike|*.jpg;*.jpeg;*.tif;*.tiff|" +
                    "JPEG|*.jpg;*.jpeg|" +
                    "TIFF|*.tif;*.tiff"
            };

        if (dialog.ShowDialog()
            != DialogResult.OK)
        {
            return;
        }

        LoadImageFile(
            dialog.FileName);
    }

    // ============================================================
    // DRAG & DROP
    // ============================================================

    private void EditorForm_DragEnter(
        object? sender,
        DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(
            DataFormats.FileDrop) != true)
        {
            e.Effect =
                DragDropEffects.None;

            return;
        }

        if (e.Data.GetData(
            DataFormats.FileDrop)
            is not string[] files
            || files.Length == 0)
        {
            e.Effect =
                DragDropEffects.None;

            return;
        }

        string filePath =
            files[0];

        e.Effect =
            IsSupportedEditorFile(filePath)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
    }

    private void EditorForm_DragDrop(
        object? sender,
        DragEventArgs e)
    {
        if (e.Data?.GetData(
            DataFormats.FileDrop)
            is not string[] files
            || files.Length == 0)
        {
            return;
        }

        string filePath =
            files[0];

        if (!IsSupportedEditorFile(
            filePath))
        {
            MessageBox.Show(
                "Editor trenutno podržava samo JPG, JPEG, TIF i TIFF datoteke.",
                "Nepodržana datoteka",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return;
        }

        LoadImageFile(
            filePath);
    }

    private static bool IsSupportedEditorFile(
        string filePath)
    {
        string extension =
            Path.GetExtension(filePath)
                .ToLowerInvariant();

        return extension is
            ".jpg"
            or ".jpeg"
            or ".tif"
            or ".tiff";
    }

    // ============================================================
    // ACTUAL IMAGE LOADING
    // ============================================================

    private void LoadImageFile(
        string filePath)
    {
        Bitmap? newSourceImage =
            null;

        Bitmap? newPreviewImage =
            null;

        try
        {
            if (!File.Exists(filePath))
            {
                MessageBox.Show(
                    "Odabrana datoteka ne postoji.",
                    "Greška",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);

                return;
            }

            if (!IsSupportedEditorFile(
                filePath))
            {
                MessageBox.Show(
                    "Editor trenutno podržava samo JPG, JPEG, TIF i TIFF datoteke.",
                    "Nepodržana datoteka",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            // Prvo učitaj novu sliku.
            // Staru ne diramo dok ne znamo da je nova ispravna.
            newSourceImage =
                new Bitmap(filePath);

            if (newSourceImage.HorizontalResolution <= 0
                || newSourceImage.VerticalResolution <= 0)
            {
                throw new InvalidOperationException(
                    "Slika nema ispravan DPI metadata.");
            }

            // Smanjeni preview.
            newPreviewImage =
                CreatePreviewBitmap(
                    newSourceImage);

            // Nova slika je uspješno učitana.
            // Tek sada možemo obrisati staru.
            _sourceImage?.Dispose();
            _previewImage?.Dispose();

            _sourceImage =
                newSourceImage;

            _previewImage =
                newPreviewImage;

            newSourceImage =
                null;

            newPreviewImage =
                null;

            _sourcePath =
                filePath;

            _canvas.SetImage(
                _previewImage,
                new Size(
                    _sourceImage.Width,
                    _sourceImage.Height));

            _paperFormatComboBox.Enabled =
                true;

            _opacityInput.Enabled =
                true;

            _fitButton.Enabled =
                true;

            _imageInfoLabel.Text =
                $"{Path.GetFileName(filePath)}\n" +
                $"{_sourceImage.Width} × {_sourceImage.Height} px\n" +
                $"DPI: {_sourceImage.HorizontalResolution:0.##} × " +
                $"{_sourceImage.VerticalResolution:0.##}";

            bool approximately300Dpi =
                Math.Abs(
                    _sourceImage.HorizontalResolution
                    - 300f) < 2f

                &&

                Math.Abs(
                    _sourceImage.VerticalResolution
                    - 300f) < 2f;

            if (!approximately300Dpi)
            {
                MessageBox.Show(
                    $"Datoteka navodi DPI:\n\n" +
                    $"{_sourceImage.HorizontalResolution:0.##} × " +
                    $"{_sourceImage.VerticalResolution:0.##}\n\n" +
                    "Izrez će se računati prema tim DPI vrijednostima.\n\n" +
                    "Ako metadata nije točan, fizička veličina izreza neće biti točna.",
                    "Provjeri DPI",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            UpdateCropFromSettings();

            _statusLabel.Text =
                "Datoteka je učitana.";
        }
        catch (Exception ex)
        {
            newSourceImage?.Dispose();
            newPreviewImage?.Dispose();

            MessageBox.Show(
                $"Datoteku nije moguće otvoriti:\n\n{ex.Message}",
                "Greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    // ============================================================
    // PREVIEW CREATION
    // ============================================================

    private static Bitmap CreatePreviewBitmap(
        Bitmap sourceImage)
    {
        // Veći broj = kvalitetniji preview, ali sporiji.
        // 2500 je dobar početni kompromis.
        const int maxPreviewDimension =
            2500;

        int sourceWidth =
            sourceImage.Width;

        int sourceHeight =
            sourceImage.Height;

        int largestDimension =
            Math.Max(
                sourceWidth,
                sourceHeight);

        // Ako je slika već mala,
        // samo napravi kopiju.
        if (largestDimension
            <= maxPreviewDimension)
        {
            return new Bitmap(
                sourceImage);
        }

        double scale =
            maxPreviewDimension
            / (double)largestDimension;

        int previewWidth =
            Math.Max(
                1,
                (int)Math.Round(
                    sourceWidth * scale));

        int previewHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    sourceHeight * scale));

        var previewBitmap =
            new Bitmap(
                previewWidth,
                previewHeight,
                System.Drawing.Imaging
                    .PixelFormat
                    .Format24bppRgb);

        using var graphics =
            Graphics.FromImage(
                previewBitmap);

        graphics.InterpolationMode =
            InterpolationMode.HighQualityBilinear;

        graphics.CompositingQuality =
            CompositingQuality.HighSpeed;

        graphics.PixelOffsetMode =
            PixelOffsetMode.HighSpeed;

        graphics.DrawImage(
            sourceImage,
            new Rectangle(
                0,
                0,
                previewWidth,
                previewHeight),
            0,
            0,
            sourceWidth,
            sourceHeight,
            GraphicsUnit.Pixel);

        return previewBitmap;
    }

    // ============================================================
    // CROP SETTINGS
    // ============================================================

    private void CropSettingsChanged(
        object? sender,
        EventArgs e)
    {
        UpdateCropFromSettings();
    }

    private void UpdateCropFromSettings()
    {
        if (_sourceImage is null)
            return;

        PaperFormat format =
            GetSelectedPaperFormat();

        bool fullImage =
            format
            == PaperFormat.FullImage;

        _portraitRadioButton.Enabled =
            !fullImage;

        _landscapeRadioButton.Enabled =
            !fullImage;

        if (fullImage)
        {
            _canvas.SetFullImageCrop();

            _cropIsValid =
                true;

            UpdateCropInfo();
            UpdateActionButtons();

            return;
        }

        PaperOrientation orientation =
            GetSelectedOrientation();

        Size cropSize =
            _editorService
                .GetCropPixelSize(
                    format,
                    orientation,
                    _sourceImage.HorizontalResolution,
                    _sourceImage.VerticalResolution);

        if (!_canvas.TrySetCropSize(
            cropSize))
        {
            _cropIsValid =
                false;

            _cropInfoLabel.Text =
                $"Odabrani {format} ne stane u ovu sliku.\n" +
                $"Potrebno: {cropSize.Width} × {cropSize.Height} px\n" +
                $"Slika: {_sourceImage.Width} × {_sourceImage.Height} px";

            UpdateActionButtons();

            return;
        }

        _cropIsValid =
            true;

        UpdateCropInfo();
        UpdateActionButtons();
    }

    private void UpdateCropInfo()
    {
        if (_sourceImage is null
            || !_cropIsValid)
        {
            return;
        }

        Rectangle crop =
            _canvas.CropRectangle;

        _cropInfoLabel.Text =
            $"Izrez: {crop.Width} × {crop.Height} px\n" +
            $"Pozicija: X={crop.X}, Y={crop.Y}\n" +
            "Lijevi klik i povlačenje = pomicanje izreza";
    }

    private void UpdateActionButtons()
    {
        bool enabled =
            _sourceImage is not null
            && _cropIsValid;

        _placeWatermarkButton.Enabled =
            enabled;

        _clearWatermarkButton.Enabled =
            enabled;

        _saveImageButton.Enabled =
            enabled;

        _savePdfButton.Enabled =
            enabled;
    }

    // ============================================================
    // OPACITY
    // ============================================================

    private void OpacityInput_TextChanged(
        object? sender,
        EventArgs e)
    {
        if (int.TryParse(
            _opacityInput.Text.Trim(),
            out int value)
            && value >= 1
            && value <= 100)
        {
            _canvas.SetWatermarkOpacity(
                value / 100f);
        }
    }

    private bool TryGetOpacity(
        out float opacity)
    {
        opacity = 0f;

        string text =
            _opacityInput.Text.Trim();

        if (!int.TryParse(
            text,
            out int percentage))
        {
            MessageBox.Show(
                "Unesi ispravan cijeli broj za prozirnost.",
                "Neispravna prozirnost",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _opacityInput.Focus();
            _opacityInput.SelectAll();

            return false;
        }

        if (percentage < 1
            || percentage > 100)
        {
            MessageBox.Show(
                $"Prozirnost {percentage}% nije dopuštena.\n\n" +
                "Unesi vrijednost između 1 i 100.",
                "Neispravna prozirnost.",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _opacityInput.Focus();
            _opacityInput.SelectAll();

            return false;
        }

        opacity =
            percentage / 100f;

        return true;
    }

    // ============================================================
    // WATERMARK
    // ============================================================

    private void PlaceWatermarkButton_Click(
        object? sender,
        EventArgs e)
    {
        if (!_cropIsValid)
            return;

        if (!TryGetOpacity(
            out float opacity))
        {
            return;
        }

        _canvas.SetWatermarkOpacity(
            opacity);

        _canvas.BeginWatermarkPlacement();

        _statusLabel.Text =
            "Klikni na željeno mjesto unutar zelenog područja izreza.";
    }

    private void ClearWatermarkButton_Click(
        object? sender,
        EventArgs e)
    {
        _canvas.ClearWatermark();

        _statusLabel.Text =
            "Vodeni žig je uklonjen.";
    }

    private void UpdateWatermarkStatus()
    {
        if (_canvas.WatermarkCenter
            is null)
        {
            _statusLabel.Text =
                "Vodeni žig nije postavljen.";
        }
        else
        {
            _statusLabel.Text =
                "Vodeni žig je postavljen.";
        }
    }

    // ============================================================
    // SAVE IMAGE
    // ============================================================

    private void SaveImageButton_Click(
        object? sender,
        EventArgs e)
    {
        if (!CanExport())
            return;

        string sourceExtension =
            Path.GetExtension(
                _sourcePath!)
            .ToLowerInvariant();

        bool isTiff =
            sourceExtension
                is ".tif"
                or ".tiff";

        string filter =
            isTiff
                ? "TIFF|*.tif"
                : "JPEG|*.jpg";

        string outputExtension =
            isTiff
                ? ".tif"
                : ".jpg";

        using var dialog =
            new SaveFileDialog
            {
                Title =
                    "Spremi obrađenu sliku",

                Filter =
                    filter,

                FileName =
                    BuildSuggestedName(
                        outputExtension),

                InitialDirectory =
                    Path.GetDirectoryName(
                        _sourcePath!),

                AddExtension =
                    true,

                OverwritePrompt =
                    true
            };

        if (dialog.ShowDialog()
            != DialogResult.OK)
        {
            return;
        }

        if (IsOriginalPath(
            dialog.FileName))
        {
            MessageBox.Show(
                "Originalna datoteka se ne smije prepisati.\n\n" +
                "Odaberi drugi naziv.",
                "Originalna datoteka",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return;
        }

        float opacity =
            GetOpacityForExport();

        using Bitmap output =
            _editorService
                .CreateEditedBitmap(
                    _sourceImage!,
                    _canvas.CropRectangle,
                    _canvas.WatermarkCenter,
                    _watermarkImage!,
                    opacity);

        _editorService
            .SaveInSameFormat(
                output,
                _sourcePath!,
                dialog.FileName);

        MessageBox.Show(
            $"Slika je spremljena:\n\n{dialog.FileName}",
            "Gotovo",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    // ============================================================
    // SAVE PDF
    // ============================================================

    private void SavePdfButton_Click(
        object? sender,
        EventArgs e)
    {
        if (!CanExport())
            return;

        using var dialog =
            new SaveFileDialog
            {
                Title =
                    "Spremi kao PDF",

                Filter =
                    "PDF|*.pdf",

                FileName =
                    BuildSuggestedName(
                        ".pdf"),

                InitialDirectory =
                    Path.GetDirectoryName(
                        _sourcePath!),

                AddExtension =
                    true,

                OverwritePrompt =
                    true
            };

        if (dialog.ShowDialog()
            != DialogResult.OK)
        {
            return;
        }

        float opacity =
            GetOpacityForExport();

        using Bitmap output =
            _editorService
                .CreateEditedBitmap(
                    _sourceImage!,
                    _canvas.CropRectangle,
                    _canvas.WatermarkCenter,
                    _watermarkImage!,
                    opacity);

        _pdfExportService
            .SaveBitmapAsPdf(
                output,
                dialog.FileName);

        MessageBox.Show(
            $"PDF je spremljen:\n\n{dialog.FileName}",
            "Gotovo",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    // ============================================================
    // EXPORT VALIDATION
    // ============================================================

    private bool CanExport()
    {
        if (_sourceImage is null
            || _sourcePath is null
            || !_cropIsValid)
        {
            MessageBox.Show(
                "Prvo otvori sliku i odaberi valjani izrez.",
                "Nema sadržaja",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return false;
        }

        if (_canvas.WatermarkCenter
            is not null
            && !TryGetOpacity(out _))
        {
            return false;
        }

        return true;
    }

    private float GetOpacityForExport()
    {
        // Ako watermark nije postavljen,
        // vrijednost se ionako neće koristiti.
        if (_canvas.WatermarkCenter
            is null)
        {
            return 0.15f;
        }

        if (!TryGetOpacity(
            out float opacity))
        {
            throw new InvalidOperationException(
                "Prozirnost nije ispravna.");
        }

        return opacity;
    }

    // ============================================================
    // FORMAT HELPERS
    // ============================================================

    private PaperFormat GetSelectedPaperFormat()
    {
        return _paperFormatComboBox
            .SelectedItem?
            .ToString() switch
        {
            "A4" =>
                PaperFormat.A4,

            "A3" =>
                PaperFormat.A3,

            "A2" =>
                PaperFormat.A2,

            "A1" =>
                PaperFormat.A1,

            "Cijela slika" =>
                PaperFormat.FullImage,

            _ =>
                PaperFormat.A4
        };
    }

    private PaperOrientation GetSelectedOrientation()
    {
        return _landscapeRadioButton.Checked
            ? PaperOrientation.Landscape
            : PaperOrientation.Portrait;
    }

    private string BuildSuggestedName(
        string extension)
    {
        string baseName =
            Path.GetFileNameWithoutExtension(
                _sourcePath!);

        PaperFormat format =
            GetSelectedPaperFormat();

        if (format
            == PaperFormat.FullImage)
        {
            return
                $"{baseName}_edit{extension}";
        }

        string orientation =
            GetSelectedOrientation()
                == PaperOrientation.Portrait
                ? "portrait"
                : "landscape";

        return
            $"{baseName}_{format}_{orientation}_crop{extension}";
    }

    private bool IsOriginalPath(
        string path)
    {
        if (_sourcePath is null)
            return false;

        return string.Equals(
            Path.GetFullPath(path),
            Path.GetFullPath(_sourcePath),
            StringComparison.OrdinalIgnoreCase);
    }

    // ============================================================
    // DISPOSE
    // ============================================================

    protected override void Dispose(
        bool disposing)
    {
        if (disposing)
        {
            _sourceImage?.Dispose();
            _previewImage?.Dispose();
            _watermarkImage?.Dispose();
        }

        base.Dispose(disposing);
    }
}