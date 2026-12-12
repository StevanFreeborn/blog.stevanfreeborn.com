using System.Globalization;

using Blog.Cli.AtProto;
using Blog.Core.StandardSite;
using Blog.Posts;

namespace Blog.Cli.Sync;

public sealed class StandardSiteSyncService(
  IAtProtoClient atProtoClient,
  TimeProvider? timeProvider = null
)
{
  public const int MaxBlobBytes = 1_000_000;

  private readonly IAtProtoClient _atProtoClient = atProtoClient ?? throw new ArgumentNullException(nameof(atProtoClient));
  private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

  public async Task<StandardSiteSyncResult> SyncAsync(
    StandardSiteSyncOptions options,
    CancellationToken cancellationToken = default
  )
  {
    ArgumentNullException.ThrowIfNull(options);
    ValidateOptions(options);

    var session = await _atProtoClient.CreateSessionAsync(
      options.PdsUrl,
      options.Identifier,
      options.AppPassword,
      cancellationToken
    );

    var existingPublications = await _atProtoClient.ListRecordsAsync(
      options.PdsUrl,
      session.Did,
      StandardSiteUriBuilder.PublicationCollection,
      AtProtoJsonContext.Default.ListRecordsResponsePublicationRecord,
      cancellationToken
    );

    var existingDocuments = await _atProtoClient.ListRecordsAsync(
      options.PdsUrl,
      session.Did,
      StandardSiteUriBuilder.DocumentCollection,
      AtProtoJsonContext.Default.ListRecordsResponseDocumentRecord,
      cancellationToken
    );

    var publicationByRkey = existingPublications.ToDictionary(x => x.Rkey, StringComparer.Ordinal);
    var documentByRkey = existingDocuments.ToDictionary(x => x.Rkey, StringComparer.Ordinal);

    var (publicationUri, publicationAction, publicationIconUploaded) = await ReconcilePublicationAsync(
      options,
      session.Did,
      session.AccessJwt,
      publicationByRkey.GetValueOrDefault(options.PublicationRkey.Trim()),
      cancellationToken
    );

    var parsedPosts = await LoadPublishedPostsAsync(options.PostsDirectory, cancellationToken);
    var seenRkeys = new HashSet<string>(StringComparer.Ordinal);
    var documentResults = new List<DocumentSyncItem>(parsedPosts.Count);

    foreach (var parsedPost in parsedPosts)
    {
      var rkey = StandardSiteUriBuilder.ResolveDocumentRkey(parsedPost.Post);

      if (seenRkeys.Add(rkey) is false)
      {
        throw new InvalidOperationException(
          $"Duplicate Standard.site document rkey '{rkey}' detected for post '{parsedPost.Post.Slug}'."
        );
      }

      var result = await ReconcileDocumentAsync(
        options,
        session.Did,
        session.AccessJwt,
        publicationUri,
        rkey,
        parsedPost,
        documentByRkey.GetValueOrDefault(rkey),
        cancellationToken
      );

      documentResults.Add(result);
    }

    var orphaned = existingDocuments
      .Where(entry =>
        string.Equals(entry.Value.Site, publicationUri, StringComparison.Ordinal) &&
        seenRkeys.Contains(entry.Rkey) is false
      )
      .Select(entry => new OrphanedRecordItem(
        entry.Rkey,
        entry.Uri,
        entry.Value.Path,
        entry.Value.Title
      ))
      .ToList();

    return new StandardSiteSyncResult
    {
      Did = session.Did,
      PublicationUri = publicationUri,
      PublicationAction = publicationAction,
      PublicationIconUploaded = publicationIconUploaded,
      Documents = documentResults,
      OrphanedRecords = orphaned,
      DryRun = options.DryRun,
    };
  }

  private async Task<(string publicationUri, SyncAction action, bool iconUploaded)> ReconcilePublicationAsync(
    StandardSiteSyncOptions options,
    string did,
    string accessJwt,
    RecordEntry<PublicationRecord>? existing,
    CancellationToken cancellationToken
  )
  {
    var rkey = options.PublicationRkey.Trim();
    var publicationUri = StandardSiteUriBuilder.BuildPublicationUri(did, rkey);
    var normalizedUrl = options.SiteUrl.Trim().TrimEnd('/');
    var normalizedDescription = NormalizeOptional(options.PublicationDescription);

    BlobRef? iconBlob = null;
    string? expectedIconCid = null;
    var iconUploaded = false;

    if (string.IsNullOrWhiteSpace(options.PublicationIconPath) is false)
    {
      if (File.Exists(options.PublicationIconPath) is false)
      {
        throw new FileNotFoundException(
          $"Publication icon file was not found at '{options.PublicationIconPath}'.",
          options.PublicationIconPath
        );
      }

      var iconBytes = await File.ReadAllBytesAsync(options.PublicationIconPath, cancellationToken);

      if (iconBytes.Length > MaxBlobBytes)
      {
        throw new InvalidOperationException(
          $"Publication icon '{options.PublicationIconPath}' is {iconBytes.Length:N0} bytes, exceeding the {MaxBlobBytes:N0} byte Standard.site limit."
        );
      }

      expectedIconCid = AtProtoCid.ComputeRawCid(iconBytes);

      if (string.Equals(existing?.Value.Icon?.Ref.Link, expectedIconCid, StringComparison.Ordinal))
      {
        iconBlob = existing!.Value.Icon;
      }
      else
      {
        iconUploaded = true;

        if (options.DryRun is false)
        {
          var mimeType = GetMimeType(options.PublicationIconPath);
          iconBlob = await _atProtoClient.UploadBlobAsync(
            options.PdsUrl,
            accessJwt,
            iconBytes,
            mimeType,
            cancellationToken
          );
        }
      }
    }

    var action = ResolvePublicationAction(
      existing?.Value,
      normalizedUrl,
      options.PublicationName,
      normalizedDescription,
      expectedIconCid
    );

    if (action != SyncAction.Skipped && options.DryRun is false)
    {
      var record = new PublicationRecord
      {
        Url = normalizedUrl,
        Name = options.PublicationName,
        Description = normalizedDescription,
        Icon = iconBlob,
        Preferences = new PublicationPreferences { ShowInDiscover = true },
      };

      var request = new PutRecordRequest<PublicationRecord>
      {
        Repo = did,
        Collection = StandardSiteUriBuilder.PublicationCollection,
        Rkey = rkey,
        Record = record,
      };

      await _atProtoClient.PutRecordAsync(
        options.PdsUrl,
        accessJwt,
        request,
        AtProtoJsonContext.Default.PutRecordRequestPublicationRecord,
        cancellationToken
      );
    }

    return (publicationUri, action, iconUploaded);
  }

  private async Task<DocumentSyncItem> ReconcileDocumentAsync(
    StandardSiteSyncOptions options,
    string did,
    string accessJwt,
    string publicationUri,
    string rkey,
    ParsedPost parsedPost,
    RecordEntry<DocumentRecord>? existing,
    CancellationToken cancellationToken
  )
  {
    var post = parsedPost.Post;
    var docUri = StandardSiteUriBuilder.BuildDocumentUri(did, rkey);
    var path = $"/{post.Slug}";
    var description = NormalizeOptional(post.Lead);
    var textContent = NormalizeOptional(parsedPost.PlainText);
    var publishedAt = FormatUtcTimestamp(post.PublishedAt);

    BlobRef? coverBlob = null;
    string? expectedCoverCid = null;
    var blobUploaded = false;

    if (string.IsNullOrWhiteSpace(post.OpenGraphImage) is false)
    {
      var relativeImagePath = post.OpenGraphImage
        .TrimStart('/')
        .Replace('/', Path.DirectorySeparatorChar);
      var imagePath = Path.Combine(options.WwwrootDirectory, relativeImagePath);

      if (File.Exists(imagePath) is false)
      {
        throw new FileNotFoundException(
          $"Cover image '{post.OpenGraphImage}' for post '{post.Slug}' was not found at '{imagePath}'.",
          imagePath
        );
      }

      var imageBytes = await File.ReadAllBytesAsync(imagePath, cancellationToken);

      if (imageBytes.Length > MaxBlobBytes)
      {
        throw new InvalidOperationException(
          $"Cover image '{imagePath}' for post '{post.Slug}' is {imageBytes.Length:N0} bytes, exceeding the {MaxBlobBytes:N0} byte Standard.site limit. Run 'optimize-images' first."
        );
      }

      expectedCoverCid = AtProtoCid.ComputeRawCid(imageBytes);

      if (string.Equals(existing?.Value.CoverImage?.Ref.Link, expectedCoverCid, StringComparison.Ordinal))
      {
        coverBlob = existing!.Value.CoverImage;
      }
      else
      {
        blobUploaded = true;

        if (options.DryRun is false)
        {
          var mimeType = GetMimeType(imagePath);
          coverBlob = await _atProtoClient.UploadBlobAsync(
            options.PdsUrl,
            accessJwt,
            imageBytes,
            mimeType,
            cancellationToken
          );
        }
      }
    }

    var action = ResolveDocumentAction(
      existing?.Value,
      publicationUri,
      path,
      post.Title,
      description,
      publishedAt,
      textContent,
      expectedCoverCid
    );

    if (action != SyncAction.Skipped && options.DryRun is false)
    {
      var updatedAt = action == SyncAction.Updated
        ? FormatUtcTimestamp(_timeProvider.GetUtcNow().UtcDateTime)
        : null;

      var record = new DocumentRecord
      {
        Site = publicationUri,
        Path = path,
        Title = post.Title,
        Description = description,
        PublishedAt = publishedAt,
        UpdatedAt = updatedAt,
        TextContent = textContent,
        CoverImage = coverBlob,
      };

      var request = new PutRecordRequest<DocumentRecord>
      {
        Repo = did,
        Collection = StandardSiteUriBuilder.DocumentCollection,
        Rkey = rkey,
        Record = record,
      };

      await _atProtoClient.PutRecordAsync(
        options.PdsUrl,
        accessJwt,
        request,
        AtProtoJsonContext.Default.PutRecordRequestDocumentRecord,
        cancellationToken
      );
    }

    return new DocumentSyncItem(
      post.Slug,
      post.Title,
      rkey,
      docUri,
      action,
      blobUploaded
    );
  }

  private static async Task<List<ParsedPost>> LoadPublishedPostsAsync(
    string postsDirectory,
    CancellationToken cancellationToken
  )
  {
    if (Directory.Exists(postsDirectory) is false)
    {
      throw new DirectoryNotFoundException($"Posts directory '{postsDirectory}' does not exist.");
    }

    var parsedPosts = new List<ParsedPost>();
    var subDirectories = Directory.GetDirectories(postsDirectory);

    foreach (var subDirectory in subDirectories)
    {
      var indexPath = Path.Combine(subDirectory, "index.md");

      if (File.Exists(indexPath) is false)
      {
        continue;
      }

      var markdownText = await File.ReadAllTextAsync(indexPath, cancellationToken);
      var slug = Path.GetFileName(subDirectory);
      var parsed = PostMarkdownParser.Parse(markdownText, slug);

      if (parsed is null || parsed.Post.IsPublished is false)
      {
        continue;
      }

      parsedPosts.Add(parsed);
    }

    return [.. parsedPosts.OrderByDescending(x => x.Post.PublishedAt)];
  }

  private static SyncAction ResolvePublicationAction(
    PublicationRecord? existing,
    string url,
    string name,
    string? description,
    string? expectedIconCid
  )
  {
    if (existing is null)
    {
      return SyncAction.Created;
    }

    var matches =
      string.Equals(existing.Url, url, StringComparison.Ordinal) &&
      string.Equals(existing.Name, name, StringComparison.Ordinal) &&
      string.Equals(existing.Description, description, StringComparison.Ordinal) &&
      existing.Preferences?.ShowInDiscover is true &&
      string.Equals(existing.Icon?.Ref.Link, expectedIconCid, StringComparison.Ordinal);

    return matches ? SyncAction.Skipped : SyncAction.Updated;
  }

  private static SyncAction ResolveDocumentAction(
    DocumentRecord? existing,
    string siteUri,
    string path,
    string title,
    string? description,
    string publishedAt,
    string? textContent,
    string? expectedCoverCid
  )
  {
    if (existing is null)
    {
      return SyncAction.Created;
    }

    var matches =
      string.Equals(existing.Site, siteUri, StringComparison.Ordinal) &&
      string.Equals(existing.Path, path, StringComparison.Ordinal) &&
      string.Equals(existing.Title, title, StringComparison.Ordinal) &&
      string.Equals(existing.Description, description, StringComparison.Ordinal) &&
      AreTimestampsEqual(existing.PublishedAt, publishedAt) &&
      string.Equals(existing.TextContent, textContent, StringComparison.Ordinal) &&
      string.Equals(existing.CoverImage?.Ref.Link, expectedCoverCid, StringComparison.Ordinal);

    return matches ? SyncAction.Skipped : SyncAction.Updated;
  }

  private static bool AreTimestampsEqual(string? existingTimestamp, string expectedTimestamp)
  {
    if (string.Equals(existingTimestamp, expectedTimestamp, StringComparison.Ordinal))
    {
      return true;
    }

    if (
      DateTimeOffset.TryParse(existingTimestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var left) &&
      DateTimeOffset.TryParse(expectedTimestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var right)
    )
    {
      return left.UtcDateTime == right.UtcDateTime;
    }

    return false;
  }

  private static string FormatUtcTimestamp(DateTime dateTime)
  {
    var utc = dateTime.Kind == DateTimeKind.Unspecified
      ? DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
      : dateTime.ToUniversalTime();

    return utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
  }

  private static string? NormalizeOptional(string? value) =>
    string.IsNullOrWhiteSpace(value) ? null : value.Trim();

  private static string GetMimeType(string filePath)
  {
    var extension = Path.GetExtension(filePath).ToLowerInvariant();

    return extension switch
    {
      ".jpg" or ".jpeg" => "image/jpeg",
      ".png" => "image/png",
      ".webp" => "image/webp",
      _ => throw new InvalidOperationException($"Unsupported image format '{extension}' for '{filePath}'."),
    };
  }

  private static void ValidateOptions(StandardSiteSyncOptions options)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(options.PdsUrl);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.Identifier);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.AppPassword);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.SiteUrl);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.PublicationRkey);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.PublicationName);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.PostsDirectory);
    ArgumentException.ThrowIfNullOrWhiteSpace(options.WwwrootDirectory);
  }
}