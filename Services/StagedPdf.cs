using PdfSharp.Pdf;

namespace WatermarkApp.Services;

internal sealed class StagedPdf(StagedFile file) : IDisposable
{
    public static void CheckDestination(string outputPath) => StagedFile.CheckDestination(outputPath);

    public static void Save(
        PdfDocument document,
        string outputPath,
        bool overwrite = false,
        CancellationToken cancellationToken = default) =>
        StagedFile.Save(outputPath, stream => document.Save(stream), overwrite, cancellationToken);

    public static StagedPdf Create(PdfDocument document, string outputPath) =>
        new(StagedFile.Create(outputPath, stream => document.Save(stream)));

    public void Publish(bool overwrite = false) => file.Publish(overwrite);

    public void Dispose() => file.Dispose();
}
