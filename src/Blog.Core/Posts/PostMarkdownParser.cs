using System.Text.Json;
using System.Text.RegularExpressions;

using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Blog.Posts;

public static partial class PostMarkdownParser
{
  private const string MetaFence = "meta";

  private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder()
    .UseAdvancedExtensions()
    .Build();

  [GeneratedRegex("<[^>]+>")]
  private static partial Regex HtmlTagRegex();

  public static Post? ParseMetadata(string markdownText, string slug)
  {
    return Parse(markdownText, slug, includeHtml: false, includePlainText: false)?.Post;
  }

  public static ParsedPost? Parse(
    string markdownText,
    string slug,
    bool includeHtml = true,
    bool includePlainText = true
  )
  {
    if (string.IsNullOrWhiteSpace(markdownText))
    {
      return null;
    }

    var document = Markdown.Parse(markdownText, MarkdownPipeline);
    var postMetadata = document
      .OfType<FencedCodeBlock>()
      .FirstOrDefault(block =>
        block.Arguments is not null &&
        block.Arguments.Contains(MetaFence)
      );

    if (postMetadata is not null)
    {
      document.Remove(postMetadata);
    }

    var metaContent = postMetadata?.Lines.ToString();

    if (string.IsNullOrWhiteSpace(metaContent) || document.Count is 0)
    {
      return null;
    }

    var post = JsonSerializer.Deserialize(metaContent, PostJsonContext.Default.Post);

    if (post is null)
    {
      return null;
    }

    var html = includeHtml ? document.ToHtml(MarkdownPipeline) : string.Empty;
    string? plainText = null;

    if (includePlainText || includeHtml is false)
    {
      plainText = RenderPlainText(document);
    }

    var readingTimeMinutes = plainText is not null
      ? CalculateReadingTimeMinutesFromPlainText(plainText)
      : CalculateReadingTimeMinutes(html);

    var finalPost = post with
    {
      Slug = slug,
      ReadingTimeMinutes = readingTimeMinutes,
    };

    return new ParsedPost(
      finalPost,
      html,
      includePlainText ? plainText! : string.Empty
    );
  }

  private static string RenderPlainText(MarkdownDocument document)
  {
    using var writer = new StringWriter();
    var renderer = new HtmlRenderer(writer)
    {
      EnableHtmlForBlock = false,
      EnableHtmlForInline = false,
      EnableHtmlEscape = false,
    };

    MarkdownPipeline.Setup(renderer);
    renderer.Render(document);
    writer.Flush();

    return writer.ToString().Trim();
  }

  private static int CalculateReadingTimeMinutes(string html)
  {
    var plainText = HtmlTagRegex().Replace(html, " ");
    return CalculateReadingTimeMinutesFromPlainText(plainText);
  }

  private static int CalculateReadingTimeMinutesFromPlainText(string plainText)
  {
    var wordCount = plainText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    return Math.Max(1, (int)Math.Ceiling(wordCount / 225.0));
  }
}