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
        "standardDocumentRkey": "3m2customrkey2"
      }
      ```

      Body text
      """;

    var parsed = PostMarkdownParser.Parse(markdown, "pinned-post");

    parsed.Should().NotBeNull();
    parsed!.Post.StandardDocumentRkey.Should().Be("3m2customrkey2");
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
}