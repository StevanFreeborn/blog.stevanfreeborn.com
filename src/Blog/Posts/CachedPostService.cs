using Microsoft.Extensions.Caching.Memory;

namespace Blog.Posts;

internal sealed class CachedPostService(
  IPostService inner,
  IMemoryCache cache
) : IPostService
{
  internal const string PostsCacheKey = "Blog:Posts:All";
  private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

  private readonly IPostService _inner = inner;
  private readonly IMemoryCache _cache = cache;

  public async Task<List<Post>> GetPostsAsync()
  {
    if (_cache.TryGetValue(PostsCacheKey, out List<Post>? cached) && cached is not null)
    {
      return cached;
    }

    var posts = await _inner.GetPostsAsync();
    _cache.Set(PostsCacheKey, posts, CacheDuration);
    return posts;
  }

  public async Task<PostWithContent?> GetPostAsync(string slug)
  {
    var cacheKey = GetPostCacheKey(slug);

    if (_cache.TryGetValue(cacheKey, out PostWithContent? cached) && cached is not null)
    {
      return cached;
    }

    var post = await _inner.GetPostAsync(slug);

    if (post is not null)
    {
      _cache.Set(cacheKey, post, CacheDuration);
    }

    return post;
  }

  internal static string GetPostCacheKey(string slug) => $"Blog:Posts:Slug:{slug}";
}