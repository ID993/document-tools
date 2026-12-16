namespace WatermarkApp;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        Application.Run(StartupWindowPreference.StartInEditor
            ? new EditorForm(isStartupWindow: true)
            : new MainForm());
    }
}
