using System.Drawing;
using System.Drawing.Imaging;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class StagedFileTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartialEncodingFailurePreservesDestinationAndCleansUp(bool destinationExists)
    {
        using var files = new TestFiles();
        string target = files.PathFor("crop.png");
        string? before = CreateDestination(target, destinationExists);
        var failure = new IOException("Synthetic failure after writing partial image data.");

        IOException error = Assert.Throws<IOException>(() => StagedFile.Save(target, stream =>
        {
            string stagedPath = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.tmp"));
            Assert.Matches(@"^\.[0-9a-f]{32}\.tmp$", Path.GetFileName(stagedPath));
            Assert.Throws<IOException>(() => File.OpenRead(stagedPath).Dispose());
            stream.Write([137, 80, 78, 71]);
            AssertDestination(target, before);
            throw failure;
        }, overwrite: destinationExists, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(failure, error);
        AssertDestination(target, before);
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void DestinationCreatedDuringEncodingIsPreservedAtPublish()
    {
        using var files = new TestFiles();
        using var image = new Bitmap(8, 8);
        string target = files.PathFor("late.png");
        string? before = null;
        IOException error = Assert.Throws<IOException>(() => StagedFile.Save(target, stream =>
        {
            image.Save(stream, ImageFormat.Png);
            before = CreateDestination(target, true);
        }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.NotNull(before);
        Assert.Contains(target, error.Message);
        AssertDestination(target, before);
        files.AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void CancellationBeforeStagingOrPublicationPreservesDestination(bool cancelBeforeStaging, bool destinationExists)
    {
        using var files = new TestFiles();
        using var image = new Bitmap(8, 8);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        string target = files.PathFor("crop.png");
        string? before = CreateDestination(target, destinationExists);
        bool encoded = false;
        if (cancelBeforeStaging)
            cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => StagedFile.Save(target, stream =>
        {
            image.Save(stream, ImageFormat.Png);
            encoded = true;
            cancellation.Cancel();
        }, overwrite: destinationExists, cancellationToken: cancellation.Token));

        Assert.Equal(!cancelBeforeStaging, encoded);
        AssertDestination(target, before);
        files.AssertNoTemporaryFiles();
    }

    [Fact]
    public void FailedCleanupDoesNotMaskEncodingError()
    {
        using var files = new TestFiles();
        string target = files.PathFor("crop.png");
        string directory = Path.GetDirectoryName(target)!;
        string? before = CreateDestination(target, true);
        var failure = new IOException("Synthetic encoding failure.");
        FileStream? blockedCleanup = null;

        try
        {
            IOException error = Assert.Throws<IOException>(() => StagedFile.Save(target, stream =>
            {
                stream.WriteByte(137);
                stream.Dispose();
                string stagedPath = Assert.Single(Directory.GetFiles(directory, "*.tmp"));
                blockedCleanup = File.OpenRead(stagedPath);
                throw failure;
            }, overwrite: true, cancellationToken: TestContext.Current.CancellationToken));

            Assert.Same(failure, error);
            Assert.Single(Directory.GetFiles(directory, "*.tmp"));
            AssertDestination(target, before);
        }
        finally
        {
            blockedCleanup?.Dispose();
        }
    }

    [Fact]
    public void DisposingAgainLeavesAFileCreatedAtTheFormerTemporaryPath()
    {
        using var files = new TestFiles();
        string output = files.PathFor("crop.png");
        string unrelated = files.PathFor("unrelated.tmp");
        File.WriteAllText(unrelated, "Separate operation");
        using var image = new Bitmap(8, 8);
        using var staged = StagedFile.Create(output, stream => image.Save(stream, ImageFormat.Png));
        string temporaryPath = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(output)!, "*.tmp"),
            path => path != unrelated);

        staged.Dispose();
        Assert.False(File.Exists(temporaryPath));
        File.WriteAllText(temporaryPath, "Later operation");
        staged.Dispose();

        Assert.Equal("Later operation", File.ReadAllText(temporaryPath));
        Assert.Equal("Separate operation", File.ReadAllText(unrelated));
        Assert.False(File.Exists(output));
    }

    private static string? CreateDestination(string path, bool exists)
    {
        if (!exists)
            return null;

        File.WriteAllText(path, "Existing destination");
        return TestFiles.Hash(path);
    }

    private static void AssertDestination(string path, string? hash)
    {
        if (hash is null)
            Assert.False(File.Exists(path));
        else
            Assert.Equal(hash, TestFiles.Hash(path));
    }
}
