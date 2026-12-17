using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using WatermarkApp.Services;

namespace DocumentTools.Tests;

public sealed class RotatedPdfSplitTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 90)]
    [InlineData(180, 180)]
    [InlineData(270, 270)]
    [InlineData(450, 90)]
    [InlineData(-90, 270)]
    [InlineData(-180, 180)]
    [InlineData(360, 0)]
    public void SplitMatchesDisplayedHalvesOfAnOffsetFractionalCrop(int rotation, int displayedRotation)
    {
        using var files = new TestFiles();
        string input = files.PathFor("offset.pdf");
        using (var document = new PdfDocument())
        {
            PdfPage page = document.AddPage();
            page.MediaBox = new Bounds(-60, -10, 340, 240).ToRectangle();
            var crop = new Bounds(-27.5, 15.25, 292.75, 195.75);
            page.CropBox = crop.ToRectangle();
            page.Elements.SetInteger("/Rotate", rotation);
            DrawMarkers(page, crop);
            document.Save(input);
        }

        var lowX = new Bounds(-27.5, 15.25, 132.625, 195.75);
        var highX = new Bounds(132.625, 15.25, 292.75, 195.75);
        var lowY = new Bounds(-27.5, 15.25, 292.75, 105.5);
        var highY = new Bounds(-27.5, 105.5, 292.75, 195.75);
        var (left, right) = displayedRotation switch
        {
            0 => (lowX, highX),
            90 => (lowY, highY),
            180 => (highX, lowX),
            270 => (highY, lowY),
            _ => throw new ArgumentOutOfRangeException(nameof(displayedRotation))
        };
        AssertSplit(files, input, 1, displayedRotation, left, right);
    }

    [Fact]
    public void SplitUsesInheritedRotationAndMediaBoxOfSelectedSquarePage()
    {
        using var files = new TestFiles();
        string input = files.PathFor("mixed.pdf");
        using (var document = new PdfDocument())
        {
            PdfPage first = document.AddPage();
            var portrait = new Bounds(0, 0, 175, 291);
            first.MediaBox = portrait.ToRectangle();
            first.Rotate = 0;
            DrawMarkers(first, portrait);

            PdfPage second = document.AddPage();
            var square = new Bounds(12.5, -18.5, 252.5, 221.5);
            second.MediaBox = square.ToRectangle();
            DrawMarkers(second, square);
            document.Pages.Elements.SetInteger("/Rotate", 90);
            Assert.False(second.Elements.ContainsKey("/Rotate"));
            Assert.False(second.HasCropBox);
            document.Save(input);
        }

        AssertSplit(files, input, 2, 90,
            new Bounds(12.5, -18.5, 252.5, 101.5),
            new Bounds(12.5, 101.5, 252.5, 221.5));
    }

    [Fact]
    public void SplitKeepsUnrotatedPortraitGeometryWithoutACropBox()
    {
        using var files = new TestFiles();
        string input = files.PathFor("portrait.pdf");
        using (var document = new PdfDocument())
        {
            var media = new Bounds(0, 0, 181, 300);
            PdfPage page = document.AddPage();
            page.MediaBox = media.ToRectangle();
            DrawMarkers(page, media);
            document.Save(input);
        }

        AssertSplit(files, input, 1, 0, new Bounds(0, 0, 90.5, 300), new Bounds(90.5, 0, 181, 300));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(270)]
    public void SplitDoesNotRevealContentInCropBoxOverhang(int rotation)
    {
        using var files = new TestFiles();
        string input = files.PathFor("overhang.pdf");
        using (var document = new PdfDocument())
        {
            PdfPage page = document.AddPage();
            page.MediaBox = new Bounds(-40, 0, 360, 260).ToRectangle();
            page.CropBox = new Bounds(40, -10, 420, 220).ToRectangle();
            page.Rotate = rotation;
            DrawMarkers(page, new Bounds(40, 0, 360, 220));
            AddContent(page, "1 0 1 rg 360 0 60 220 re f 40 -10 320 10 re f");
            document.Save(input);
        }

        if (rotation == 0)
            AssertSplit(files, input, 1, rotation, new Bounds(40, 0, 200, 220), new Bounds(200, 0, 360, 220));
        else
            AssertSplit(files, input, 1, rotation, new Bounds(40, 110, 360, 220), new Bounds(40, 0, 360, 110));
    }

    [Theory]
    [InlineData("[20 30 20 170]")]
    [InlineData("[500 600 700 800]")]
    [InlineData("[400 20 500 100]")]
    public void InvalidVisibleGeometryDoesNotPublish(string cropBox)
    {
        using var files = new TestFiles();
        AssertRejected(files, page => page.Elements["/CropBox"] = new PdfLiteral(cropBox), "granice");
    }

    [Fact]
    public void NonFiniteGeometryDoesNotPublish()
    {
        using var files = new TestFiles();
        string oversizedCoordinate = new string('9', 309) + ".0";
        AssertRejected(files, page =>
            page.Elements["/CropBox"] = new PdfLiteral($"[10 20 {oversizedCoordinate} 180]"), "granice");
    }

    [Theory]
    [InlineData("45")]
    [InlineData("-135")]
    [InlineData("12.5")]
    public void UnsupportedRotationDoesNotPublish(string rotation)
    {
        using var files = new TestFiles();
        AssertRejected(files, page => page.Elements["/Rotate"] = new PdfLiteral(rotation), "rotacij");
    }

    [Fact]
    public void SplitRetainsVectorOperatorsAndOriginalJpegStream()
    {
        using var files = new TestFiles();
        string input = files.PathFor("vector-and-image.pdf");
        string left = files.PathFor("left.pdf");
        string right = files.PathFor("right.pdf");
        using (var bitmap = new Bitmap(12, 8))
        using (var jpeg = new MemoryStream())
        using (var document = new PdfDocument())
        {
            using (Graphics graphics = Graphics.FromImage(bitmap))
                graphics.Clear(Color.DarkBlue);
            bitmap.Save(jpeg, ImageFormat.Jpeg);
            jpeg.Position = 0;

            PdfPage page = document.AddPage();
            page.MediaBox = new Bounds(0, 0, 320, 200).ToRectangle();
            using (XImage image = XImage.FromStream(jpeg))
            using (XGraphics graphics = XGraphics.FromPdfPage(page))
            {
                graphics.DrawImage(image, 100, 70, 120, 80);
                graphics.DrawLine(new XPen(XColors.DarkRed, 4), 20, 25, 290, 180);
            }

            page.Rotate = 90;
            document.Save(input);
        }

        string before = TestFiles.Hash(input);
        new PdfPageSplitService().SplitPage(input, 1, left, right);

        var original = ReadVectorAndJpeg(input);
        Assert.Contains(" l", Encoding.ASCII.GetString(original.Operators));
        Assert.NotEmpty(original.Jpeg);
        foreach (string output in new[] { left, right })
        {
            var result = ReadVectorAndJpeg(output);
            Assert.Equal(original.Operators, result.Operators);
            Assert.Equal(original.Jpeg, result.Jpeg);
        }

        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    private static void AssertSplit(
        TestFiles files, string input, int pageNumber, int rotation, Bounds expectedLeft, Bounds expectedRight)
    {
        string left = files.PathFor("left.pdf");
        string right = files.PathFor("right.pdf");
        string before = TestFiles.Hash(input);
        new PdfPageSplitService().SplitPage(input, pageNumber, left, right);

        AssertOutputBoxes(left, expectedLeft, rotation);
        AssertOutputBoxes(right, expectedRight, rotation);

        using var source = EditorDocumentFactory.Open(input);
        using var leftDocument = EditorDocumentFactory.Open(left);
        using var rightDocument = EditorDocumentFactory.Open(right);
        using var sourcePage = source.OpenPage(pageNumber - 1);
        using var leftPage = leftDocument.OpenPage(0);
        using var rightPage = rightDocument.OpenPage(0);
        bool rotatedSideways = rotation is 90 or 270;
        double halfWidth = rotatedSideways ? expectedLeft.Height : expectedLeft.Width;
        double height = rotatedSideways ? expectedLeft.Width : expectedLeft.Height;
        Assert.Equal((int)Math.Ceiling(halfWidth * 300 / 72), leftPage.Width);
        Assert.Equal(leftPage.Width, rightPage.Width);
        Assert.Equal((int)Math.Ceiling(height * 300 / 72), leftPage.Height);
        Assert.Equal(leftPage.Height, rightPage.Height);
        Assert.Equal((int)Math.Ceiling(halfWidth * 2 * 300 / 72), sourcePage.Width);
        Assert.Equal(leftPage.Height, sourcePage.Height);

        var size = new Size((int)Math.Round(halfWidth * 2), (int)Math.Round(height * 2));
        using Bitmap sourceImage = RenderPage(sourcePage, new Size(size.Width * 2, size.Height));
        using Bitmap leftImage = RenderPage(leftPage, size);
        using Bitmap rightImage = RenderPage(rightPage, size);
        AssertHalfMatches(sourceImage, leftImage, 0);
        AssertHalfMatches(sourceImage, rightImage, size.Width);
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    private static void AssertOutputBoxes(string path, Bounds expected, int rotation)
    {
        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        Assert.Equal(1, document.PageCount);
        PdfPage page = document.Pages[0];
        Assert.Equal(expected.ToRectangle(), page.MediaBoxReadOnly);
        Assert.Equal(expected.ToRectangle(), page.CropBoxReadOnly);
        Assert.Equal(rotation, (page.Rotate % 360 + 360) % 360);
    }

    private static Bitmap RenderPage(IRasterImageSource source, Size size) =>
        source.RenderRegion(new Rectangle(0, 0, source.Width, source.Height), size, TestContext.Current.CancellationToken);

    private static void AssertHalfMatches(Bitmap source, Bitmap half, int sourceOffset)
    {
        int candidates = 0;
        int matches = 0;
        var comparedColors = new HashSet<int>();
        for (int y = 3; y < half.Height - 3; y += 3)
        {
            for (int x = 3; x < half.Width - 3; x += 3)
            {
                candidates++;
                int sourceX = sourceOffset + x;
                Color expected = source.GetPixel(sourceX, y);
                // Skip only source edges where a pixel or two of independent render rounding can matter.
                if (expected != source.GetPixel(sourceX - 2, y - 2)
                    || expected != source.GetPixel(sourceX + 2, y - 2)
                    || expected != source.GetPixel(sourceX - 2, y + 2)
                    || expected != source.GetPixel(sourceX + 2, y + 2))
                {
                    continue;
                }

                Color actual = half.GetPixel(x, y);
                Assert.True(Math.Abs(expected.R - actual.R) <= 3
                    && Math.Abs(expected.G - actual.G) <= 3 && Math.Abs(expected.B - actual.B) <= 3,
                    $"A sample in the output at ({x}, {y}) should match source ({sourceX}, {y}). Expected {expected}, got {actual}.");
                comparedColors.Add(expected.ToArgb());
                matches++;
            }
        }

        Assert.True(matches > candidates * 0.8, $"Only {matches} of {candidates} samples were compared.");
        Assert.True(comparedColors.Count >= 3, "The compared samples must include distinct marks and the background.");
    }

    private static void AssertRejected(TestFiles files, Action<PdfPage> configure, string messageFragment)
    {
        string input = files.PathFor("invalid.pdf");
        string left = files.PathFor("left.pdf");
        string right = files.PathFor("right.pdf");
        using (var document = new PdfDocument())
        {
            PdfPage page = document.AddPage();
            page.MediaBox = new Bounds(0, 0, 400, 240).ToRectangle();
            configure(page);
            document.Save(input);
        }

        string before = TestFiles.Hash(input);
        InvalidDataException error = Assert.Throws<InvalidDataException>(
            () => new PdfPageSplitService().SplitPage(input, 1, left, right));
        Assert.Contains(messageFragment, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(left));
        Assert.False(File.Exists(right));
        Assert.Equal(before, TestFiles.Hash(input));
        files.AssertNoTemporaryFiles();
    }

    private static (byte[] Operators, byte[] Jpeg) ReadVectorAndJpeg(string path)
    {
        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        PdfPage page = document.Pages[0];
        PdfDictionary objects = page.Elements.GetDictionary("/Resources")!.Elements.GetDictionary("/XObject")!;
        PdfDictionary image = Assert.Single(objects.Elements.Keys.Select(key => objects.Elements.GetDictionary(key)!));
        Assert.Equal("/Image", image.Elements.GetName("/Subtype"));
        Assert.Equal("/DCTDecode", image.Elements.GetName("/Filter"));
        return (page.Contents.CreateSingleContent().Stream!.UnfilteredValue, image.Stream!.Value);
    }

    private static void DrawMarkers(PdfPage page, Bounds visible)
    {
        string marks =
            Fill("1 0 0", .06, .12, .33, .24) +
            Fill("0 .8 0", .55, .07, .28, .33) +
            Fill("0 0 1", .11, .57, .33, .32) +
            Fill("1 .7 0", .71, .56, .21, .26) +
            FormattableString.Invariant($"0 0 0 RG 5 w {X(.18)} {Y(.20)} m {X(.91)} {Y(.79)} l S\n");
        AddContent(page, marks);

        double X(double fraction) => visible.Left + visible.Width * fraction;
        double Y(double fraction) => visible.Bottom + visible.Height * fraction;
        string Fill(string rgb, double x, double y, double width, double height) =>
            FormattableString.Invariant($"{rgb} rg {X(x)} {Y(y)} {visible.Width * width} {visible.Height * height} re f\n");
    }

    private static void AddContent(PdfPage page, string operators) =>
        page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes(operators));

    private readonly record struct Bounds(double Left, double Bottom, double Right, double Top)
    {
        public double Width => Right - Left;
        public double Height => Top - Bottom;

        public PdfRectangle ToRectangle() => new(new XPoint(Left, Bottom), new XPoint(Right, Top));
    }
}
