using System.Drawing;
using WatermarkApp.Services;

namespace WatermarkApp;

public class MainForm : Form
{
    private string? _selectedFilePath;
    private int _currentPdfPageCount;

    private readonly ImageWatermarkService _imageWatermarkService = new();
    private readonly PdfWatermarkService _pdfWatermarkService = new();
    private readonly PdfPageSplitService _pdfPageSplitService = new();

    private readonly Button _openEditorButton;

    private readonly Label _dropLabel;
    private readonly Button _browseButton;
    private readonly Label _selectedFileLabel;

    private readonly RadioButton _processWholeFileRadioButton;
    private readonly RadioButton _extractPageRadioButton;
    private readonly RadioButton _splitPageRadioButton;

    private readonly Label _pageInfoLabel;
    private readonly Label _pageNumberLabel;
    private readonly TextBox _pageNumberInput;

    private readonly Label _opacityLabel;
    private readonly TextBox _opacityInput;

    private readonly Button _applyButton;

    public MainForm() : this(returnToEditor: false)
    {
    }

    internal MainForm(bool returnToEditor)
    {
        Text = "Document Tools";

        Width = 600;
        Height = 620;

        StartPosition = returnToEditor ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;

        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        AllowDrop = true;

        using (var iconStream =
            EmbeddedResourceHelper.GetAppIconStream())
        {
            using var loadedIcon =
                new Icon(iconStream);

            Icon =
                (Icon)loadedIcon.Clone();
        }

        // ========================================================
        // EDITOR KARTE
        // ========================================================

        _openEditorButton = new Button
        {
            Text = returnToEditor ? "Vrati se u uređivač" : "Otvori uređivač datoteka",
            Width = 240,
            Height = 40,
            Left = 40,
            Top = 20
        };

        var openJpegToPdfButton = new Button
        {
            Text = "JPEG u PDF",
            Width = 240,
            Height = 40,
            Left = 300,
            Top = 20
        };

        // ========================================================
        // QUICK TOOLS NASLOV
        // ========================================================

        var quickToolsLabel = new Label
        {
            Text = "Brza obrada datoteke",
            AutoSize = true,
            Left = 40,
            Top = 78,
            Font = new Font(
                Font.FontFamily,
                9f,
                FontStyle.Bold)
        };

        // ========================================================
        // DRAG & DROP
        // ========================================================

        _dropLabel = new Label
        {
            Text = "Povuci JPG, JPEG, PNG ili PDF datoteku ovdje",
            AutoSize = false,
            Width = 500,
            Height = 65,
            Left = 40,
            Top = 105,
            TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle,
            AllowDrop = true
        };

        // ========================================================
        // FILE EXPLORER
        // ========================================================

        _browseButton = new Button
        {
            Text = "Odaberi datoteku",
            Width = 180,
            Height = 35,
            Left = 200,
            Top = 182
        };

        _selectedFileLabel = new Label
        {
            Text = "Nije odabrana datoteka",
            AutoSize = false,
            Width = 500,
            Height = 35,
            Left = 40,
            Top = 225,
            TextAlign = ContentAlignment.MiddleCenter
        };

        // ========================================================
        // NAČIN OBRADE
        // ========================================================

        _processWholeFileRadioButton = new RadioButton
        {
            Text = "Dodaj vodeni žig na cijelu datoteku",
            AutoSize = true,
            Left = 120,
            Top = 270,
            Checked = true
        };

        _extractPageRadioButton = new RadioButton
        {
            Text = "Izdvoji PDF stranicu i dodaj vodeni žig",
            AutoSize = true,
            Left = 120,
            Top = 300,
            Enabled = false
        };

        _splitPageRadioButton = new RadioButton
        {
            Text = "Podijeli PDF stranicu na lijevu i desnu polovicu",
            AutoSize = true,
            Left = 120,
            Top = 330,
            Enabled = false
        };

        // ========================================================
        // PDF INFO
        // ========================================================

        _pageInfoLabel = new Label
        {
            Text = "",
            AutoSize = false,
            Width = 340,
            Height = 25,
            Left = 120,
            Top = 365,
            TextAlign = ContentAlignment.MiddleLeft
        };

        // ========================================================
        // BROJ STRANICE
        // ========================================================

        _pageNumberLabel = new Label
        {
            Text = "Broj stranice:",
            AutoSize = true,
            Left = 120,
            Top = 405,
            Enabled = false
        };

        _pageNumberInput = new TextBox
        {
            Text = "1",
            Width = 100,
            Height = 30,
            Left = 225,
            Top = 400,
            Enabled = false
        };

        // ========================================================
        // OPACITY
        // ========================================================

        _opacityLabel = new Label
        {
            Text = "Opacity (%):",
            AutoSize = true,
            Left = 120,
            Top = 445
        };

        _opacityInput = new TextBox
        {
            Text = "15",
            Width = 100,
            Height = 30,
            Left = 225,
            Top = 440
        };

        // ========================================================
        // APPLY
        // ========================================================

        _applyButton = new Button
        {
            Text = "Primijeni",
            Width = 200,
            Height = 45,
            Left = 190,
            Top = 490
        };

        // ========================================================
        // CONTROLS
        // ========================================================

        var content = new Panel { Dock = DockStyle.Fill, AllowDrop = true };
        content.Controls.AddRange([
            _openEditorButton, openJpegToPdfButton, quickToolsLabel,
            _dropLabel, _browseButton, _selectedFileLabel,
            _processWholeFileRadioButton, _extractPageRadioButton, _splitPageRadioButton,
            _pageInfoLabel, _pageNumberLabel, _pageNumberInput,
            _opacityLabel, _opacityInput, _applyButton
        ]);
        var menu = new MenuStrip();
        menu.Items.Add(StartupWindowPreference.CreateSettingsMenu(this));
        Controls.Add(content);
        Controls.Add(menu);
        MainMenuStrip = menu;

        // ========================================================
        // EVENTS
        // ========================================================

        if (returnToEditor)
            _openEditorButton.Click += (_, _) => Close();
        else
            _openEditorButton.Click += OpenEditorButton_Click;

        openJpegToPdfButton.Click += (_, _) =>
        {
            using var form = new JpegToPdfForm();

            form.ShowDialog(this);
        };

        _browseButton.Click +=
            BrowseButton_Click;

        _applyButton.Click +=
            ApplyButton_Click;

        _processWholeFileRadioButton.CheckedChanged +=
            PageModeRadioButton_CheckedChanged;

        _extractPageRadioButton.CheckedChanged +=
            PageModeRadioButton_CheckedChanged;

        _splitPageRadioButton.CheckedChanged +=
            PageModeRadioButton_CheckedChanged;

        DragEnter +=
            MainForm_DragEnter;

        DragDrop +=
            MainForm_DragDrop;

        content.DragEnter += MainForm_DragEnter;
        content.DragDrop += MainForm_DragDrop;

        _dropLabel.DragEnter +=
            MainForm_DragEnter;

        _dropLabel.DragDrop +=
            MainForm_DragDrop;

        var jpegToPdfService = new JpegToPdfService();

    }

    // ============================================================
    // EDITOR
    // ============================================================

    private void OpenEditorButton_Click(
    object? sender,
    EventArgs e)
    {
        using var editor =
            new EditorForm();

        editor.ShowDialog(this);
    }

    // ============================================================
    // FILE EXPLORER
    // ============================================================

    private void BrowseButton_Click(
        object? sender,
        EventArgs e)
    {
        using var dialog =
            new OpenFileDialog
            {
                Title =
                    "Odaberi datoteku",

                Filter =
                    "Podržane datoteke|*.jpg;*.jpeg;*.png;*.pdf|" +
                    "Slike|*.jpg;*.jpeg;*.png|" +
                    "PDF|*.pdf"
            };

        if (dialog.ShowDialog()
            == DialogResult.OK)
        {
            SetSelectedFile(
                dialog.FileName);
        }
    }

    // ============================================================
    // DRAG & DROP
    // ============================================================

    private void MainForm_DragEnter(
        object? sender,
        DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(
            DataFormats.FileDrop) == true)
        {
            e.Effect =
                DragDropEffects.Copy;
        }
        else
        {
            e.Effect =
                DragDropEffects.None;
        }
    }

    private void MainForm_DragDrop(
        object? sender,
        DragEventArgs e)
    {
        if (e.Data?.GetData(
            DataFormats.FileDrop)
            is not string[] files)
        {
            return;
        }

        if (files.Length == 0)
            return;

        string file =
            files[0];

        if (!IsSupportedFile(file))
        {
            MessageBox.Show(
                "Trenutno su podržani JPG, JPEG, PNG i PDF.",
                "Nepodržana datoteka",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return;
        }

        SetSelectedFile(file);
    }

    // ============================================================
    // SELECTED FILE
    // ============================================================

    private void SetSelectedFile(
        string filePath)
    {
        _selectedFilePath =
            filePath;

        _selectedFileLabel.Text =
            $"Odabrano: {Path.GetFileName(filePath)}";

        string extension =
            Path.GetExtension(filePath)
                .ToLowerInvariant();

        bool isPdf =
            extension == ".pdf";

        if (isPdf)
        {
            try
            {
                int pageCount =
                    _pdfWatermarkService
                        .GetPageCount(filePath);

                _currentPdfPageCount =
                    pageCount;

                _extractPageRadioButton.Enabled =
                    true;

                _splitPageRadioButton.Enabled =
                    true;

                _pageNumberInput.Text =
                    "1";

                _pageInfoLabel.Text =
                    $"PDF ima {pageCount} stranica.";
            }
            catch (Exception ex)
            {
                _currentPdfPageCount =
                    0;

                _extractPageRadioButton.Enabled =
                    false;

                _splitPageRadioButton.Enabled =
                    false;

                _pageNumberInput.Enabled =
                    false;

                _pageNumberLabel.Enabled =
                    false;

                _pageInfoLabel.Text =
                    "Nije moguće pročitati broj stranica.";

                MessageBox.Show(
                    $"PDF nije moguće pročitati:\n\n{ex.Message}",
                    "Greška",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        else
        {
            _currentPdfPageCount =
                0;

            _processWholeFileRadioButton.Checked =
                true;

            _extractPageRadioButton.Enabled =
                false;

            _splitPageRadioButton.Enabled =
                false;

            _pageNumberInput.Enabled =
                false;

            _pageNumberLabel.Enabled =
                false;

            _pageNumberInput.Text =
                "1";

            _pageInfoLabel.Text =
                "";
        }
    }

    // ============================================================
    // RADIO BUTTON LOGIC
    // ============================================================

    private void PageModeRadioButton_CheckedChanged(
        object? sender,
        EventArgs e)
    {
        bool pageModeEnabled =
            _extractPageRadioButton.Checked
            || _splitPageRadioButton.Checked;

        _pageNumberInput.Enabled =
            pageModeEnabled;

        _pageNumberLabel.Enabled =
            pageModeEnabled;

        // Split ne koristi watermark.
        bool watermarkEnabled =
            !_splitPageRadioButton.Checked;

        _opacityInput.Enabled =
            watermarkEnabled;

        _opacityLabel.Enabled =
            watermarkEnabled;
    }

    // ============================================================
    // PAGE NUMBER VALIDATION
    // ============================================================

    private bool TryGetValidPageNumber(
        out int pageNumber)
    {
        pageNumber =
            0;

        string enteredText =
            _pageNumberInput.Text.Trim();

        if (!int.TryParse(
            enteredText,
            out pageNumber))
        {
            MessageBox.Show(
                "Unesi ispravan cijeli broj stranice.",
                "Neispravan broj stranice",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _pageNumberInput.Focus();
            _pageNumberInput.SelectAll();

            return false;
        }

        if (pageNumber < 1
            || pageNumber > _currentPdfPageCount)
        {
            MessageBox.Show(
                $"Stranica {pageNumber} ne postoji.\n\n" +
                $"PDF ima {_currentPdfPageCount} stranica.\n" +
                $"Unesi broj između 1 i {_currentPdfPageCount}.",
                "Neispravan broj stranice",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _pageNumberInput.Focus();
            _pageNumberInput.SelectAll();

            return false;
        }

        return true;
    }

    // ============================================================
    // OPACITY VALIDATION
    // ============================================================

    private bool TryGetValidOpacity(
        out float opacity)
    {
        opacity =
            0f;

        string enteredText =
            _opacityInput.Text.Trim();

        if (!int.TryParse(
            enteredText,
            out int opacityPercentage))
        {
            MessageBox.Show(
                "Unesi ispravan cijeli broj za opacity.",
                "Neispravan opacity",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _opacityInput.Focus();
            _opacityInput.SelectAll();

            return false;
        }

        if (opacityPercentage < 1
            || opacityPercentage > 100)
        {
            MessageBox.Show(
                $"Opacity {opacityPercentage}% nije dopušten.\n\n" +
                "Unesi vrijednost između 1 i 100.",
                "Neispravan opacity",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            _opacityInput.Focus();
            _opacityInput.SelectAll();

            return false;
        }

        opacity =
            opacityPercentage / 100f;

        return true;
    }

    // ============================================================
    // APPLY
    // ============================================================

    private void ApplyButton_Click(
        object? sender,
        EventArgs e)
    {
        if (_selectedFilePath is null)
        {
            MessageBox.Show(
                "Prvo odaberi datoteku.",
                "Nema datoteke",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            return;
        }

        try
        {
            string extension =
                Path.GetExtension(
                    _selectedFilePath)
                .ToLowerInvariant();

            float opacity =
                0f;

            // Split ne koristi watermark.
            if (!_splitPageRadioButton.Checked)
            {
                if (!TryGetValidOpacity(
                    out opacity))
                {
                    return;
                }
            }

            string outputPath;

            // ====================================================
            // SPLIT PDF STRANICE
            // ====================================================

            if (extension == ".pdf"
                && _splitPageRadioButton.Checked)
            {
                if (!TryGetValidPageNumber(
                    out int pageNumber))
                {
                    return;
                }

                string leftOutputPath =
                    GetSplitPageOutputPath(
                        _selectedFilePath,
                        pageNumber,
                        "left");

                string rightOutputPath =
                    GetSplitPageOutputPath(
                        _selectedFilePath,
                        pageNumber,
                        "right");

                _pdfPageSplitService.SplitPage(
                    _selectedFilePath,
                    pageNumber,
                    leftOutputPath,
                    rightOutputPath);

                MessageBox.Show(
                    $"Stranica {pageNumber} je uspješno podijeljena.\n\n" +
                    $"Lijeva:\n{leftOutputPath}\n\n" +
                    $"Desna:\n{rightOutputPath}",
                    "Gotovo",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                return;
            }

            // ====================================================
            // EXTRACT PDF PAGE + WATERMARK
            // ====================================================

            if (extension == ".pdf"
                && _extractPageRadioButton.Checked)
            {
                if (!TryGetValidPageNumber(
                    out int pageNumber))
                {
                    return;
                }

                outputPath =
                    GetExtractedPageOutputPath(
                        _selectedFilePath,
                        pageNumber);

                _pdfWatermarkService
                    .ExtractPageAndApplyWatermark(
                        _selectedFilePath,
                        outputPath,
                        pageNumber,
                        opacity);
            }

            // ====================================================
            // WHOLE PDF + WATERMARK
            // ====================================================

            else if (extension == ".pdf")
            {
                outputPath =
                    GetOutputPath(
                        _selectedFilePath);

                _pdfWatermarkService.ApplyWatermark(
                    _selectedFilePath,
                    outputPath,
                    opacity);
            }

            // ====================================================
            // IMAGE + WATERMARK
            // ====================================================

            else
            {
                outputPath =
                    GetOutputPath(
                        _selectedFilePath);

                if (File.Exists(outputPath))
                {
                    MessageBox.Show(
                        this,
                        $"Obrada je preskočena jer izlazna datoteka već postoji:\n\n{outputPath}",
                        "Preskočeno",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                _imageWatermarkService.ApplyWatermark(
                    _selectedFilePath,
                    outputPath,
                    opacity);
            }

            MessageBox.Show(
                $"Obrada je uspješno završena.\n\n{outputPath}",
                "Gotovo",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Dogodila se greška:\n\n{ex.Message}",
                "Greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    // ============================================================
    // OUTPUT NAMES
    // ============================================================

    private static string GetOutputPath(
        string inputPath)
    {
        string directory =
            Path.GetDirectoryName(inputPath)
            ?? throw new InvalidOperationException(
                "Nije moguće odrediti folder datoteke.");

        string fileName =
            Path.GetFileNameWithoutExtension(
                inputPath);

        string extension =
            Path.GetExtension(
                inputPath);

        return Path.Combine(
            directory,
            $"{fileName}_watermarked{extension}");
    }

    private static string GetExtractedPageOutputPath(
        string inputPath,
        int pageNumber)
    {
        string directory =
            Path.GetDirectoryName(inputPath)
            ?? throw new InvalidOperationException(
                "Nije moguće odrediti folder datoteke.");

        string fileName =
            Path.GetFileNameWithoutExtension(
                inputPath);

        return Path.Combine(
            directory,
            $"{fileName}_page_{pageNumber}_watermarked.pdf");
    }

    private static string GetSplitPageOutputPath(
        string inputPath,
        int pageNumber,
        string side)
    {
        string directory =
            Path.GetDirectoryName(inputPath)
            ?? throw new InvalidOperationException(
                "Nije moguće odrediti folder datoteke.");

        string fileName =
            Path.GetFileNameWithoutExtension(
                inputPath);

        return Path.Combine(
            directory,
            $"{fileName}_page_{pageNumber}_{side}.pdf");
    }

    // ============================================================
    // SUPPORTED FILES
    // ============================================================

    private static bool IsSupportedFile(
        string filePath)
    {
        string extension =
            Path.GetExtension(filePath)
                .ToLowerInvariant();

        return extension is
            ".jpg"
            or ".jpeg"
            or ".png"
            or ".pdf";
    }
}
