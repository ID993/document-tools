using System.Reflection;

namespace WatermarkApp.Services;

public static class EmbeddedResourceHelper
{
    public static Stream GetWatermarkStream()
    {
        Assembly assembly =
            Assembly.GetExecutingAssembly();

        string? resourceName = assembly
            .GetManifestResourceNames()
            .FirstOrDefault(name =>
                name.EndsWith(
                    ".Assets.watermark.png",
                    StringComparison.OrdinalIgnoreCase));

        if (resourceName is null)
        {
            throw new InvalidOperationException(
                "Ugrađeni watermark nije pronađen.");
        }

        Stream? stream =
            assembly.GetManifestResourceStream(resourceName);

        if (stream is null)
        {
            throw new InvalidOperationException(
                "Watermark nije moguće učitati.");
        }

        return stream;
    }

    public static Stream GetAppIconStream()
    {
        Assembly assembly =
            Assembly.GetExecutingAssembly();

        string? resourceName = assembly
            .GetManifestResourceNames()
            .FirstOrDefault(name =>
                name.EndsWith(
                    ".Assets.app.ico",
                    StringComparison.OrdinalIgnoreCase));

        if (resourceName is null)
        {
            throw new InvalidOperationException(
                "Ugrađena ikona aplikacije nije pronađena.");
        }

        Stream? stream =
            assembly.GetManifestResourceStream(resourceName);

        if (stream is null)
        {
            throw new InvalidOperationException(
                "Ikonu aplikacije nije moguće učitati.");
        }

        return stream;
    }
}