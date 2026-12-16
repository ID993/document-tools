namespace WatermarkApp;

internal static class StartupWindowPreference
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DocumentTools",
        "start-in-editor.txt");

    public static bool StartInEditor
    {
        get
        {
            try
            {
                return bool.TryParse(File.ReadAllText(PreferencePath), out bool enabled) && enabled;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    public static ToolStripMenuItem CreateSettingsMenu(Form owner)
    {
        var settings = new ToolStripMenuItem("Postavke");
        var startInEditor = new ToolStripMenuItem("Pokreni u uređivaču");
        settings.DropDownItems.Add(startInEditor);
        settings.DropDownOpening += (_, _) => startInEditor.Checked = StartInEditor;

        startInEditor.Click += (_, _) =>
        {
            bool enabled = !startInEditor.Checked;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
                File.WriteAllText(PreferencePath, enabled.ToString());
                startInEditor.Checked = enabled;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(
                    owner,
                    $"Postavku pokretanja nije moguće spremiti.\n\n{ex.Message}",
                    "Greška",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };

        return settings;
    }
}
