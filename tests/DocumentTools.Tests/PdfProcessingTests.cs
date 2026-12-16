using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class PdfProcessingTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SplitRejectsCollisionOnEitherSide(bool leftExists, bool rightExists)
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string original = TestFiles.Hash(input);
        string left = leftExists ? files.CreatePdf("left.pdf") : files.PathFor("left.pdf");
        string right = rightExists ? files.CreatePdf("right.pdf") : files.PathFor("right.pdf");
        string? leftBefore = leftExists ? TestFiles.Hash(left) : null;
        string? rightBefore = rightExists ? TestFiles.Hash(right) : null;

        Assert.Throws<IOException>(() => new PdfPageSplitService().SplitPage(input, 1, left, right));

        Assert.Equal(leftBefore, File.Exists(left) ? TestFiles.Hash(left) : null);
        Assert.Equal(rightBefore, File.Exists(right) ? TestFiles.Hash(right) : null);
        Assert.Equal(original, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void SplitDoesNotPublishLeftWhenRightCannotBeStaged()
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string left = files.PathFor("left.pdf");
        string right = files.PathFor("missing/right.pdf");

        Assert.Throws<DirectoryNotFoundException>(
            () => new PdfPageSplitService().SplitPage(input, 1, left, right));

        Assert.False(File.Exists(left));
        Assert.False(File.Exists(right));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void SplitCreatesTwoReadablePdfs()
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string original = TestFiles.Hash(input);
        string left = files.PathFor("left.pdf");
        string right = files.PathFor("right.pdf");

        new PdfPageSplitService().SplitPage(input, 1, left, right);

        TestFiles.AssertReadablePdf(left);
        TestFiles.AssertReadablePdf(right);
        Assert.Equal(original, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WatermarkCreatesReadablePdfAndRejectsExistingOutput(bool extractPage)
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string original = TestFiles.Hash(input);
        string target = files.PathFor("watermarked.pdf");
        var service = new PdfWatermarkService();

        void Save(float opacity)
        {
            if (extractPage)
                service.ExtractPageAndApplyWatermark(input, target, 1, opacity);
            else
                service.ApplyWatermark(input, target, opacity);
        }

        Save(0.15f);
        TestFiles.AssertReadablePdf(target);
        string before = TestFiles.Hash(target);

        Assert.Throws<IOException>(() => Save(0.6f));

        Assert.Equal(before, TestFiles.Hash(target));
        Assert.Equal(original, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void WatermarkRejectsInputPathAsDestination()
    {
        using var files = new TestFiles();
        string input = files.CreatePdf();
        string original = TestFiles.Hash(input);

        Assert.Throws<IOException>(() => new PdfWatermarkService().ApplyWatermark(input, input));

        Assert.Equal(original, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void JpegConversionSkipsExistingPdfAndCreatesNewOutput()
    {
        using var files = new TestFiles();
        string input;
        using (var source = files.CreateRasterSource())
            input = source.SourcePath;
        string original = TestFiles.Hash(input);
        string existing = files.CreatePdf("source.pdf");
        string before = TestFiles.Hash(existing);
        string target = files.PathFor("converted.pdf");
        var service = new JpegToPdfService();

        string folder = Path.GetDirectoryName(input)!;
        var result = service.ConvertFolder(folder, folder);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(0, result.Converted);
        Assert.Empty(result.Errors);
        Assert.Equal(before, TestFiles.Hash(existing));

        service.ConvertImage(input, target);

        TestFiles.AssertReadablePdf(target);
        Assert.Equal(original, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }
}
