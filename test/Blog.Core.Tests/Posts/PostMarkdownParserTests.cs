namespace Blog.Core.Tests.Posts;

[TestFixture]
public class PostMarkdownParserTests
{
  [Test]
  public void Parse_WhenValidMarkdownWithTrailingCommaMeta_ItShouldReturnParsedPostWithHtmlAndPlainText()
  {
    const string markdown = """
      ```json meta
      {
        "title": "Hello World",
        "lead": "Intro lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/hello-world/og-image.jpg",
      }
      ```

      # Heading One

      This is a [link](https://example.com) and **bold** text.
      """;

    var parsed = PostMarkdownParser.Parse(markdown, "hello-world");

    parsed.Should().NotBeNull();
    parsed!.Post.Title.Should().Be("Hello World");
    parsed.Post.Lead.Should().Be("Intro lead");
    parsed.Post.IsPublished.Should().BeTrue();
    parsed.Post.PublishedAt.Should().Be(new DateTime(2026, 8, 28));
    parsed.Post.Slug.Should().Be("hello-world");
    parsed.Post.OpenGraphImage.Should().Be("posts/hello-world/og-image.jpg");
    parsed.Post.ReadingTimeMinutes.Should().Be(1);
    parsed.HtmlContent.Should().Contain("<h1 id=\"heading-one\">Heading One</h1>");
    parsed.HtmlContent.Should().NotContain("json meta");
    parsed.PlainText.Should().Contain("Heading One");
    parsed.PlainText.Should().Contain("This is a link and bold text.");
    parsed.PlainText.Should().NotContain("json meta");
    parsed.PlainText.Should().NotContain("<h1");
  }

  [Test]
  public void Parse_WhenStandardDocumentRkeyPresent_ItShouldDeserializeOverride()
  {
    const string markdown = """
      ```json meta
      {
        "title": "Pinned Post",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "standardDocumentRkey": "3m2customrky2"
      }
      ```

      Body text
      """;

    var parsed = PostMarkdownParser.Parse(markdown, "pinned-post");

    parsed.Should().NotBeNull();
    parsed!.Post.StandardDocumentRkey.Should().Be("3m2customrky2");
  }

  [Test]
  public void Parse_WhenNoMetadataOrEmptyBody_ItShouldReturnNull()
  {
    PostMarkdownParser.Parse("", "slug").Should().BeNull();
    PostMarkdownParser.Parse("# No meta", "slug").Should().BeNull();
    PostMarkdownParser.Parse("""
      ```json meta
      {
        "title": "Only Meta",
        "isPublished": true,
        "publishedAt": "2026-08-28"
      }
      ```
      """, "slug").Should().BeNull();
  }

  [Test]
  public void ParseMetadata_WhenValidMarkdown_ItShouldReturnPostWithSlugAndReadingTimeMinutes()
  {
    const string markdown = """
      ```json meta
      {
        "title": "Metadata Only",
        "lead": "Fast list parsing",
        "isPublished": true,
        "publishedAt": "2026-08-28",
        "openGraphImage": "posts/meta-only/og.jpg"
      }
      ```

      # Title

      Some body copy for word count calculation.
      """;

    var post = PostMarkdownParser.ParseMetadata(markdown, "meta-only");

    post.Should().NotBeNull();
    post!.Title.Should().Be("Metadata Only");
    post.Slug.Should().Be("meta-only");
    post.ReadingTimeMinutes.Should().Be(1);
    post.OpenGraphImage.Should().Be("posts/meta-only/og.jpg");
  }

  [Test]
  public void ParseMetadata_WhenNoMetadataOrEmptyBody_ItShouldReturnNull()
  {
    PostMarkdownParser.ParseMetadata("", "slug").Should().BeNull();
    PostMarkdownParser.ParseMetadata("# No meta", "slug").Should().BeNull();
  }

  [Test]
  public void Parse_WhenIncludePlainTextIsFalse_ItShouldRenderHtmlAndLeavePlainTextEmpty()
  {
    const string markdown = """
      ```json meta
      {
        "title": "Html Only",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28"
      }
      ```

      # Heading One

      Paragraph text here.
      """;

    var parsed = PostMarkdownParser.Parse(markdown, "html-only", includeHtml: true, includePlainText: false);

    parsed.Should().NotBeNull();
    parsed!.Post.ReadingTimeMinutes.Should().Be(1);
    parsed.HtmlContent.Should().Contain("<h1 id=\"heading-one\">Heading One</h1>");
    parsed.PlainText.Should().BeEmpty();
  }

  [Test]
  public void Parse_WhenIncludeHtmlIsFalse_ItShouldRenderPlainTextAndLeaveHtmlEmpty()
  {
    const string markdown = """
      ```json meta
      {
        "title": "PlainText Only",
        "lead": "Lead",
        "isPublished": true,
        "publishedAt": "2026-08-28"
      }
      ```

      # Heading One

      This is a [link](https://example.com).
      """;

    var parsed = PostMarkdownParser.Parse(markdown, "plain-only", includeHtml: false, includePlainText: true);

    parsed.Should().NotBeNull();
    parsed!.Post.ReadingTimeMinutes.Should().Be(1);
    parsed.HtmlContent.Should().BeEmpty();
    parsed.PlainText.Should().Contain("Heading One");
    parsed.PlainText.Should().Contain("This is a link.");
  }
}