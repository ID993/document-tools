using WatermarkApp.Services;

namespace WatermarkApp;

public class JpegToPdfForm : Form
{
    private readonly JpegToPdfService _service = new();

    private readonly TextBox _inputFolderInput;
    private readonly TextBox _outputFolderInput;

    private readonly Button _browseInputButton;
    private readonly Button _browseOutputButton;
    private readonly Button _convertButton;

    private readonly ProgressBar _progressBar;
    private readonly Label _statusLabel;
    private readonly TextBox _resultOutput;

    private bool _isProcessing;

    public JpegToPdfForm()
    {
        Text = "JPEG u PDF";

        ClientSize = new Size(600, 400);

        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;

        MaximizeBox = false;
        MinimizeBox = false;

        var inputFolderLabel = new Label
        {
            Text = "Ulazni folder (odaberi ili povuci folder)",
            AutoSize = true,
            Left = 20,
            Top = 20
        };

        _inputFolderInput = new TextBox
        {
            Left = 20,
            Top = 45,
            Width = 440,
            ReadOnly = true
        };

        _browseInputButton = new Button
        {
            Text = "Odaberi...",
            Left = 475,
            Top = 43,
            Width = 105,
            Height = 28
        };

        var outputFolderLabel = new Label
        {
            Text = "Izlazni folder (PDF)",
            AutoSize = true,
            Left = 20,
            Top = 85
        };

        _outputFolderInput = new TextBox
        {
            Left = 20,
            Top = 110,
            Width = 440,
            ReadOnly = true
        };

        _browseOutputButton = new Button
        {
            Text = "Odaberi...",
            Left = 475,
            Top = 108,
            Width = 105,
            Height = 28
        };

        _convertButton = new Button
        {
            Text = "Pretvori u PDF",
            Left = 200,
            Top = 155,
            Width = 200,
            Height = 40
        };

        _progressBar = new ProgressBar
        {
            Left = 20,
            Top = 215,
            Width = 560,
            Height = 22,
            Minimum = 0,
            Maximum = 100
        };

        _statusLabel = new Label
        {
            Text = "Spremno za obradu",
            Left = 20,
            Top = 245,
            Width = 560,
            Height = 25,
            TextAlign = ContentAlignment.MiddleCenter
        };

        _resultOutput = new TextBox
        {
            Left = 20,
            Top = 280,
            Width = 560,
            Height = 100,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };

        Controls.AddRange(new Control[]
        {
            inputFolderLabel,
            _inputFolderInput,
            _browseInputButton,
            outputFolderLabel,
            _outputFolderInput,
            _browseOutputButton,
            _convertButton,
            _progressBar,
            _statusLabel,
            _resultOutput
        });

        _browseInputButton.Click += (_, _) =>
            SelectFolder(_inputFolderInput);

        _browseOutputButton.Click += (_, _) =>
            SelectFolder(_outputFolderInput);

        _convertButton.Click += ConvertButton_Click;

        FormClosing += (_, e) =>
        {
            if (_isProcessing)
            {
                e.Cancel = true;
            }
        };

        AllowDrop = true;

        _inputFolderInput.AllowDrop = true;

        DragEnter += Folder_DragEnter;
        DragDrop += Folder_DragDrop;

        _inputFolderInput.DragEnter += Folder_DragEnter;
        _inputFolderInput.DragDrop += Folder_DragDrop;
    }

    private void Folder_DragEnter(
    object? sender,
    DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;

        if (_isProcessing)
            return;

        if (e.Data?.GetData(DataFormats.FileDrop)
            is string[] paths
            && paths.Length == 1
            && Directory.Exists(paths[0]))
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void Folder_DragDrop(
        object? sender,
        DragEventArgs e)
    {
        if (_isProcessing)
            return;

        if (e.Data?.GetData(DataFormats.FileDrop)
            is string[] paths
            && paths.Length == 1
            && Directory.Exists(paths[0]))
        {
            SetInputFolder(paths[0]);
        }
    }

    private void SetInputFolder(string folderPath)
    {
        _inputFolderInput.Text = folderPath;

        _outputFolderInput.Text =
            Path.Combine(folderPath, "PDF");
    }

    private void SelectFolder(TextBox targetInput)
    {
        using var dialog = new FolderBrowserDialog();

        if (Directory.Exists(targetInput.Text))
        {
            dialog.SelectedPath = targetInput.Text;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (targetInput == _inputFolderInput)
            {
                SetInputFolder(dialog.SelectedPath);
            }
            else
            {
                targetInput.Text = dialog.SelectedPath;
            }
        }
    }

    private async void ConvertButton_Click(
        object? sender,
        EventArgs e)
    {
        string inputFolder = _inputFolderInput.Text;
        string outputFolder = _outputFolderInput.Text;

        if (string.IsNullOrWhiteSpace(inputFolder) ||
            string.IsNullOrWhiteSpace(outputFolder))
        {
            MessageBox.Show(
                this,
                "Odaberi ulazni i izlazni folder.",
                "Nedostaju podaci",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return;
        }

        SetProcessingState(true);

        _progressBar.Value = 0;
        _resultOutput.Clear();
        _statusLabel.Text = "Obrada u tijeku...";

        try
        {
            var progress = new Progress<int>(percentage =>
            {
                _progressBar.Value = percentage;

                _statusLabel.Text =
                    $"Obrada u tijeku... {percentage}%";
            });

            var result = await Task.Run(() =>
                _service.ConvertFolder(
                    inputFolder,
                    outputFolder,
                    progress));

            _progressBar.Value = 100;

            _statusLabel.Text = "Obrada završena — 100%";

            _resultOutput.Text =
                $"Uspješno pretvoreno: {result.Converted}\r\n" +
                $"Preskočeno: {result.Skipped}\r\n" +
                $"Neuspješno: {result.Errors.Count}";

            if (result.Errors.Count > 0)
            {
                _resultOutput.AppendText(
                    "\r\n\r\nGreške:\r\n" +
                    string.Join("\r\n", result.Errors));
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "Obrada prekinuta";

            _resultOutput.Text = ex.Message;
        }
        finally
        {
            SetProcessingState(false);
        }
    }

    private void SetProcessingState(bool isProcessing)
    {
        _isProcessing = isProcessing;

        _browseInputButton.Enabled = !isProcessing;
        _browseOutputButton.Enabled = !isProcessing;
        _convertButton.Enabled = !isProcessing;
    }
}