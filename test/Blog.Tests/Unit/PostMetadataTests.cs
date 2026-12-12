using System.Globalization;
using System.Text.Json;

using Markdig;
using Markdig.Syntax;

namespace Blog.Tests.Unit;

[TestFixture]
public class PostMetadataTests
{
  private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder()
    .UseAdvancedExtensions()
    .Build();

  private static readonly JsonSerializerOptions JsonSerializerOptions = new()
  {
    PropertyNameCaseInsensitive = true,
    AllowTrailingCommas = true,
  };

  private const string MetaFence = "meta";


  [Test]
  public void PostsDirectory_ShouldContainIndexFiles()
  {
    var postsDir = GetPostsDirectory();
    var files = Directory.GetFiles(postsDir, "index.md", SearchOption.AllDirectories);

    files.Should().NotBeEmpty("The wwwroot/posts directory should contain blog posts with index.md files.");
  }

  [TestCaseSource(nameof(GetPostIndexFiles))]
  public async Task IndexMd_Metadata_CanBeProperlyParsedAndRead(string filePath)
  {
    var markdown = await File.ReadAllTextAsync(filePath);
    var document = Markdown.Parse(markdown, MarkdownPipeline);

    var metadataBlock = document
      .OfType<FencedCodeBlock>()
      .FirstOrDefault(block =>
        block.Arguments is not null &&
        block.Arguments.Contains(MetaFence)
      );

    metadataBlock.Should().NotBeNull($"file '{filePath}' should contain a fenced code block with '{MetaFence}' argument.");

    var jsonContent = metadataBlock.Lines.ToString();

    jsonContent.Should().NotBeNullOrWhiteSpace($"metadata code block in '{filePath}' should not be empty.");

    Post? post = null;

    Action deserializeAction = () => post = JsonSerializer.Deserialize<Post>(jsonContent, JsonSerializerOptions);

    deserializeAction.Should().NotThrow($"JSON metadata in '{filePath}' should be valid JSON matching the Post record schema.");

    post.Should().NotBeNull($"deserialized Post from '{filePath}' should not be null.");
    post.Title.Should().NotBeNullOrWhiteSpace($"post in '{filePath}' must have a title.");
    new StringInfo(post.Title).LengthInTextElements.Should().BeLessThanOrEqualTo(
      500,
      $"post title in '{filePath}' must be <= 500 graphemes for Standard.site lexicon."
    );
    Encoding.UTF8.GetByteCount(post.Title).Should().BeLessThanOrEqualTo(
      5000,
      $"post title in '{filePath}' must be <= 5000 UTF-8 bytes for Standard.site lexicon."
    );
    post.Lead.Should().NotBeNullOrWhiteSpace($"post in '{filePath}' must have a lead summary.");
    new StringInfo(post.Lead).LengthInTextElements.Should().BeLessThanOrEqualTo(
      3000,
      $"post lead in '{filePath}' must be <= 3000 graphemes for Standard.site lexicon."
    );
    Encoding.UTF8.GetByteCount(post.Lead).Should().BeLessThanOrEqualTo(
      30000,
      $"post lead in '{filePath}' must be <= 30000 UTF-8 bytes for Standard.site lexicon."
    );
    if (string.IsNullOrWhiteSpace(post.StandardDocumentRkey) is false)
    {
      AtProtoTid.IsValid(post.StandardDocumentRkey.Trim()).Should().BeTrue(
        $"standardDocumentRkey '{post.StandardDocumentRkey}' in '{filePath}' must be a valid 13-character ATProto TID."
      );
    }
    post.PublishedAt.Should().NotBe(default, $"post in '{filePath}' must have a valid published date.");
    post.OpenGraphImage.Should().NotBeNullOrWhiteSpace($"post in '{filePath}' must have an openGraphImage path.");

    var wwwrootDir = Directory.GetParent(GetPostsDirectory())!.FullName;
    var openGraphImagePath = Path.Combine(
      wwwrootDir,
      post.OpenGraphImage.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)
    );
    File.Exists(openGraphImagePath).Should().BeTrue(
      $"openGraphImage '{post.OpenGraphImage}' referenced in '{filePath}' must exist on disk at '{openGraphImagePath}'."
    );
    var imageLength = new FileInfo(openGraphImagePath).Length;
    imageLength.Should().BeLessThanOrEqualTo(
      1_000_000,
      $"openGraphImage '{post.OpenGraphImage}' referenced in '{filePath}' must be <= 1,000,000 bytes for Standard.site coverImage."
    );
  }

  [Test]
  public async Task PublishedPosts_ShouldHaveUniqueValidStandardSiteDocumentTids()
  {
    var postsDir = GetPostsDirectory();
    var entries = await PostDirectoryReader.ReadPostsAsync(
      postsDir,
      includeUnpublished: false,
      includeHtml: false,
      includePlainText: false
    );
    var seen = new HashSet<string>(StringComparer.Ordinal);

    foreach (var entry in entries)
    {
      var rkey = StandardSiteUriBuilder.ResolveDocumentRkey(entry.ParsedPost.Post);
      AtProtoTid.IsValid(rkey).Should().BeTrue($"resolved rkey '{rkey}' for '{entry.Slug}' should be a valid ATProto TID.");
      seen.Add(rkey).Should().BeTrue($"resolved rkey '{rkey}' for '{entry.Slug}' should not collide with another post.");
    }

    seen.Should().NotBeEmpty();
  }

  [Test]
  public void SiteIcon_ShouldExistAndBeWithinStandardSiteSizeLimit()
  {
    var wwwrootDir = Directory.GetParent(GetPostsDirectory())!.FullName;
    var iconPath = Path.Combine(wwwrootDir, "site-icon.png");

    File.Exists(iconPath).Should().BeTrue($"publication icon should exist at '{iconPath}'.");
    new FileInfo(iconPath).Length.Should().BeLessThanOrEqualTo(1_000_000);
  }

  private static string GetPostsDirectory()
  {
    var current = new DirectoryInfo(AppContext.BaseDirectory);

    while (current is not null)
    {
      var candidate = Path.Combine(current.FullName, "src", "Blog", "wwwroot", "posts");

      if (Directory.Exists(candidate))
      {
        return candidate;
      }

      current = current.Parent;
    }

    throw new DirectoryNotFoundException($"Could not locate 'src/Blog/wwwroot/posts' starting from '{AppContext.BaseDirectory}'.");
  }

  private static IEnumerable<TestCaseData> GetPostIndexFiles()
  {
    var postsDir = GetPostsDirectory();
    var files = Directory.GetFiles(postsDir, "index.md", SearchOption.AllDirectories);

    foreach (var file in files)
    {
      var relativePath = Path.GetRelativePath(postsDir, file);
      yield return new TestCaseData(file).SetName($"PostMetadata_{relativePath.Replace('\\', '/')}");
    }
  }
}