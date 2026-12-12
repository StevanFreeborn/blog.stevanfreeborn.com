using Blog.Posts;

namespace Blog.Core.StandardSite;

public static class StandardSiteUriBuilder
{
  public const string PublicationCollection = "site.standard.publication";
  public const string DocumentCollection = "site.standard.document";

  public static string ResolveDocumentRkey(Post post)
  {
    ArgumentNullException.ThrowIfNull(post);

    if (string.IsNullOrWhiteSpace(post.StandardDocumentRkey) is false)
    {
      var trimmed = post.StandardDocumentRkey.Trim();

      if (AtProtoTid.IsValid(trimmed) is false)
      {
        throw new FormatException(
          $"Invalid StandardDocumentRkey '{post.StandardDocumentRkey}' for post '{post.Slug}'. Expected a 13-character ATProto TID."
        );
      }

      return trimmed;
    }

    return AtProtoTid.FromPost(post.PublishedAt, post.Slug);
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

    if (options.IsConfigured is false)
    {
      return null;
    }

    var rkey = ResolveDocumentRkey(post);
    return BuildDocumentUri(options.Did, rkey);
  }

  public static string? TryBuildCanonicalUrl(StandardSiteOptions options, string? path = null)
  {
    ArgumentNullException.ThrowIfNull(options);

    if (string.IsNullOrWhiteSpace(options.SiteUrl))
    {
      return null;
    }

    var trimmedSiteUrl = options.SiteUrl.Trim();

    if (
      Uri.TryCreate(trimmedSiteUrl, UriKind.Absolute, out var uri) is false ||
      (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
    )
    {
      return null;
    }

    var baseUrl = trimmedSiteUrl.TrimEnd('/');
    var trimmedPath = path?.Trim('/');

    return string.IsNullOrWhiteSpace(trimmedPath)
      ? $"{baseUrl}/"
      : $"{baseUrl}/{trimmedPath}";
  }
}