namespace Blog.Posts;

class FilePostService(
  IOptions<FilePostServiceOptions> options,
  IFileSystem fileSystem,
  ILogger<FilePostService> logger
) : IPostService
{
  private const string IndexFile = "index.md";

  private readonly FilePostServiceOptions _options = options.Value;
  private readonly IFileSystem _fileSystem = fileSystem;
  private readonly ILogger<FilePostService> _logger = logger;

  public async Task<List<Post>> GetPostsAsync()
  {
    var posts = new List<Post>();

    if (_fileSystem.Directory.Exists(_options.PostsDirectory) is false)
    {
      return posts;
    }

    var subDirectories = _fileSystem.Directory.GetDirectories(_options.PostsDirectory);

    if (subDirectories.Length is 0)
    {
      return posts;
    }

    foreach (var subDirectory in subDirectories)
    {
      try
      {
        var indexFilePath = _fileSystem.Path.Combine(subDirectory, IndexFile);

        if (_fileSystem.File.Exists(indexFilePath) is false)
        {
          continue;
        }

        var postText = await _fileSystem.File.ReadAllTextAsync(indexFilePath);
        var post = PostMarkdownParser.ParseMetadata(postText, string.Empty);

        if (post is null || post.IsPublished is false)
        {
          continue;
        }

        var finalPost = post with
        {
          Slug = _fileSystem.Path.GetFileName(subDirectory),
        };

        posts.Add(finalPost);
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Error while processing post in {SubDirectory}", subDirectory);
      }
    }

    return [.. posts.OrderByDescending(x => x.PublishedAt)];
  }

  public async Task<PostWithContent?> GetPostAsync(string slug)
  {
    try
    {
      var postPath = _fileSystem.Path.Combine(_options.PostsDirectory, slug, IndexFile);

      if (_fileSystem.File.Exists(postPath) is false)
      {
        return null;
      }

      var postText = await _fileSystem.File.ReadAllTextAsync(postPath);
      var parsedPost = PostMarkdownParser.Parse(
        postText,
        slug,
        includeHtml: true,
        includePlainText: false
      );

      if (parsedPost is null || parsedPost.Post.IsPublished is false)
      {
        return null;
      }

      return new PostWithContent
      {
        Title = parsedPost.Post.Title,
        Lead = parsedPost.Post.Lead,
        IsPublished = parsedPost.Post.IsPublished,
        PublishedAt = parsedPost.Post.PublishedAt,
        Slug = parsedPost.Post.Slug,
        OpenGraphImage = parsedPost.Post.OpenGraphImage,
        ReadingTimeMinutes = parsedPost.Post.ReadingTimeMinutes,
        StandardDocumentRkey = parsedPost.Post.StandardDocumentRkey,
        Content = parsedPost.HtmlContent,
      };
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error while getting post {Slug}", slug);
      return null;
    }
  }
}