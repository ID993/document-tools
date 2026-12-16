using System.Drawing;
using System.Drawing.Imaging;
using WatermarkApp;

namespace DocumentTools.Tests;

public sealed class EditorOutputPathTests
{
    [Theory]
    [InlineData(1, ".pdf")]
    [InlineData(2, ".tif")]
    [InlineData(3, ".tiff")]
    [InlineData(4, ".png")]
    [InlineData(5, ".jpg")]
    [InlineData(6, ".jpeg")]
    public void ExistingTypedNameDoesNotPromptWhenFinalPathIsFree(int filter, string extension)
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string typed = files.PathFor("Izrez.v2.bmp");
        string expected = files.PathFor("Izrez.v2" + extension);
        File.WriteAllText(typed, "Existing typed name");
        string before = TestFiles.Hash(typed);

        var result = EditorForm.SelectExportDestination(
            typed, filter, input, _ => throw new InvalidOperationException("Unexpected overwrite prompt."));

        Assert.Equal((expected, false, false), result);
        Assert.False(File.Exists(expected));
        Assert.Equal(before, TestFiles.Hash(typed));
    }

    [Theory]
    [InlineData(1, ".pdf")]
    [InlineData(2, ".tif")]
    [InlineData(3, ".tiff")]
    [InlineData(4, ".png")]
    [InlineData(5, ".jpg")]
    [InlineData(6, ".jpeg")]
    public void DecliningFinalPathOverwritePreservesExistingFile(int filter, string extension)
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string typed = files.PathFor("Izrez.v2.bmp");
        string expected = files.PathFor("Izrez.v2" + extension);
        File.WriteAllText(expected, "Existing export");
        string before = TestFiles.Hash(expected);
        var prompts = new List<string>();

        var result = EditorForm.SelectExportDestination(typed, filter, input, path =>
        {
            prompts.Add(path);
            return false;
        });

        Assert.Null(result.OutputPath);
        Assert.False(result.OverwritePdf);
        Assert.False(result.OriginalBlocked);
        Assert.Equal(expected, Assert.Single(prompts));
        Assert.Equal(before, TestFiles.Hash(expected));
        Assert.False(File.Exists(typed));
    }

    [Theory]
    [InlineData(1, ".pdf")]
    [InlineData(2, ".tif")]
    [InlineData(3, ".tiff")]
    [InlineData(4, ".png")]
    [InlineData(5, ".jpg")]
    [InlineData(6, ".jpeg")]
    public void ApprovedOverwritePublishesReadableExportAtFinalPath(int filter, string extension)
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string sourceHash = TestFiles.Hash(source.SourcePath);
        string typed = files.PathFor("Izrez.v2.bmp");
        string expected = files.PathFor("Izrez.v2" + extension);
        File.WriteAllText(expected, "Existing export");
        string before = TestFiles.Hash(expected);
        var prompts = new List<string>();

        var result = EditorForm.SelectExportDestination(typed, filter, source.SourcePath, path =>
        {
            prompts.Add(path);
            return true;
        });

        Assert.Equal((expected, extension == ".pdf", false), result);
        Assert.Equal(expected, Assert.Single(prompts));
        Assert.Equal(before, TestFiles.Hash(expected));
        TestFiles.SaveCrop(source, result.OutputPath!, TestContext.Current.CancellationToken, result.OverwritePdf);

        if (extension == ".pdf")
        {
            TestFiles.AssertReadablePdf(expected);
        }
        else
        {
            using var image = Image.FromFile(expected);
            Assert.Equal(new Size(50, 50), image.Size);
            ImageFormat format = extension switch
            {
                ".tif" or ".tiff" => ImageFormat.Tiff,
                ".png" => ImageFormat.Png,
                _ => ImageFormat.Jpeg
            };
            Assert.Equal(format.Guid, image.RawFormat.Guid);
        }

        Assert.NotEqual(before, TestFiles.Hash(expected));
        Assert.Equal(sourceHash, TestFiles.Hash(source.SourcePath));
        Assert.False(File.Exists(typed));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void OriginalPathIsBlockedBeforeOverwritePrompt()
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string input = source.SourcePath;
        string before = TestFiles.Hash(input);
        string typed = files.PathFor("SOURCE.bmp");

        var result = EditorForm.SelectExportDestination(
            typed, 5, input, _ => throw new InvalidOperationException("Unexpected overwrite prompt."));

        Assert.Null(result.OutputPath);
        Assert.False(result.OverwritePdf);
        Assert.True(result.OriginalBlocked);
        Assert.Equal(before, TestFiles.Hash(input));
    }

    [Fact]
    public void PdfCreatedAfterDestinationSelectionIsNotOverwritten()
    {
        using var files = new TestFiles();
        using var source = files.CreateRasterSource();
        string target = files.PathFor("late.pdf");
        var result = EditorForm.SelectExportDestination(
            target, 1, source.SourcePath, _ => throw new InvalidOperationException("Unexpected overwrite prompt."));
        Assert.Equal((target, false, false), result);

        files.CreatePdf("late.pdf");
        string before = TestFiles.Hash(target);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<IOException>(() => TestFiles.SaveCrop(source, result.OutputPath!, token, result.OverwritePdf));

        Assert.Equal(before, TestFiles.Hash(target));
        files.AssertNoTemporaryFiles();
    }
}
