using SkiaSharp;

namespace Blog.Cli.Tests.Images;

[TestFixture]
public class ImageOptimizerTests
{
  private string _tempDir = string.Empty;
  private string _wwwrootDir = string.Empty;
  private string _postsDir = string.Empty;

  [SetUp]
  public void SetUp()
  {
    _tempDir = Path.Combine(Path.GetTempPath(), $"blog-image-tests-{Guid.NewGuid():N}");
    _wwwrootDir = Path.Combine(_tempDir, "wwwroot");
    _postsDir = Path.Combine(_wwwrootDir, "posts");
    Directory.CreateDirectory(_postsDir);
  }

  [TearDown]
  public void TearDown()
  {
    if (Directory.Exists(_tempDir))
    {
      Directory.Delete(_tempDir, recursive: true);
    }
  }

  [Test]
  public async Task OptimizePostsAsync_WhenImageExceedsMaxWidthOrBytes_ItShouldConvertToJpgAndUpdateIndexMd()
  {
    var postDir = Path.Combine(_postsDir, "wide-post");
    Directory.CreateDirectory(postDir);

    var pngPath = Path.Combine(postDir, "og-image.png");
    CreateTestPng(pngPath, 1800, 945);

    var indexPath = Path.Combine(postDir, "index.md");
    await File.WriteAllTextAsync(indexPath, """
      ```json meta
      {
        "title": "Wide Post",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/wide-post/og-image.png"
      }
      ```

      Post body content.
      """);

    var results = await ImageOptimizer.OptimizePostsAsync(_postsDir, maxBytes: 1_000_000, maxWidth: 1200);

    results.Should().ContainSingle();
    var item = results[0];
    item.Status.Should().Be(OptimizationStatus.Optimized);
    item.IndexMdUpdated.Should().BeTrue();
    item.OptimizedWidth.Should().Be(1200);
    item.OptimizedBytes.Should().BeLessThanOrEqualTo(1_000_000);

    var jpgPath = Path.Combine(postDir, "og-image.jpg");
    File.Exists(jpgPath).Should().BeTrue();
    File.Exists(pngPath).Should().BeFalse();

    var updatedIndex = await File.ReadAllTextAsync(indexPath);
    updatedIndex.Should().Contain("\"openGraphImage\": \"posts/wide-post/og-image.jpg\"");
    updatedIndex.Should().Contain("Post body content.");
  }

  [Test]
  public async Task OptimizePostsAsync_WhenImageAlreadyWithinLimits_ItShouldSkip()
  {
    var postDir = Path.Combine(_postsDir, "small-post");
    Directory.CreateDirectory(postDir);

    var pngPath = Path.Combine(postDir, "og-image.png");
    CreateTestPng(pngPath, 800, 420);

    var indexPath = Path.Combine(postDir, "index.md");
    const string originalIndex = """
      ```json meta
      {
        "title": "Small Post",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/small-post/og-image.png"
      }
      ```

      Body
      """;
    await File.WriteAllTextAsync(indexPath, originalIndex);

    var results = await ImageOptimizer.OptimizePostsAsync(_postsDir, maxBytes: 1_000_000, maxWidth: 1200);

    results.Should().ContainSingle(x => x.Status == OptimizationStatus.Skipped && x.IndexMdUpdated == false);
    File.Exists(pngPath).Should().BeTrue();
    (await File.ReadAllTextAsync(indexPath)).Should().Be(originalIndex);
  }

  [Test]
  public async Task OptimizePostsAsync_WhenDryRun_ItShouldNotModifyFiles()
  {
    var postDir = Path.Combine(_postsDir, "dry-post");
    Directory.CreateDirectory(postDir);

    var pngPath = Path.Combine(postDir, "og-image.png");
    CreateTestPng(pngPath, 1600, 840);

    var indexPath = Path.Combine(postDir, "index.md");
    const string originalIndex = """
      ```json meta
      {
        "title": "Dry Post",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/dry-post/og-image.png"
      }
      ```

      Body
      """;
    await File.WriteAllTextAsync(indexPath, originalIndex);

    var results = await ImageOptimizer.OptimizePostsAsync(_postsDir, maxBytes: 1_000_000, maxWidth: 1200, dryRun: true);

    results.Should().ContainSingle(x => x.Status == OptimizationStatus.Optimized && x.IndexMdUpdated);
    File.Exists(pngPath).Should().BeTrue();
    File.Exists(Path.Combine(postDir, "og-image.jpg")).Should().BeFalse();
    (await File.ReadAllTextAsync(indexPath)).Should().Be(originalIndex);
  }

  [Test]
  public async Task GenerateIconAsync_WhenLandscapeSource_ItShouldCenterCropAndResizeToSquarePng()
  {
    var sourcePath = Path.Combine(_wwwrootDir, "site-og.png");
    var outputPath = Path.Combine(_wwwrootDir, "site-icon.png");
    CreateTestPng(sourcePath, 1200, 630);

    var (bytes, width, height) = await ImageOptimizer.GenerateIconAsync(sourcePath, outputPath, size: 512);

    width.Should().Be(512);
    height.Should().Be(512);
    bytes.Should().BeLessThanOrEqualTo(1_000_000);
    File.Exists(outputPath).Should().BeTrue();

    using var decoded = SKBitmap.Decode(outputPath);
    decoded.Width.Should().Be(512);
    decoded.Height.Should().Be(512);
  }

  [Test]
  public async Task OptimizeFileAsync_WhenNonOgImageInPostFolder_ItShouldNotModifyIndexMdOpenGraphImage()
  {
    var postDir = Path.Combine(_postsDir, "non-og-post");
    Directory.CreateDirectory(postDir);

    var diagramPngPath = Path.Combine(postDir, "diagram.png");
    CreateTestPng(diagramPngPath, 1600, 900);

    var indexPath = Path.Combine(postDir, "index.md");
    const string originalIndex = """
      ```json meta
      {
        "title": "Post With Diagram",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/non-og-post/og-image.png"
      }
      ```

      Body content.
      """;
    await File.WriteAllTextAsync(indexPath, originalIndex);

    var item = await ImageOptimizer.OptimizeFileAsync(diagramPngPath, indexPath, maxBytes: 1_000_000, maxWidth: 1200);

    item.Status.Should().Be(OptimizationStatus.Optimized);
    item.IndexMdUpdated.Should().BeFalse();
    (await File.ReadAllTextAsync(indexPath)).Should().Be(originalIndex);
  }

  [Test]
  public async Task OptimizeFileAsync_WhenBodyQuotesOpenGraphImageBeforeMetaBlock_ItShouldOnlyUpdateMetaBlock()
  {
    var postDir = Path.Combine(_postsDir, "quoted-post");
    Directory.CreateDirectory(postDir);

    var ogPngPath = Path.Combine(postDir, "og-image.png");
    CreateTestPng(ogPngPath, 1600, 900);

    var indexPath = Path.Combine(postDir, "index.md");
    await File.WriteAllTextAsync(indexPath, """
      ```json
      {
        "openGraphImage": "posts/other-post/og-image.png"
      }
      ```

      ```json meta
      {
        "title": "Quoted Post",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/quoted-post/og-image.png"
      }
      ```

      Body content.
      """);

    var item = await ImageOptimizer.OptimizeFileAsync(ogPngPath, indexPath, maxBytes: 1_000_000, maxWidth: 1200);

    item.IndexMdUpdated.Should().BeTrue();
    var updated = await File.ReadAllTextAsync(indexPath);
    updated.Should().Contain("\"openGraphImage\": \"posts/other-post/og-image.png\"");
    updated.Should().Contain("\"openGraphImage\": \"posts/quoted-post/og-image.jpg\"");
  }

  [Test]
  public async Task OptimizeFileAsync_WhenImageCannotMeetMaxBytes_ItShouldThrowInvalidOperationException()
  {
    var postDir = Path.Combine(_postsDir, "impossible-post");
    Directory.CreateDirectory(postDir);

    var pngPath = Path.Combine(postDir, "og-image.png");
    CreateTestPng(pngPath, 800, 420);

    var act = async () => await ImageOptimizer.OptimizeFileAsync(pngPath, maxBytes: 10, maxWidth: 1200);

    await act.Should().ThrowAsync<InvalidOperationException>()
      .WithMessage("*10 bytes*");
  }

  [Test]
  public async Task OptimizeFileAsync_WhenPngHasTransparentBackground_ItShouldCompositeOntoWhiteBeforeEncodingJpeg()
  {
    var postDir = Path.Combine(_postsDir, "transparent-post");
    Directory.CreateDirectory(postDir);

    var pngPath = Path.Combine(postDir, "og-image.png");

    using (var bitmap = new SKBitmap(1400, 700, SKColorType.Rgba8888, SKAlphaType.Premul))
    using (var canvas = new SKCanvas(bitmap))
    {
      canvas.Clear(SKColors.Transparent);
      using var image = SKImage.FromBitmap(bitmap);
      using var data = image.Encode(SKEncodedImageFormat.Png, 100);
      await using var stream = File.OpenWrite(pngPath);
      data.SaveTo(stream);
    }

    var item = await ImageOptimizer.OptimizeFileAsync(pngPath, maxBytes: 1_000_000, maxWidth: 1200);

    item.Status.Should().Be(OptimizationStatus.Optimized);
    using var decoded = SKBitmap.Decode(item.OutputPath);
    var centerPixel = decoded.GetPixel(decoded.Width / 2, decoded.Height / 2);
    centerPixel.Red.Should().BeGreaterThanOrEqualTo(245);
    centerPixel.Green.Should().BeGreaterThanOrEqualTo(245);
    centerPixel.Blue.Should().BeGreaterThanOrEqualTo(245);
  }

  private static void CreateTestPng(string path, int width, int height)
  {
    using var bitmap = new SKBitmap(width, height);
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(SKColors.DarkSlateBlue);

    using var paint = new SKPaint { Color = SKColors.Goldenrod };
    canvas.DrawCircle(width / 2f, height / 2f, Math.Min(width, height) / 4f, paint);

    using var image = SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    using var stream = File.OpenWrite(path);
    data.SaveTo(stream);
  }
}