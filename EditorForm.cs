using System.Drawing;
using WatermarkApp.Controls;
using WatermarkApp.Models;
using WatermarkApp.Services;

namespace WatermarkApp;

public class EditorForm : Form
{
    private readonly ImageEditorService _editorService = new();
    private readonly CropExportService _cropExportService = new();
    private readonly CropHistory _cropHistory = new();

    private IEditorDocumentSource? _document;
    private IRasterImageSource? _source;
    private Bitmap? _watermarkImage;
    private string? _sourcePath;

    private readonly List<string> _folderFiles = new();
    private readonly HashSet<string> _processedPages =
        new(StringComparer.OrdinalIgnoreCase);

    private int _folderIndex = -1;
    private int _pageIndex;
    private bool _isExporting;
    private bool _disposeStarted;
    private Task? _exportWorker;

    private bool IsEditorAlive => !_disposeStarted && !Disposing && !IsDisposed;
    private const string ExportInProgressMessage = "Pričekaj da se trenutačni export završi.";

    private readonly ImageEditorCanvas _canvas;

    private readonly Button _openFileButton;
    private readonly Button _openFolderButton;
    private readonly Button _previousFileButton;
    private readonly Button _nextFileButton;
    private readonly Label _fileNavigationLabel;
    private readonly Button _previousPageButton;
    private readonly Button _nextPageButton;
    private readonly Label _pageNavigationLabel;
    private readonly Label _documentInfoLabel;
    private readonly ListBox _folderListBox;

    private readonly ComboBox _paperFormatComboBox;
    private readonly RadioButton _portraitRadioButton;
    private readonly RadioButton _landscapeRadioButton;
    private readonly Button _newFreeCropButton;
    private readonly Button _undoButton;
    private readonly Button _redoButton;
    private readonly Button _resetCropButton;
    private readonly Label _cropInfoLabel;

    private readonly TextBox _opacityInput;
    private readonly TextBox _watermarkScaleInput;
    private readonly Button _placeWatermarkButton;
    private readonly Button _clearWatermarkButton;

    private readonly Button _fitButton;
    private readonly Button _zoom100Button;

    private readonly ComboBox _exportProfileComboBox;
    private readonly ComboBox _nameSuffixComboBox;
    private readonly Label _exportProfileInfoLabel;
    private readonly Button _saveAsButton;

    private readonly Label _statusLabel;

    public EditorForm() : this(isStartupWindow: false)
    {
    }

    internal EditorForm(bool isStartupWindow)
    {
        Text = "Editor dokumenata i karata";
        Width = 1480;
        Height = 920;
        MinimumSize = new Size(1120, 740);
        StartPosition = isStartupWindow ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        AllowDrop = true;
        KeyPreview = true;

        using (var iconStream = EmbeddedResourceHelper.GetAppIconStream())
        using (var loadedIcon = new Icon(iconStream))
        {
            Icon = (Icon)loadedIcon.Clone();
        }

        _canvas = new ImageEditorCanvas
        {
            Dock = DockStyle.Fill,
            AllowDrop = true
        };

        var sidePanel = new Panel
        {
            Dock = DockStyle.Left,
            Width = 410,
            Padding = new Padding(10),
            BackColor = Color.FromArgb(246, 247, 249),
            AllowDrop = true
        };

        var sideLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = sidePanel.BackColor,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        sideLayout.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100f));
        sideLayout.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 238f));
        sideLayout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 100f));
        sideLayout.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 58f));

        sidePanel.Controls.Add(sideLayout);

        Controls.Add(_canvas);
        Controls.Add(sidePanel);

        var tools = new ToolStripMenuItem("Alati");
        if (isStartupWindow)
        {
            tools.DropDownItems.Add("Brza obrada", null, (_, _) =>
            {
                using var quickTools = new MainForm(returnToEditor: true);
                quickTools.ShowDialog(this);
            });
        }

        tools.DropDownItems.Add("JPEG u PDF", null, (_, _) =>
        {
            using var jpegToPdf = new JpegToPdfForm();
            jpegToPdf.ShowDialog(this);
        });

        var menu = new MenuStrip();
        menu.Items.Add(tools);
        menu.Items.Add(StartupWindowPreference.CreateSettingsMenu(this));
        Controls.Add(menu);
        MainMenuStrip = menu;

        // ========================================================
        // SOURCE / NAVIGATION - KOMPAKTNO, BEZ PRAZNE LISTE
        // ========================================================

        GroupBox sourceGroup = CreateGroup(
            "Dokument",
            378,
            232);
        sourceGroup.Dock = DockStyle.Fill;
        sourceGroup.Margin = new Padding(0, 0, 0, 6);

        _openFileButton = CreateButton(
            "Otvori datoteku",
            14,
            24,
            166,
            32);

        _openFolderButton = CreateButton(
            "Otvori folder",
            190,
            24,
            166,
            32);

        _previousFileButton = CreateButton(
            "← Datoteka",
            14,
            65,
            166,
            30);

        _nextFileButton = CreateButton(
            "Datoteka →",
            190,
            65,
            166,
            30);

        _fileNavigationLabel = new Label
        {
            Left = 14,
            Top = 97,
            Width = 342,
            Height = 20,
            TextAlign = ContentAlignment.MiddleCenter
        };

        _previousPageButton = CreateButton(
            "← Stranica",
            14,
            121,
            166,
            30);

        _nextPageButton = CreateButton(
            "Stranica →",
            190,
            121,
            166,
            30);

        _pageNavigationLabel = new Label
        {
            Left = 14,
            Top = 153,
            Width = 342,
            Height = 20,
            TextAlign = ContentAlignment.MiddleCenter
        };

        _documentInfoLabel = new Label
        {
            Left = 14,
            Top = 177,
            Width = 342,
            Height = 47,
            AutoEllipsis = true,
            Text = "Nije otvorena datoteka."
        };

        sourceGroup.Controls.Add(_openFileButton);
        sourceGroup.Controls.Add(_openFolderButton);
        sourceGroup.Controls.Add(_previousFileButton);
        sourceGroup.Controls.Add(_nextFileButton);
        sourceGroup.Controls.Add(_fileNavigationLabel);
        sourceGroup.Controls.Add(_previousPageButton);
        sourceGroup.Controls.Add(_nextPageButton);
        sourceGroup.Controls.Add(_pageNavigationLabel);
        sourceGroup.Controls.Add(_documentInfoLabel);

        sideLayout.Controls.Add(sourceGroup, 0, 0);

        // ========================================================
        // ALATI - TABOVI UMJESTO VERTIKALNOG SCROLLANJA
        // ========================================================

        var toolsTabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6)
        };

        var cropSaveTab = new TabPage("Izrez i spremanje")
        {
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var watermarkTab = new TabPage("Vodeni žig")
        {
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var filesTab = new TabPage("Popis foldera")
        {
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        toolsTabs.TabPages.Add(cropSaveTab);
        toolsTabs.TabPages.Add(watermarkTab);
        toolsTabs.TabPages.Add(filesTab);

        sideLayout.Controls.Add(toolsTabs, 0, 1);

        // ========================================================
        // TAB 1 - IZREZ
        // ========================================================

        var cropSaveLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };

        cropSaveTab.Controls.Add(cropSaveLayout);

        GroupBox cropGroup = CreateGroup(
            "1. Izrez",
            354,
            248);
        cropGroup.Margin = new Padding(0, 0, 0, 6);

        Label formatLabel = CreateLabel(
            "Format:",
            14,
            24,
            326,
            18);

        _paperFormatComboBox = new ComboBox
        {
            Left = 14,
            Top = 44,
            Width = 326,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Enabled = false
        };

        _paperFormatComboBox.Items.AddRange(
            new object[]
            {
                "A4",
                "A3",
                "A2",
                "A1",
                "Cijela slika",
                "Slobodni izrez"
            });

        _paperFormatComboBox.SelectedIndex = 0;

        Label orientationLabel = CreateLabel(
            "Orijentacija:",
            14,
            76,
            120,
            18);

        _portraitRadioButton = new RadioButton
        {
            Text = "Portret",
            Left = 132,
            Top = 75,
            AutoSize = true,
            Checked = true,
            Enabled = false
        };

        _landscapeRadioButton = new RadioButton
        {
            Text = "Pejzaž",
            Left = 224,
            Top = 75,
            AutoSize = true,
            Enabled = false
        };

        _newFreeCropButton = CreateButton(
            "Nacrtaj novi slobodni izrez (N)",
            14,
            103,
            326,
            31);

        _undoButton = CreateButton("Undo", 14, 142, 101, 29);
        _redoButton = CreateButton("Redo", 126, 142, 101, 29);
        _resetCropButton = CreateButton("Reset", 238, 142, 102, 29);

        _cropInfoLabel = new Label
        {
            Left = 14,
            Top = 181,
            Width = 326,
            Height = 55
        };

        cropGroup.Controls.Add(formatLabel);
        cropGroup.Controls.Add(_paperFormatComboBox);
        cropGroup.Controls.Add(orientationLabel);
        cropGroup.Controls.Add(_portraitRadioButton);
        cropGroup.Controls.Add(_landscapeRadioButton);
        cropGroup.Controls.Add(_newFreeCropButton);
        cropGroup.Controls.Add(_undoButton);
        cropGroup.Controls.Add(_redoButton);
        cropGroup.Controls.Add(_resetCropButton);
        cropGroup.Controls.Add(_cropInfoLabel);

        cropSaveLayout.Controls.Add(cropGroup);

        // ========================================================
        // PREGLED - ODMAH UZ IZREZ
        // ========================================================

        GroupBox viewGroup = CreateGroup(
            "Pregled",
            354,
            67);
        viewGroup.Margin = new Padding(0, 0, 0, 6);

        _fitButton = CreateButton(
            "Prilagodi prikazu",
            14,
            24,
            158,
            29);

        _zoom100Button = CreateButton(
            "100 %",
            182,
            24,
            158,
            29);

        viewGroup.Controls.Add(_fitButton);
        viewGroup.Controls.Add(_zoom100Button);
        cropSaveLayout.Controls.Add(viewGroup);

        // ========================================================
        // SPREMANJE - ODMAH NAKON IZREZA, BEZ WATERMARKA IZMEĐU
        // ========================================================

        GroupBox exportGroup = CreateGroup(
            "2. Spremanje izreza",
            354,
            211);
        exportGroup.Margin = Padding.Empty;

        Label suffixLabel = CreateLabel(
            "Vrsta izreza / predloženi naziv:",
            14,
            24,
            326,
            18);

        _nameSuffixComboBox = new ComboBox
        {
            Left = 14,
            Top = 44,
            Width = 326,
            DropDownStyle = ComboBoxStyle.DropDownList
        };

        _nameSuffixComboBox.Items.AddRange(
            new object[]
            {
                "L",
                "R",
                "DODATAK",
                "bez sufiksa"
            });
        _nameSuffixComboBox.SelectedIndex = 0;

        Label profileLabel = CreateLabel(
            "Profil kvalitete:",
            14,
            77,
            326,
            18);

        _exportProfileComboBox = new ComboBox
        {
            Left = 14,
            Top = 97,
            Width = 326,
            DropDownStyle = ComboBoxStyle.DropDownList
        };

        _exportProfileComboBox.Items.AddRange(
            new object[]
            {
                "Arhivski",
                "Standardni",
                "Kompaktni"
            });
        _exportProfileComboBox.SelectedIndex = 0;

        _exportProfileInfoLabel = new Label
        {
            Left = 14,
            Top = 129,
            Width = 326,
            Height = 34
        };

        _saveAsButton = CreateButton(
            "Spremi izrez kao... (Ctrl+S)",
            14,
            166,
            326,
            34);

        exportGroup.Controls.Add(suffixLabel);
        exportGroup.Controls.Add(_nameSuffixComboBox);
        exportGroup.Controls.Add(profileLabel);
        exportGroup.Controls.Add(_exportProfileComboBox);
        exportGroup.Controls.Add(_exportProfileInfoLabel);
        exportGroup.Controls.Add(_saveAsButton);

        cropSaveLayout.Controls.Add(exportGroup);

        // ========================================================
        // TAB 2 - WATERMARK ODVOJEN OD GLAVNOG CROP WORKFLOWA
        // ========================================================

        GroupBox watermarkGroup = CreateGroup(
            "Vodeni žig",
            354,
            205);
        watermarkGroup.Left = 6;
        watermarkGroup.Top = 6;

        Label opacityLabel = CreateLabel(
            "Opacity (%):",
            14,
            28,
            135,
            20);

        _opacityInput = new TextBox
        {
            Text = "15",
            Left = 168,
            Top = 25,
            Width = 72
        };

        Label watermarkScaleLabel = CreateLabel(
            "Veličina (%):",
            14,
            63,
            135,
            20);

        _watermarkScaleInput = new TextBox
        {
            Text = "50",
            Left = 168,
            Top = 60,
            Width = 72
        };

        _placeWatermarkButton = CreateButton(
            "Postavi vodeni žig (F2)",
            14,
            101,
            326,
            34);

        _clearWatermarkButton = CreateButton(
            "Ukloni vodeni žig (F3)",
            14,
            143,
            326,
            34);

        watermarkGroup.Controls.Add(opacityLabel);
        watermarkGroup.Controls.Add(_opacityInput);
        watermarkGroup.Controls.Add(watermarkScaleLabel);
        watermarkGroup.Controls.Add(_watermarkScaleInput);
        watermarkGroup.Controls.Add(_placeWatermarkButton);
        watermarkGroup.Controls.Add(_clearWatermarkButton);
        watermarkTab.Controls.Add(watermarkGroup);

        var watermarkHelpLabel = new Label
        {
            Left = 14,
            Top = 225,
            Width = 336,
            Height = 75,
            Text =
                "Vodeni žig je dodatna opcija. Glavni workflow je: odaberi izrez → odaberi L/R/DODATAK → spremi."
        };
        watermarkTab.Controls.Add(watermarkHelpLabel);

        // ========================================================
        // TAB 3 - POPIS FOLDERA; VIŠE NIJE PRAZNA BIJELA RUPA
        // ========================================================

        var folderHelpLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 38,
            Text = "Datoteke iz otvorenog foldera. Dvoklik otvara odabranu datoteku.",
            Padding = new Padding(4, 4, 4, 0)
        };

        _folderListBox = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            HorizontalScrollbar = true
        };

        filesTab.Controls.Add(_folderListBox);
        filesTab.Controls.Add(folderHelpLabel);

        // ========================================================
        // STATUS
        // ========================================================

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Padding = new Padding(6, 5, 6, 3),
            TextAlign = ContentAlignment.MiddleLeft,
            Text =
                "Otvori datoteku ili folder. PDF i veliki TIFF prikazuju se iz izvora prema potrebi."
        };

        sideLayout.Controls.Add(_statusLabel, 0, 2);

        LoadWatermark();
        WireEvents(sidePanel);
        EnableEditorControls(false);
        UpdateExportProfileInfo();
        UpdateNavigationControls();
    }

    // ============================================================
    // UI HELPERS
    // ============================================================

    private static GroupBox CreateGroup(
        string text,
        int width,
        int height)
    {
        return new GroupBox
        {
            Text = text,
            Width = width,
            Height = height,
            Margin = new Padding(3, 3, 3, 8)
        };
    }

    private static Button CreateButton(
        string text,
        int left,
        int top,
        int width,
        int height)
    {
        return new Button
        {
            Text = text,
            Left = left,
            Top = top,
            Width = width,
            Height = height
        };
    }

    private static Label CreateLabel(
        string text,
        int left,
        int top,
        int width,
        int height)
    {
        return new Label
        {
            Text = text,
            Left = left,
            Top = top,
            Width = width,
            Height = height
        };
    }

    private void WireEvents(Control sidePanel)
    {
        _openFileButton.Click += OpenFileButton_Click;
        _openFolderButton.Click += OpenFolderButton_Click;
        _previousFileButton.Click += (_, _) => NavigateFileRelative(-1);
        _nextFileButton.Click += (_, _) => NavigateFileRelative(1);
        _previousPageButton.Click += (_, _) => NavigatePageRelative(-1);
        _nextPageButton.Click += (_, _) => NavigatePageRelative(1);
        _folderListBox.DoubleClick += FolderListBox_DoubleClick;

        _paperFormatComboBox.SelectedIndexChanged += CropSettingsChanged;
        _portraitRadioButton.CheckedChanged += CropSettingsChanged;
        _landscapeRadioButton.CheckedChanged += CropSettingsChanged;
        _newFreeCropButton.Click += (_, _) => _canvas.BeginFreeCropSelection();
        _undoButton.Click += (_, _) => UndoCrop();
        _redoButton.Click += (_, _) => RedoCrop();
        _resetCropButton.Click += (_, _) => ResetCrop();

        _fitButton.Click += (_, _) => _canvas.FitToView();
        _zoom100Button.Click += (_, _) => _canvas.SetZoom100();

        _opacityInput.TextChanged += OpacityInput_TextChanged;
        _watermarkScaleInput.TextChanged += WatermarkScaleInput_TextChanged;
        _placeWatermarkButton.Click += (_, _) => StartWatermarkPlacement();
        _clearWatermarkButton.Click += (_, _) => RemoveWatermark();

        _exportProfileComboBox.SelectedIndexChanged += (_, _) => UpdateExportProfileInfo();
        _saveAsButton.Click += SaveAsButton_Click;

        _canvas.CropChanged += (_, _) => UpdateCropInfo();
        _canvas.CropCommitted += Canvas_CropCommitted;
        _canvas.WatermarkChanged += (_, _) => UpdateWatermarkStatus();

        KeyDown += EditorForm_KeyDown;

        DragEnter += EditorForm_DragEnter;
        DragDrop += EditorForm_DragDrop;
        _canvas.DragEnter += EditorForm_DragEnter;
        _canvas.DragDrop += EditorForm_DragDrop;
        sidePanel.DragEnter += EditorForm_DragEnter;
        sidePanel.DragDrop += EditorForm_DragDrop;
    }

    // ============================================================
    // WATERMARK RESOURCE
    // ============================================================

    private void LoadWatermark()
    {
        using Stream stream = EmbeddedResourceHelper.GetWatermarkStream();
        using Image image = Image.FromStream(stream);

        _watermarkImage = new Bitmap(image);
        _canvas.SetWatermarkImage(_watermarkImage);
    }

    // ============================================================
    // OPEN FILE / FOLDER
    // ============================================================

    private void OpenFileButton_Click(object? sender, EventArgs e)
    {
        if (DocumentChangeBlocked())
            return;

        using var dialog = new OpenFileDialog
        {
            Title = "Odaberi dokument / kartu / sken",
            Filter = EditorDocumentFactory.OpenFileDialogFilter
        };

        if (dialog.ShowDialog() != DialogResult.OK || DocumentChangeBlocked())
            return;

        _folderFiles.Clear();
        _folderIndex = -1;
        _processedPages.Clear();
        RefreshFolderList();

        OpenDocument(dialog.FileName, 0);
    }

    private void OpenFolderButton_Click(object? sender, EventArgs e)
    {
        if (DocumentChangeBlocked())
            return;

        using var dialog = new FolderBrowserDialog
        {
            Description =
                "Odaberi folder s PDF/TIFF/JPG/PNG/BMP/GIF/WebP datotekama"
        };

        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        OpenFolder(dialog.SelectedPath);
    }

    private void OpenFolder(string folderPath)
    {
        if (DocumentChangeBlocked())
            return;

        string[] files = Directory
            .EnumerateFiles(
                folderPath,
                "*.*",
                SearchOption.TopDirectoryOnly)
            .Where(EditorDocumentFactory.IsSupportedFile)
            .OrderBy(path => path, NaturalFileNameComparer.Instance)
            .ToArray();

        if (files.Length == 0)
        {
            MessageBox.Show(
                "U odabranom folderu nema podržanih datoteka.",
                "Prazan folder",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        _folderFiles.Clear();
        _folderFiles.AddRange(files);
        _processedPages.Clear();
        _folderIndex = 0;

        RefreshFolderList();
        OpenDocument(_folderFiles[0], 0);
    }

    private bool DocumentChangeBlocked()
    {
        if (!IsEditorAlive)
            return true;

        if (!_isExporting)
            return false;

        _statusLabel.Text = ExportInProgressMessage;
        return true;
    }

    internal void OpenDocument(
        string filePath,
        int initialPageIndex,
        Func<string, IEditorDocumentSource>? openDocument = null)
    {
        if (DocumentChangeBlocked())
            return;

        IEditorDocumentSource? newDocument = null;
        IRasterImageSource? newSource = null;

        try
        {
            Cursor = Cursors.WaitCursor;
            _statusLabel.Text = "Otvaram dokument...";

            newDocument = openDocument is null
                ? EditorDocumentFactory.Open(filePath)
                : openDocument(filePath);

            int pageIndex = Math.Clamp(
                initialPageIndex,
                0,
                newDocument.PageCount - 1);

            newSource = newDocument.OpenPage(pageIndex);

            IRasterImageSource? oldSource = _source;
            IEditorDocumentSource? oldDocument = _document;

            _document = newDocument;
            newDocument = null;

            _source = newSource;
            newSource = null;

            _sourcePath = filePath;
            _pageIndex = pageIndex;

            _canvas.SetSource(_source);

            oldSource?.Dispose();
            oldDocument?.Dispose();

            SyncFolderIndex(filePath);
            EnableEditorControls(true);
            ApplyCropSettings(resetHistory: true);
            _canvas.FitToView();

            UpdateDocumentInfo();
            UpdateNavigationControls();

            _statusLabel.Text =
                _document.FormatDescription == "PDF"
                    ? "PDF je otvoren. Zoom ponovno renderira tekst i vektore iz PDF-a prema potrebi."
                    : _source.DpiWasAssumed
                        ? "Datoteka je otvorena. DPI nije pronađen pa se za A-formate koristi 300 DPI."
                        : "Datoteka je otvorena. Zoom učitava detalje iz izvora prema potrebi.";
        }
        catch (Exception ex)
        {
            newSource?.Dispose();
            newDocument?.Dispose();

            MessageBox.Show(
                $"Datoteku nije moguće otvoriti:\n\n{ex.Message}",
                "Greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            _statusLabel.Text = "Otvaranje nije uspjelo.";
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void OpenCurrentPage(int pageIndex)
    {
        if (DocumentChangeBlocked() || _document is null)
            return;

        pageIndex = Math.Clamp(pageIndex, 0, _document.PageCount - 1);

        if (pageIndex == _pageIndex && _source is not null)
            return;

        IRasterImageSource? newSource = null;

        try
        {
            Cursor = Cursors.WaitCursor;
            _statusLabel.Text = $"Otvaram stranicu {pageIndex + 1}...";

            newSource = _document.OpenPage(pageIndex);

            IRasterImageSource? oldSource = _source;
            _source = newSource;
            newSource = null;
            _pageIndex = pageIndex;

            _canvas.SetSource(_source);
            oldSource?.Dispose();

            ApplyCropSettings(resetHistory: true);
            _canvas.FitToView();
            UpdateDocumentInfo();
            UpdateNavigationControls();

            _statusLabel.Text =
                $"Stranica {_pageIndex + 1} / {_document.PageCount} je otvorena.";
        }
        catch (Exception ex)
        {
            newSource?.Dispose();

            MessageBox.Show(
                $"Stranicu nije moguće otvoriti:\n\n{ex.Message}",
                "Greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void NavigateFileRelative(int delta)
    {
        if (DocumentChangeBlocked() || _folderFiles.Count == 0)
            return;

        int next = Math.Clamp(
            _folderIndex + delta,
            0,
            _folderFiles.Count - 1);

        if (next == _folderIndex)
            return;

        _folderIndex = next;
        OpenDocument(_folderFiles[next], 0);
    }

    private void NavigatePageRelative(int delta)
    {
        if (DocumentChangeBlocked() || _document is null)
            return;

        int next = Math.Clamp(
            _pageIndex + delta,
            0,
            _document.PageCount - 1);

        if (next == _pageIndex)
            return;

        OpenCurrentPage(next);
    }

    private void FolderListBox_DoubleClick(object? sender, EventArgs e)
    {
        if (DocumentChangeBlocked())
            return;

        int index = _folderListBox.SelectedIndex;

        if (index < 0 || index >= _folderFiles.Count)
            return;

        _folderIndex = index;
        OpenDocument(_folderFiles[index], 0);
    }

    private void SyncFolderIndex(string filePath)
    {
        if (_folderFiles.Count == 0)
            return;

        int index = _folderFiles.FindIndex(
            path => string.Equals(
                Path.GetFullPath(path),
                Path.GetFullPath(filePath),
                StringComparison.OrdinalIgnoreCase));

        if (index >= 0)
        {
            _folderIndex = index;
            RefreshFolderList();
        }
    }

    private void RefreshFolderList()
    {
        _folderListBox.BeginUpdate();

        try
        {
            _folderListBox.Items.Clear();
            if (!IsEditorAlive)
                return;

            for (int i = 0; i < _folderFiles.Count; i++)
            {
                string path = _folderFiles[i];
                bool hasProcessedPage = HasAnyProcessedPage(path);
                string prefix = hasProcessedPage ? "✓ " : "  ";

                _folderListBox.Items.Add(
                    $"{prefix}{i + 1:000}  {Path.GetFileName(path)}");
            }

            if (_folderIndex >= 0
                && _folderIndex < _folderListBox.Items.Count)
            {
                _folderListBox.SelectedIndex = _folderIndex;
            }
        }
        finally
        {
            if (IsEditorAlive)
                _folderListBox.EndUpdate();
        }

        if (IsEditorAlive)
            UpdateNavigationControls();
    }

    private bool HasAnyProcessedPage(string filePath)
    {
        string prefix = Path.GetFullPath(filePath) + "\u001F";
        return _processedPages.Any(key =>
            key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateNavigationControls()
    {
        bool hasFolder =
            _folderFiles.Count > 0
            && _folderIndex >= 0;

        _previousFileButton.Enabled =
            hasFolder && _folderIndex > 0;

        _nextFileButton.Enabled =
            hasFolder && _folderIndex < _folderFiles.Count - 1;

        _fileNavigationLabel.Text =
            hasFolder
                ? $"Datoteka: {_folderIndex + 1} / {_folderFiles.Count}"
                : _sourcePath is not null
                    ? "Pojedinačno otvorena datoteka"
                    : "";

        bool hasDocument = _document is not null;

        _previousPageButton.Enabled =
            hasDocument && _pageIndex > 0;

        _nextPageButton.Enabled =
            hasDocument
            && _pageIndex < _document!.PageCount - 1;

        _pageNavigationLabel.Text =
            hasDocument
                ? $"Stranica: {_pageIndex + 1} / {_document!.PageCount}" +
                  (IsCurrentPageProcessed() ? "   ✓ obrađena" : "")
                : "";
    }

    private void UpdateDocumentInfo()
    {
        if (_source is null || _document is null || _sourcePath is null)
        {
            _documentInfoLabel.Text = "Nije otvorena datoteka.";
            return;
        }

        _documentInfoLabel.Text =
            $"{Path.GetFileName(_sourcePath)}\n" +
            $"{_document.FormatDescription} • {_source.Width} × {_source.Height} px\n" +
            _source.DpiInfo;
    }

    // ============================================================
    // DRAG & DROP
    // ============================================================

    private void EditorForm_DragEnter(object? sender, DragEventArgs e)
    {
        if (!IsEditorAlive || _isExporting || e.Data?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            e.Effect = DragDropEffects.None;
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files
            || files.Length == 0)
        {
            e.Effect = DragDropEffects.None;
            return;
        }

        string path = files[0];

        e.Effect =
            Directory.Exists(path)
            || EditorDocumentFactory.IsSupportedFile(path)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
    }

    private void EditorForm_DragDrop(object? sender, DragEventArgs e)
    {
        if (DocumentChangeBlocked())
            return;

        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files
            || files.Length == 0)
        {
            return;
        }

        string path = files[0];

        if (Directory.Exists(path))
        {
            OpenFolder(path);
            return;
        }

        if (!EditorDocumentFactory.IsSupportedFile(path))
        {
            MessageBox.Show(
                "Podržani su PDF, TIFF, JPG/JPEG/JFIF, PNG, BMP, GIF i WebP.",
                "Nepodržana datoteka",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _folderFiles.Clear();
        _folderIndex = -1;
        _processedPages.Clear();
        RefreshFolderList();
        OpenDocument(path, 0);
    }

    // ============================================================
    // CROP
    // ============================================================

    private void CropSettingsChanged(object? sender, EventArgs e)
    {
        if (_source is null)
            return;

        ApplyCropSettings(resetHistory: true);
    }

    private void ApplyCropSettings(bool resetHistory)
    {
        if (_source is null)
            return;

        PaperFormat format = GetSelectedPaperFormat();

        bool fixedPaper =
            format is PaperFormat.A4
                or PaperFormat.A3
                or PaperFormat.A2
                or PaperFormat.A1;

        bool freeCrop = format == PaperFormat.Free;

        _portraitRadioButton.Enabled = fixedPaper;
        _landscapeRadioButton.Enabled = fixedPaper;
        _newFreeCropButton.Enabled = freeCrop;

        _canvas.SetFreeCropEnabled(freeCrop);

        if (format == PaperFormat.FullImage)
        {
            _canvas.SetFullImageCrop();
        }
        else if (fixedPaper)
        {
            Size cropSize = _editorService.GetCropPixelSize(
                format,
                GetSelectedOrientation(),
                _source.DpiX,
                _source.DpiY);

            _canvas.SetFixedCropSize(cropSize);
            _canvas.CenterCropOnImage();
        }
        else if (freeCrop && resetHistory)
        {
            _canvas.SetFullImageCrop();
        }

        if (resetHistory)
            _cropHistory.Reset(_canvas.CropRectangle);

        UpdateCropInfo();
        UpdateCropHistoryButtons();
    }

    private void Canvas_CropCommitted(object? sender, EventArgs e)
    {
        _cropHistory.Push(_canvas.CropRectangle);
        UpdateCropHistoryButtons();
    }

    private void UndoCrop()
    {
        if (_cropHistory.TryUndo(out Rectangle rectangle))
        {
            _canvas.SetCropRectangle(rectangle);
            UpdateCropHistoryButtons();
        }
    }

    private void RedoCrop()
    {
        if (_cropHistory.TryRedo(out Rectangle rectangle))
        {
            _canvas.SetCropRectangle(rectangle);
            UpdateCropHistoryButtons();
        }
    }

    private void ResetCrop()
    {
        ApplyCropSettings(resetHistory: true);
    }

    private void UpdateCropHistoryButtons()
    {
        bool enabled = _source is not null;
        _undoButton.Enabled = enabled && _cropHistory.CanUndo;
        _redoButton.Enabled = enabled && _cropHistory.CanRedo;
        _resetCropButton.Enabled = enabled;
    }

    private void UpdateCropInfo()
    {
        if (_source is null)
        {
            _cropInfoLabel.Text = "";
            return;
        }

        Rectangle crop = _canvas.CropRectangle;

        double widthCm = crop.Width / _source.DpiX * 2.54;
        double heightCm = crop.Height / _source.DpiY * 2.54;

        _cropInfoLabel.Text =
            $"Izrez: {crop.Width} × {crop.Height} px  •  X={crop.X}, Y={crop.Y}\n" +
            $"Fizički: {widthCm:0.00} × {heightCm:0.00} cm\n" +
            "Izvan izvora = bijela površina.";
    }

    // ============================================================
    // WATERMARK
    // ============================================================

    private void OpacityInput_TextChanged(object? sender, EventArgs e)
    {
        if (int.TryParse(_opacityInput.Text.Trim(), out int value)
            && value >= 1 && value <= 100)
        {
            _canvas.SetWatermarkOpacity(value / 100f);
        }
    }

    private void WatermarkScaleInput_TextChanged(object? sender, EventArgs e)
    {
        if (int.TryParse(_watermarkScaleInput.Text.Trim(), out int value)
            && value >= 1 && value <= 200)
        {
            _canvas.SetWatermarkScale(value / 100f);
        }
    }

    private bool TryGetOpacity(out float opacity)
    {
        opacity = 0.15f;

        if (!int.TryParse(_opacityInput.Text.Trim(), out int value)
            || value < 1 || value > 100)
        {
            MessageBox.Show(
                "Opacity mora biti cijeli broj između 1 i 100.",
                "Neispravan opacity",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        opacity = value / 100f;
        return true;
    }

    private bool TryGetWatermarkScale(out float scale)
    {
        scale = 1f;

        if (!int.TryParse(_watermarkScaleInput.Text.Trim(), out int value)
            || value < 1 || value > 200)
        {
            MessageBox.Show(
                "Veličina vodenog žiga mora biti između 1 i 200%.",
                "Neispravna veličina",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        scale = value / 100f;
        return true;
    }

    private void StartWatermarkPlacement()
    {
        if (_source is null)
            return;

        if (!TryGetOpacity(out float opacity)
            || !TryGetWatermarkScale(out float scale))
        {
            return;
        }

        _canvas.SetWatermarkOpacity(opacity);
        _canvas.SetWatermarkScale(scale);
        _canvas.BeginWatermarkPlacement();
        _statusLabel.Text = "Klikni na željeno mjesto unutar izreza.";
    }

    private void RemoveWatermark()
    {
        _canvas.ClearWatermark();
        _statusLabel.Text = "Vodeni žig je uklonjen.";
    }

    private void UpdateWatermarkStatus()
    {
        _statusLabel.Text =
            _canvas.WatermarkCenter is null
                ? "Vodeni žig nije postavljen."
                : "Vodeni žig je postavljen.";
    }

    // ============================================================
    // SAVE / EXPORT
    // ============================================================

    private async void SaveAsButton_Click(object? sender, EventArgs e)
    {
        await SaveAsAsync(ShowSaveAsDialog, (message, title, icon) =>
            MessageBox.Show(this, message, title, MessageBoxButtons.OK, icon));
    }

    internal async Task SaveAsAsync(
        Func<string, (string? OutputPath, bool OverwritePdf)> selectDestination,
        Action<string, string, MessageBoxIcon> notify)
    {
        if (!IsEditorAlive
            || _isExporting
            || _source is null
            || _sourcePath is null
            || _watermarkImage is null)
        {
            return;
        }

        _isExporting = true;
        try
        {
            string? outputPath;
            try
            {
                _saveAsButton.Enabled = false;
                if (!IsEditorAlive)
                    return;

                _folderListBox.Enabled = false;
                if (!IsEditorAlive)
                    return;

                Rectangle crop = _canvas.CropRectangle;
                if (crop.Width <= 0 || crop.Height <= 0)
                {
                    notify("Izrez nije valjan.", "Nema izreza", MessageBoxIcon.Warning);
                    return;
                }

                float opacity = 0.15f;
                float watermarkScale = 1f;
                if (_canvas.WatermarkCenter is not null
                    && (!TryGetOpacity(out opacity) || !TryGetWatermarkScale(out watermarkScale)))
                {
                    return;
                }

                bool overwritePdf;
                (outputPath, overwritePdf) = selectDestination(_sourcePath!);
                if (outputPath is null || !IsEditorAlive)
                    return;

                ExportProfile profile = GetSelectedExportProfile();
                PointF? watermarkCenter = _canvas.WatermarkCenter;
                _statusLabel.Text = "Spremam izrez iz originalne rezolucije...";

                // Control events during preparation can dispose the form before a worker exists.
                if (!IsEditorAlive)
                    return;

                IRasterImageSource source = _source!;
                Bitmap watermarkCopy = new(_watermarkImage!);
                try
                {
                    _exportWorker = Task.Run(() =>
                    {
                        using (watermarkCopy)
                        {
                            _cropExportService.SaveCrop(
                                source, crop, outputPath, profile, watermarkCenter, watermarkCopy,
                                opacity, watermarkScale, overwritePdf: overwritePdf);
                        }
                    });
                }
                catch
                {
                    watermarkCopy.Dispose();
                    throw;
                }

                await _exportWorker;
            }
            catch (Exception ex)
            {
                if (IsEditorAlive)
                    _statusLabel.Text = "Spremanje nije uspjelo.";
                if (IsEditorAlive)
                    notify($"Izrez nije moguće spremiti:\n\n{ex.Message}", "Greška", MessageBoxIcon.Error);
                return;
            }

            if (!IsEditorAlive)
                return;

            MarkCurrentPageAsProcessed();
            if (IsEditorAlive)
                _statusLabel.Text = $"Spremljeno: {Path.GetFileName(outputPath)}";
            if (IsEditorAlive)
                notify($"Datoteka je spremljena:\n\n{outputPath}", "Gotovo", MessageBoxIcon.Information);
        }
        finally
        {
            _exportWorker = null;
            try
            {
                if (IsEditorAlive)
                    _folderListBox.Enabled = true;
                if (IsEditorAlive)
                    _saveAsButton.Enabled = _source is not null;
            }
            finally
            {
                _isExporting = false;
            }
        }
    }

    private (string? OutputPath, bool OverwritePdf) ShowSaveAsDialog(string sourcePath)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Spremi izrez kao",
            Filter =
                "PDF (*.pdf)|*.pdf|" +
                "TIFF (*.tif)|*.tif|" +
                "TIFF (*.tiff)|*.tiff|" +
                "PNG (*.png)|*.png|" +
                "JPG (*.jpg)|*.jpg|" +
                "JPEG (*.jpeg)|*.jpeg",
            FilterIndex = 1,
            FileName = BuildSuggestedBaseName(),
            InitialDirectory = Path.GetDirectoryName(sourcePath),
            AddExtension = true,
            OverwritePrompt = false
        };

        string? outputPath = null;
        bool overwritePdf = false;
        dialog.FileOk += (_, args) =>
        {
            outputPath = null;
            overwritePdf = false;
            if (!IsEditorAlive)
            {
                args.Cancel = true;
                return;
            }

            bool originalBlocked;
            (outputPath, overwritePdf, originalBlocked) = SelectExportDestination(
                dialog.FileName,
                dialog.FilterIndex,
                sourcePath,
                finalPath => MessageBox.Show(this,
                    $"Datoteka već postoji:\n\n{finalPath}\n\nŽeliš li je prepisati?",
                    "Potvrda prepisivanja",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes);

            if (originalBlocked && IsEditorAlive)
            {
                MessageBox.Show(this,
                    "Originalna datoteka se ne smije prepisati. Odaberi drugi naziv.",
                    "Originalna datoteka",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            if (outputPath is null || !IsEditorAlive)
                args.Cancel = true;
        };

        return dialog.ShowDialog(this) == DialogResult.OK
            ? (outputPath, overwritePdf)
            : (null, false);
    }

    private void MarkCurrentPageAsProcessed()
    {
        if (_sourcePath is null)
            return;

        _processedPages.Add(BuildPageKey(_sourcePath, _pageIndex));
        RefreshFolderList();
    }

    private bool IsCurrentPageProcessed()
    {
        if (_sourcePath is null)
            return false;

        return _processedPages.Contains(
            BuildPageKey(_sourcePath, _pageIndex));
    }

    private static string BuildPageKey(string filePath, int pageIndex)
    {
        return Path.GetFullPath(filePath)
               + "\u001F"
               + pageIndex.ToString();
    }

    private string BuildSuggestedBaseName()
    {
        string baseName = Path.GetFileNameWithoutExtension(_sourcePath!);

        if (baseName.EndsWith("_IGNORED", StringComparison.OrdinalIgnoreCase))
            baseName = baseName[..^"_IGNORED".Length];

        // Kod višestraničnog dokumenta broj stranice ide NA POČETAK.
        // Primjer: 12. stranica iz "82 - MKR Donji Humac (1855-1905).pdf"
        // postaje "012_82 - MKR Donji Humac (1855-1905)_L.pdf".
        if (_document is { PageCount: > 1 })
            baseName = $"{_pageIndex + 1:D3}_{baseName}";

        string selection =
            _nameSuffixComboBox.SelectedItem?.ToString()
            ?? "L";

        return selection switch
        {
            "L" => $"{baseName}_L",
            "R" => $"{baseName}_R",
            "DODATAK" => $"{baseName}_DODATAK",
            "bez sufiksa" => baseName,
            _ => baseName
        };
    }

    internal static (string? OutputPath, bool OverwritePdf, bool OriginalBlocked) SelectExportDestination(
        string fileName,
        int filterIndex,
        string? sourcePath,
        Func<string, bool> confirmOverwrite)
    {
        string selectedExtension = GetExtensionForFilterIndex(filterIndex);
        string finalPath = Path.ChangeExtension(fileName, selectedExtension);
        if (IsOriginalPath(finalPath, sourcePath))
            return (null, false, true);

        if (!File.Exists(finalPath))
            return (finalPath, false, false);

        if (!confirmOverwrite(finalPath))
            return (null, false, false);

        return (finalPath, selectedExtension == ".pdf", false);
    }

    private static string GetExtensionForFilterIndex(int filterIndex)
    {
        return filterIndex switch
        {
            1 => ".pdf",
            2 => ".tif",
            3 => ".tiff",
            4 => ".png",
            5 => ".jpg",
            6 => ".jpeg",
            _ => ".pdf"
        };
    }

    private static bool IsOriginalPath(string path, string? sourcePath)
    {
        if (sourcePath is null)
            return false;

        return string.Equals(
            Path.GetFullPath(path),
            Path.GetFullPath(sourcePath),
            StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateExportProfileInfo()
    {
        _exportProfileInfoLabel.Text =
            GetSelectedExportProfile() switch
            {
                ExportProfile.Archive =>
                    "Arhivski: bez downsamplea. TIFF/PNG lossless; PDF ugrađuje lossless PNG; JPEG quality 95.",
                ExportProfile.Standard =>
                    "Standardni: najviše 300 DPI; JPEG/PDF quality 90.",
                ExportProfile.Compact =>
                    "Kompaktni: najviše 200 DPI; JPEG/PDF quality 75.",
                _ => ""
            };
    }

    // ============================================================
    // FORMAT HELPERS
    // ============================================================

    private PaperFormat GetSelectedPaperFormat()
    {
        return _paperFormatComboBox.SelectedItem?.ToString() switch
        {
            "A4" => PaperFormat.A4,
            "A3" => PaperFormat.A3,
            "A2" => PaperFormat.A2,
            "A1" => PaperFormat.A1,
            "Cijela slika" => PaperFormat.FullImage,
            "Slobodni izrez" => PaperFormat.Free,
            _ => PaperFormat.A4
        };
    }

    private PaperOrientation GetSelectedOrientation()
    {
        return _landscapeRadioButton.Checked
            ? PaperOrientation.Landscape
            : PaperOrientation.Portrait;
    }

    private ExportProfile GetSelectedExportProfile()
    {
        return _exportProfileComboBox.SelectedItem?.ToString() switch
        {
            "Standardni" => ExportProfile.Standard,
            "Kompaktni" => ExportProfile.Compact,
            _ => ExportProfile.Archive
        };
    }

    // ============================================================
    // KEYBOARD
    // ============================================================

    private void EditorForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.Z)
        {
            UndoCrop();
            e.SuppressKeyPress = true;
            return;
        }

        if (e.Control && e.KeyCode == Keys.Y)
        {
            RedoCrop();
            e.SuppressKeyPress = true;
            return;
        }

        if (e.Control && e.KeyCode == Keys.S)
        {
            if (_saveAsButton.Enabled)
                _saveAsButton.PerformClick();

            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.N
            && GetSelectedPaperFormat() == PaperFormat.Free)
        {
            _canvas.BeginFreeCropSelection();
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.PageUp)
        {
            NavigatePageRelative(-1);
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.PageDown)
        {
            NavigatePageRelative(1);
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.F2)
        {
            StartWatermarkPlacement();
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.F3)
        {
            RemoveWatermark();
            e.SuppressKeyPress = true;
        }
    }

    // ============================================================
    // ENABLE / DISPOSE
    // ============================================================

    private void EnableEditorControls(bool enabled)
    {
        _paperFormatComboBox.Enabled = enabled;
        _fitButton.Enabled = enabled;
        _zoom100Button.Enabled = enabled;
        _opacityInput.Enabled = enabled;
        _watermarkScaleInput.Enabled = enabled;
        _placeWatermarkButton.Enabled = enabled;
        _clearWatermarkButton.Enabled = enabled;
        _exportProfileComboBox.Enabled = enabled;
        _nameSuffixComboBox.Enabled = enabled;
        _saveAsButton.Enabled = enabled;

        bool fixedPaper =
            enabled
            && GetSelectedPaperFormat()
                is PaperFormat.A4
                    or PaperFormat.A3
                    or PaperFormat.A2
                    or PaperFormat.A1;

        _portraitRadioButton.Enabled = fixedPaper;
        _landscapeRadioButton.Enabled = fixedPaper;

        _newFreeCropButton.Enabled =
            enabled
            && GetSelectedPaperFormat() == PaperFormat.Free;

        UpdateCropHistoryButtons();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (_isExporting && IsEditorAlive)
        {
            e.Cancel = true;
            _statusLabel.Text = ExportInProgressMessage;
        }
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing && !_disposeStarted)
            {
                _disposeStarted = true;
                IRasterImageSource? source = _source;
                IEditorDocumentSource? document = _document;
                Bitmap? watermark = _watermarkImage;
                _source = null;
                _document = null;
                _watermarkImage = null;

                try
                {
                    _canvas.ClearSource();
                }
                finally
                {
                    try
                    {
                        if (_exportWorker is { IsCompleted: false } worker)
                            _ = DisposeAfterExportAsync(worker, source, document);
                        else
                        {
                            // A finished worker's UI continuation might still be queued.
                            if (_exportWorker is { IsFaulted: true } failedWorker)
                                _ = failedWorker.Exception;

                            DisposeSourceAndDocument(source, document);
                        }
                    }
                    finally
                    {
                        watermark?.Dispose();
                    }
                }
            }
        }
        finally
        {
            base.Dispose(disposing);
        }
    }

    private static async Task DisposeAfterExportAsync(
        Task worker, IRasterImageSource? source, IEditorDocumentSource? document)
    {
        // The form's message loop can already be gone when the worker settles.
        await worker.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            DisposeSourceAndDocument(source, document);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"Unable to dispose Editor export resources: {ex}");
        }
    }

    private static void DisposeSourceAndDocument(IRasterImageSource? source, IEditorDocumentSource? document)
    {
        try
        {
            source?.Dispose();
        }
        finally
        {
            document?.Dispose();
        }
    }
}
