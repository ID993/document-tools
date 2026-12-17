using PdfSharp.Pdf;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class PdfSavingTests
{
    [Fact]
    public void CropCreatesReadablePdfAtNewDestination()
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.PathFor("crop.pdf");

        TestFiles.SaveCrop(source, target, TestContext.Current.CancellationToken);

        TestFiles.AssertReadablePdf(target);
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void CropRejectsExistingDestinationWithoutApproval()
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.CreatePdf("crop.pdf");
        string before = TestFiles.Hash(target);

        var token = TestContext.Current.CancellationToken;
        Assert.Throws<IOException>(() => TestFiles.SaveCrop(source, target, token));

        Assert.Equal(before, TestFiles.Hash(target));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void ApprovedCropPreservesLockedPdfAndSucceedsAfterUnlock()
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.CreatePdf("locked.pdf");
        string before = TestFiles.Hash(target);

        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var token = TestContext.Current.CancellationToken;
            var error = Record.Exception(() => TestFiles.SaveCrop(source, target, token, overwrite: true));
            Assert.True(error is IOException or UnauthorizedAccessException, $"Expected a file lock error, got {error}.");
        }

        Assert.Equal(before, TestFiles.Hash(target));
        files.AssertNoTemporaryFiles();

        TestFiles.SaveCrop(source, target, TestContext.Current.CancellationToken, overwrite: true);

        TestFiles.AssertReadablePdf(target);
        Assert.NotEqual(before, TestFiles.Hash(target));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelBeforeEncodingPreservesDestination(bool destinationExists)
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = destinationExists ? files.CreatePdf("cancel.pdf") : files.PathFor("cancel.pdf");
        string? before = destinationExists ? TestFiles.Hash(target) : null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => TestFiles.SaveCrop(source, target, cancellation.Token, overwrite: destinationExists));

        Assert.Equal(before, File.Exists(target) ? TestFiles.Hash(target) : null);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GenerationFailurePreservesDestination(bool destinationExists)
    {
        using var files = new TestFiles();
        string target = destinationExists ? files.CreatePdf("generation.pdf") : files.PathFor("generation.pdf");
        string? before = destinationExists ? TestFiles.Hash(target) : null;
        using var emptyDocument = new PdfDocument();

        Assert.Throws<InvalidOperationException>(
            () => StagedPdf.Save(
                emptyDocument, target, overwrite: destinationExists, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(before, File.Exists(target) ? TestFiles.Hash(target) : null);
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void DisposingUnpublishedPdfRemovesTemporaryFile()
    {
        using var files = new TestFiles();
        string target = files.PathFor("abandoned.pdf");
        using var document = new PdfDocument();
        document.AddPage();

        using (StagedPdf.Create(document, target))
            Assert.False(File.Exists(target));

        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void DestinationCreatedAfterStagingIsNotOverwritten()
    {
        using var files = new TestFiles();
        string target = files.PathFor("late.pdf");
        using var document = new PdfDocument();
        document.AddPage();

        using (var staged = StagedPdf.Create(document, target))
        {
            files.CreatePdf("late.pdf");
            string before = TestFiles.Hash(target);

            Assert.Throws<IOException>(() => staged.Publish());

            Assert.Equal(before, TestFiles.Hash(target));
        }

        files.AssertNoTemporaryFiles();
    }
}
