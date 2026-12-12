using Blog.Posts;

namespace Blog.Core.Tests.Posts;

[TestFixture]
public class PostDirectoryReaderTests
{
  private string _tempDir = string.Empty;

  [SetUp]
  public void SetUp()
  {
    _tempDir = Path.Combine(Path.GetTempPath(), $"blog-core-reader-tests-{Guid.NewGuid():N}");
    Directory.CreateDirectory(_tempDir);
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
  public async Task ReadPostsAsync_WhenDirectoryDoesNotExist_ItShouldThrowDirectoryNotFoundException()
  {
    var missingDir = Path.Combine(_tempDir, "missing");

    var act = () => PostDirectoryReader.ReadPostsAsync(missingDir);

    await act.Should().ThrowAsync<DirectoryNotFoundException>();
  }

  [Test]
  public async Task ReadPostsAsync_ByDefault_ItShouldReturnOnlyPublishedPostsOrderedByPublishedAtDescending()
  {
    await WritePostAsync("older-post", "Older Post", isPublished: true, "2026-01-01");
    await WritePostAsync("draft-post", "Draft Post", isPublished: false, "2026-09-01");
    await WritePostAsync("newer-post", "Newer Post", isPublished: true, "2026-08-28");
    Directory.CreateDirectory(Path.Combine(_tempDir, "empty-folder"));

    var entries = await PostDirectoryReader.ReadPostsAsync(
      _tempDir,
      includeHtml: false,
      includePlainText: false
    );

    entries.Should().HaveCount(2);
    entries.Select(x => x.Slug).Should().Equal("newer-post", "older-post");
    entries[0].IndexPath.Should().Be(Path.Combine(_tempDir, "newer-post", "index.md"));
    entries[0].ParsedPost.HtmlContent.Should().BeEmpty();
    entries[0].ParsedPost.PlainText.Should().BeEmpty();
  }

  [Test]
  public async Task ReadPostsAsync_WhenIncludeUnpublishedIsTrue_ItShouldIncludeDraftPosts()
  {
    await WritePostAsync("older-post", "Older Post", isPublished: true, "2026-01-01");
    await WritePostAsync("draft-post", "Draft Post", isPublished: false, "2026-09-01");

    var entries = await PostDirectoryReader.ReadPostsAsync(
      _tempDir,
      includeUnpublished: true,
      includeHtml: false,
      includePlainText: true
    );

    entries.Should().HaveCount(2);
    entries.Select(x => x.Slug).Should().Equal("draft-post", "older-post");
    entries[0].ParsedPost.PlainText.Should().Contain("Body for Draft Post");
  }

  private async Task WritePostAsync(
    string slug,
    string title,
    bool isPublished,
    string publishedAt
  )
  {
    var postDir = Path.Combine(_tempDir, slug);
    Directory.CreateDirectory(postDir);

    var markdown = $$"""
      ```json meta
      {
        "title": "{{title}}",
        "lead": "Summary for {{title}}",
        "isPublished": {{isPublished.ToString().ToLowerInvariant()}},
        "publishedAt": "{{publishedAt}}"
      }
      ```

      # {{title}}

      Body for {{title}}.
      """;

    await File.WriteAllTextAsync(Path.Combine(postDir, "index.md"), markdown);
  }
}