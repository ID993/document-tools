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

    private Bitmap? _sourceImage;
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

    private readonly Label _watermarkScaleLabel;
    private readonly TextBox _watermarkScaleInput;

    private readonly Button _placeWatermarkButton;
    private readonly Button _clearWatermarkButton;

    private readonly Button _saveAsButton;

    public EditorForm()
    {
        Text =
            "Editor karte";

        Width =
            1300;

        Height =
            850;

        MinimumSize =
            new Size(
                1000,
                700);

        StartPosition =
            FormStartPosition.CenterParent;

        AllowDrop =
            true;

        KeyPreview =
            true;

        using (var iconStream =
            EmbeddedResourceHelper.GetAppIconStream())
        {
            using var loadedIcon =
                new Icon(iconStream);

            Icon =
                (Icon)loadedIcon.Clone();
        }

        // ========================================================
        // SIDE PANEL
        // ========================================================

        var sidePanel =
            new Panel
            {
                Dock =
                    DockStyle.Left,

                Width =
                    320,

                Padding =
                    new Padding(15),

                AutoScroll =
                    true,

                AllowDrop =
                    true
            };

        // ========================================================
        // CANVAS
        // ========================================================

        _canvas =
            new ImageEditorCanvas
            {
                Dock =
                    DockStyle.Fill,

                AllowDrop =
                    true
            };

        Controls.Add(
            _canvas);

        Controls.Add(
            sidePanel);

        // ========================================================
        // OPEN
        // ========================================================

        _openButton =
            new Button
            {
                Text =
                    "Otvori kartu",

                Left = 15,
                Top = 20,

                Width = 270,
                Height = 40
            };

        _imageInfoLabel =
            new Label
            {
                Text =
                    "Nije otvorena datoteka.",

                Left = 15,
                Top = 75,

                Width = 270,
                Height = 80
            };

        // ========================================================
        // FORMAT
        // ========================================================

        var formatLabel =
            new Label
            {
                Text =
                    "Format:",

                Left = 15,
                Top = 165,

                AutoSize =
                    true
            };

        _paperFormatComboBox =
            new ComboBox
            {
                Left = 15,
                Top = 190,

                Width = 270,

                DropDownStyle =
                    ComboBoxStyle.DropDownList,

                Enabled =
                    false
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

        _paperFormatComboBox.SelectedIndex =
            0;

        // ========================================================
        // ORIENTATION
        // ========================================================

        var orientationLabel =
            new Label
            {
                Text =
                    "Orijentacija:",

                Left = 15,
                Top = 230,

                AutoSize =
                    true
            };

        _portraitRadioButton =
            new RadioButton
            {
                Text =
                    "Portret",

                Left = 15,
                Top = 255,

                AutoSize =
                    true,

                Checked =
                    true,

                Enabled =
                    false
            };

        _landscapeRadioButton =
            new RadioButton
            {
                Text =
                    "Pejzaž",

                Left = 110,
                Top = 255,

                AutoSize =
                    true,

                Enabled =
                    false
            };

        // ========================================================
        // CROP INFO
        // ========================================================

        _cropInfoLabel =
            new Label
            {
                Text =
                    "",

                Left = 15,
                Top = 290,

                Width = 270,
                Height = 75
            };

        // ========================================================
        // OPACITY
        // ========================================================

        _opacityLabel =
            new Label
            {
                Text =
                    "Opacity vodenog žiga (%):",

                Left = 15,
                Top = 375,

                AutoSize =
                    true
            };

        _opacityInput =
            new TextBox
            {
                Text =
                    "15",

                Left = 15,
                Top = 400,

                Width = 100,

                Enabled =
                    false
            };

        // ========================================================
        // WATERMARK SCALE
        // ========================================================

        _watermarkScaleLabel =
            new Label
            {
                Text =
                    "Veličina vodenog žiga (%):",

                Left = 15,
                Top = 440,

                AutoSize =
                    true
            };

        _watermarkScaleInput =
            new TextBox
            {
                Text =
                    "50",

                Left = 15,
                Top = 465,

                Width = 100,

                Enabled =
                    false
            };

        // ========================================================
        // WATERMARK BUTTONS
        // ========================================================

        _placeWatermarkButton =
            new Button
            {
                Text =
                    "Postavi vodeni žig (F2)",

                Left = 15,
                Top = 505,

                Width = 270,
                Height = 35,

                Enabled =
                    false
            };

        _clearWatermarkButton =
            new Button
            {
                Text =
                    "Ukloni vodeni žig (F3)",

                Left = 15,
                Top = 550,

                Width = 270,
                Height = 35,

                Enabled =
                    false
            };

        // ========================================================
        // FIT
        // ========================================================

        _fitButton =
            new Button
            {
                Text =
                    "Prilagodi prikazu",

                Left = 15,
                Top = 600,

                Width = 270,
                Height = 35,

                Enabled =
                    false
            };

        // ========================================================
        // SAVE AS
        // ========================================================

        _saveAsButton =
            new Button
            {
                Text =
                    "Spremi kao...",

                Left = 15,
                Top = 655,

                Width = 270,
                Height = 45,

                Enabled =
                    false
            };

        // ========================================================
        // STATUS
        // ========================================================

        _statusLabel =
            new Label
            {
                Text =
                    "Povuci JPG/TIFF na editor ili klikni \"Otvori kartu\".",

                Left = 15,
                Top = 720,

                Width = 270,
                Height = 70
            };

        // ========================================================
        // ADD CONTROLS
        // ========================================================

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
            _watermarkScaleLabel);

        sidePanel.Controls.Add(
            _watermarkScaleInput);

        sidePanel.Controls.Add(
            _placeWatermarkButton);

        sidePanel.Controls.Add(
            _clearWatermarkButton);

        sidePanel.Controls.Add(
            _fitButton);

        sidePanel.Controls.Add(
            _saveAsButton);

        sidePanel.Controls.Add(
            _statusLabel);

        // ========================================================
        // WATERMARK RESOURCE
        // ========================================================

        LoadWatermark();

        // ========================================================
        // EVENTS
        // ========================================================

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

        _watermarkScaleInput.TextChanged +=
            WatermarkScaleInput_TextChanged;

        _placeWatermarkButton.Click +=
            PlaceWatermarkButton_Click;

        _clearWatermarkButton.Click +=
            ClearWatermarkButton_Click;

        _fitButton.Click +=
            (_, _) =>
                _canvas.FitToView();

        _saveAsButton.Click +=
            SaveAsButton_Click;

        _canvas.CropChanged +=
            (_, _) =>
                UpdateCropInfo();

        _canvas.WatermarkChanged +=
            (_, _) =>
                UpdateWatermarkStatus();

        KeyDown +=
            EditorForm_KeyDown;

        // ========================================================
        // DRAG & DROP
        // ========================================================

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
            Image.FromStream(
                stream);

        _watermarkImage =
            new Bitmap(
                image);

        _canvas.SetWatermarkImage(
            _watermarkImage);
    }

    // ============================================================
    // OPEN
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

        e.Effect =
            IsSupportedEditorFile(
                files[0])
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
    // LOAD IMAGE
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

            newSourceImage =
                new Bitmap(
                    filePath);

            if (newSourceImage.HorizontalResolution <= 0
                || newSourceImage.VerticalResolution <= 0)
            {
                throw new InvalidOperationException(
                    "Slika nema ispravan DPI metadata.");
            }

            newPreviewImage =
                CreatePreviewBitmap(
                    newSourceImage);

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

            _watermarkScaleInput.Enabled =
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
                "Karta je učitana.";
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
    // PREVIEW
    // ============================================================

    private static Bitmap CreatePreviewBitmap(
        Bitmap sourceImage)
    {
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
                    sourceWidth
                    * scale));

        int previewHeight =
            Math.Max(
                1,
                (int)Math.Round(
                    sourceHeight
                    * scale));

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
    // CROP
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
            $"Položaj: X={crop.X}, Y={crop.Y}\n" +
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

        _saveAsButton.Enabled =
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
        opacity =
            0f;

        if (!int.TryParse(
            _opacityInput.Text.Trim(),
            out int percentage))
        {
            ShowOpacityError(
                "Unesi ispravan cijeli broj za opacity.");

            return false;
        }

        if (percentage < 1
            || percentage > 100)
        {
            ShowOpacityError(
                $"Opacity {percentage}% nije dopušten.\n\n" +
                "Unesi vrijednost između 1 i 100.");

            return false;
        }

        opacity =
            percentage / 100f;

        return true;
    }

    private void ShowOpacityError(
        string message)
    {
        MessageBox.Show(
            message,
            "Neispravan opacity",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

        _opacityInput.Focus();
        _opacityInput.SelectAll();
    }

    // ============================================================
    // WATERMARK SCALE
    // ============================================================

    private void WatermarkScaleInput_TextChanged(
        object? sender,
        EventArgs e)
    {
        if (int.TryParse(
            _watermarkScaleInput.Text.Trim(),
            out int percentage)
            && percentage >= 1
            && percentage <= 200)
        {
            _canvas.SetWatermarkScale(
                percentage / 100f);
        }
    }

    private bool TryGetWatermarkScale(
        out float scale)
    {
        scale =
            1f;

        if (!int.TryParse(
            _watermarkScaleInput.Text.Trim(),
            out int percentage))
        {
            ShowWatermarkScaleError(
                "Unesi ispravan cijeli broj za veličinu vodenog žiga.");

            return false;
        }

        if (percentage < 1
            || percentage > 200)
        {
            ShowWatermarkScaleError(
                $"Veličina {percentage}% nije dopuštena.\n\n" +
                "Unesi vrijednost između 1 i 200.");

            return false;
        }

        scale =
            percentage / 100f;

        return true;
    }

    private void ShowWatermarkScaleError(
        string message)
    {
        MessageBox.Show(
            message,
            "Neispravna veličina vodenog žiga",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

        _watermarkScaleInput.Focus();
        _watermarkScaleInput.SelectAll();
    }

    // ============================================================
    // WATERMARK
    // ============================================================

    private void PlaceWatermarkButton_Click(
        object? sender,
        EventArgs e)
    {
        StartWatermarkPlacement();
    }

    private void StartWatermarkPlacement()
    {
        if (!_cropIsValid)
            return;

        if (!TryGetOpacity(
            out float opacity))
        {
            return;
        }

        if (!TryGetWatermarkScale(
            out float scale))
        {
            return;
        }

        _canvas.SetWatermarkOpacity(
            opacity);

        _canvas.SetWatermarkScale(
            scale);

        _canvas.BeginWatermarkPlacement();

        _statusLabel.Text =
            "Klikni na željeno mjesto unutar zelenog izreza.";
    }

    private void ClearWatermarkButton_Click(
        object? sender,
        EventArgs e)
    {
        RemoveWatermark();
    }

    private void RemoveWatermark()
    {
        _canvas.ClearWatermark();

        _statusLabel.Text =
            "Vodeni žig je uklonjen.";
    }

    private void UpdateWatermarkStatus()
    {
        _statusLabel.Text =
            _canvas.WatermarkCenter is null
                ? "Vodeni žig nije postavljen."
                : "Vodeni žig je postavljen.";
    }

    // ============================================================
    // KEYBOARD SHORTCUTS
    // ============================================================

    private void EditorForm_KeyDown(
        object? sender,
        KeyEventArgs e)
    {
        // F2 = postavi vodeni žig
        if (e.KeyCode == Keys.F2)
        {
            if (_cropIsValid)
            {
                StartWatermarkPlacement();

                e.Handled =
                    true;

                e.SuppressKeyPress =
                    true;
            }

            return;
        }

        // F3 = ukloni vodeni žig
        if (e.KeyCode == Keys.F3)
        {
            if (_canvas.WatermarkCenter
                is not null)
            {
                RemoveWatermark();

                e.Handled =
                    true;

                e.SuppressKeyPress =
                    true;
            }
        }
    }

    // ============================================================
    // SAVE AS...
    // ============================================================

    private void SaveAsButton_Click(
        object? sender,
        EventArgs e)
    {
        if (!CanExport())
            return;

        using var dialog =
            new SaveFileDialog
            {
                Title =
                    "Spremi kao",

                Filter =
                    "JPG (*.jpg)|*.jpg|" +
                    "JPEG (*.jpeg)|*.jpeg|" +
                    "TIFF (*.tif)|*.tif|" +
                    "TIFF (*.tiff)|*.tiff|" +
                    "PNG (*.png)|*.png|" +
                    "PDF (*.pdf)|*.pdf",

                FilterIndex =
                    GetInitialSaveFilterIndex(),

                FileName =
                    BuildSuggestedBaseName(),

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

        string extension =
            GetExtensionForFilterIndex(
                dialog.FilterIndex);

        string outputPath =
            Path.ChangeExtension(
                dialog.FileName,
                extension);

        if (IsOriginalPath(
            outputPath))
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

        float watermarkScale =
            GetWatermarkScaleForExport();

        using Bitmap output =
            _editorService
                .CreateEditedBitmap(
                    _sourceImage!,
                    _canvas.CropRectangle,
                    _canvas.WatermarkCenter,
                    _watermarkImage!,
                    opacity,
                    watermarkScale);

        // --------------------------------------------------------
        // PDF
        // --------------------------------------------------------

        if (extension == ".pdf")
        {
            _pdfExportService
                .SaveBitmapAsPdf(
                    output,
                    outputPath);

            MessageBox.Show(
                $"PDF je spremljen:\n\n{outputPath}",
                "Gotovo",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            return;
        }

        // --------------------------------------------------------
        // IMAGE
        // --------------------------------------------------------

        _editorService
            .SaveImage(
                output,
                outputPath);

        MessageBox.Show(
            $"Slika je spremljena:\n\n{outputPath}",
            "Gotovo",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    // ============================================================
    // SAVE FORMAT
    // ============================================================

    private int GetInitialSaveFilterIndex()
    {
        if (_sourcePath is null)
            return 1;

        string extension =
            Path.GetExtension(
                _sourcePath)
            .ToLowerInvariant();

        return extension switch
        {
            ".jpg" => 1,
            ".jpeg" => 2,
            ".tif" => 3,
            ".tiff" => 4,
            _ => 1
        };
    }

    private static string GetExtensionForFilterIndex(
        int filterIndex)
    {
        return filterIndex switch
        {
            1 => ".jpg",
            2 => ".jpeg",
            3 => ".tif",
            4 => ".tiff",
            5 => ".png",
            6 => ".pdf",

            _ => ".jpg"
        };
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
            is not null)
        {
            if (!TryGetOpacity(
                out _))
            {
                return false;
            }

            if (!TryGetWatermarkScale(
                out _))
            {
                return false;
            }
        }

        return true;
    }

    private float GetOpacityForExport()
    {
        if (_canvas.WatermarkCenter
            is null)
        {
            return 0.15f;
        }

        if (!TryGetOpacity(
            out float opacity))
        {
            throw new InvalidOperationException(
                "Opacity nije ispravan.");
        }

        return opacity;
    }

    private float GetWatermarkScaleForExport()
    {
        if (_canvas.WatermarkCenter
            is null)
        {
            return 1f;
        }

        if (!TryGetWatermarkScale(
            out float scale))
        {
            throw new InvalidOperationException(
                "Veličina vodenog žiga nije ispravna.");
        }

        return scale;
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

    // ============================================================
    // FILE NAMES
    // ============================================================

    private string BuildSuggestedBaseName()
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
                $"{baseName}_edited";
        }

        string orientation =
            GetSelectedOrientation()
                == PaperOrientation.Portrait
                ? "portrait"
                : "landscape";

        return
            $"{baseName}_{format}_{orientation}_crop";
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