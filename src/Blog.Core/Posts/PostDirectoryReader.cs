namespace Blog.Posts;

public sealed record PostFileEntry(
  string Slug,
  string IndexPath,
  ParsedPost ParsedPost
);

public static class PostDirectoryReader
{
  private const string IndexFile = "index.md";

  public static async Task<List<PostFileEntry>> ReadPostsAsync(
    string postsDirectory,
    bool includeUnpublished = false,
    bool includeHtml = true,
    bool includePlainText = true,
    CancellationToken cancellationToken = default
  )
  {
    if (Directory.Exists(postsDirectory) is false)
    {
      throw new DirectoryNotFoundException($"Posts directory '{postsDirectory}' does not exist.");
    }

    var entries = new List<PostFileEntry>();
    var subDirectories = Directory
      .GetDirectories(postsDirectory)
      .OrderBy(path => path, StringComparer.Ordinal);

    foreach (var subDirectory in subDirectories)
    {
      var indexPath = Path.Combine(subDirectory, IndexFile);

      if (File.Exists(indexPath) is false)
      {
        continue;
      }

      var markdownText = await File.ReadAllTextAsync(indexPath, cancellationToken);
      var slug = Path.GetFileName(subDirectory);
      var parsed = PostMarkdownParser.Parse(
        markdownText,
        slug,
        includeHtml: includeHtml,
        includePlainText: includePlainText
      );

      if (parsed is null)
      {
        continue;
      }

      if (includeUnpublished is false && parsed.Post.IsPublished is false)
      {
        continue;
      }

      entries.Add(new PostFileEntry(slug, indexPath, parsed));
    }

    return
    [
      .. entries
        .OrderByDescending(entry => entry.ParsedPost.Post.PublishedAt)
        .ThenBy(entry => entry.Slug, StringComparer.Ordinal),
    ];
  }
}