using Blog.Posts;

namespace Blog.Core.StandardSite;

public static class StandardSiteUriBuilder
{
  public const string PublicationCollection = "site.standard.publication";
  public const string DocumentCollection = "site.standard.document";

  public static string ResolveDocumentRkey(Post post)
  {
    ArgumentNullException.ThrowIfNull(post);

    return string.IsNullOrWhiteSpace(post.StandardDocumentRkey) is false
      ? post.StandardDocumentRkey.Trim()
      : AtProtoTid.FromPost(post.PublishedAt, post.Slug);
  }

  public static string BuildPublicationUri(string did, string rkey)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(did);
    ArgumentException.ThrowIfNullOrWhiteSpace(rkey);

    return $"at://{did.Trim()}/{PublicationCollection}/{rkey.Trim()}";
  }

  public static string BuildDocumentUri(string did, string rkey)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(did);
    ArgumentException.ThrowIfNullOrWhiteSpace(rkey);

    return $"at://{did.Trim()}/{DocumentCollection}/{rkey.Trim()}";
  }

  public static string? TryBuildPublicationUri(StandardSiteOptions options)
  {
    ArgumentNullException.ThrowIfNull(options);

    return options.IsConfigured
      ? BuildPublicationUri(options.Did, options.PublicationRkey)
      : null;
  }

  public static string? TryBuildDocumentUri(StandardSiteOptions options, Post post)
  {
    ArgumentNullException.ThrowIfNull(options);
    ArgumentNullException.ThrowIfNull(post);

    if (string.IsNullOrWhiteSpace(options.Did))
    {
      return null;
    }

    var rkey = ResolveDocumentRkey(post);
    return BuildDocumentUri(options.Did, rkey);
  }
}