using System.Globalization;
using System.Text;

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
  public const int MaxTitleGraphemes = 500;
  public const int MaxTitleBytes = 5_000;
  public const int MaxDescriptionGraphemes = 3_000;
  public const int MaxDescriptionBytes = 30_000;

  private readonly IAtProtoClient _atProtoClient = atProtoClient ?? throw new ArgumentNullException(nameof(atProtoClient));
  private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

  public async Task<StandardSiteSyncResult> SyncAsync(
    StandardSiteSyncOptions options,
    CancellationToken cancellationToken = default
  )
  {
    ArgumentNullException.ThrowIfNull(options);

    var plan = await PrepareSyncPlanAsync(options, cancellationToken);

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
      plan.PublicationIcon,
      publicationByRkey.GetValueOrDefault(plan.PublicationRkey),
      cancellationToken
    );

    var documentResults = new List<DocumentSyncItem>(plan.Documents.Count);
    var localRkeys = new HashSet<string>(plan.Documents.Count, StringComparer.Ordinal);

    foreach (var docPlan in plan.Documents)
    {
      localRkeys.Add(docPlan.Rkey);

      var result = await ReconcileDocumentAsync(
        options,
        session.Did,
        session.AccessJwt,
        publicationUri,
        docPlan,
        documentByRkey.GetValueOrDefault(docPlan.Rkey),
        cancellationToken
      );

      documentResults.Add(result);
    }

    var orphaned = existingDocuments
      .Where(entry =>
        string.Equals(entry.Value.Site, publicationUri, StringComparison.Ordinal) &&
        localRkeys.Contains(entry.Rkey) is false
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

  private static async Task<PreparedSyncPlan> PrepareSyncPlanAsync(
    StandardSiteSyncOptions options,
    CancellationToken cancellationToken
  )
  {
    ValidateOptions(options);

    var publicationRkey = options.PublicationRkey.Trim();

    if (AtProtoTid.IsValid(publicationRkey) is false)
    {
      throw new FormatException(
        $"Invalid publication rkey '{options.PublicationRkey}'. Expected a 13-character ATProto TID."
      );
    }

    ValidateLexiconString(options.PublicationName, MaxTitleGraphemes, MaxTitleBytes, "publication name");

    if (string.IsNullOrWhiteSpace(options.PublicationDescription) is false)
    {
      ValidateLexiconString(
        options.PublicationDescription.Trim(),
        MaxDescriptionGraphemes,
        MaxDescriptionBytes,
        "publication description"
      );
    }

    PreparedBlob? publicationIcon = null;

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

      var iconMimeType = GetMimeType(options.PublicationIconPath);
      var iconCid = AtProtoCid.ComputeRawCid(iconBytes);
      publicationIcon = new PreparedBlob(iconBytes, iconMimeType, iconCid);
    }

    var parsedPosts = await LoadPublishedPostsAsync(options.PostsDirectory, cancellationToken);
    var seenRkeys = new HashSet<string>(StringComparer.Ordinal);
    var documents = new List<PreparedDocument>(parsedPosts.Count);

    foreach (var parsedPost in parsedPosts)
    {
      var post = parsedPost.Post;
      var rkey = StandardSiteUriBuilder.ResolveDocumentRkey(post);

      if (seenRkeys.Add(rkey) is false)
      {
        throw new InvalidOperationException(
          $"Duplicate Standard.site document rkey '{rkey}' detected for post '{post.Slug}'."
        );
      }

      ValidateLexiconString(post.Title, MaxTitleGraphemes, MaxTitleBytes, $"title for post '{post.Slug}'");

      if (string.IsNullOrWhiteSpace(post.Lead) is false)
      {
        ValidateLexiconString(post.Lead.Trim(), MaxDescriptionGraphemes, MaxDescriptionBytes, $"description for post '{post.Slug}'");
      }

      PreparedBlob? coverImage = null;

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

        var mimeType = GetMimeType(imagePath);
        var cid = AtProtoCid.ComputeRawCid(imageBytes);
        coverImage = new PreparedBlob(imageBytes, mimeType, cid);
      }

      documents.Add(new PreparedDocument(rkey, parsedPost, coverImage));
    }

    return new PreparedSyncPlan(publicationRkey, publicationIcon, documents);
  }

  private async Task<(string publicationUri, SyncAction action, bool iconUploaded)> ReconcilePublicationAsync(
    StandardSiteSyncOptions options,
    string did,
    string accessJwt,
    PreparedBlob? preparedIcon,
    RecordEntry<PublicationRecord>? existing,
    CancellationToken cancellationToken
  )
  {
    var rkey = options.PublicationRkey.Trim();
    var publicationUri = StandardSiteUriBuilder.BuildPublicationUri(did, rkey);
    var normalizedUrl = options.SiteUrl.Trim().TrimEnd('/');
    var normalizedDescription = NormalizeOptional(options.PublicationDescription);

    BlobRef? iconBlob = existing?.Value.Icon;
    string? expectedIconCid = existing?.Value.Icon?.Ref.Link;
    var iconUploaded = false;

    if (preparedIcon is not null)
    {
      expectedIconCid = preparedIcon.Cid;

      if (string.Equals(existing?.Value.Icon?.Ref.Link, preparedIcon.Cid, StringComparison.Ordinal))
      {
        iconBlob = existing!.Value.Icon;
      }
      else
      {
        iconUploaded = true;
        iconBlob = null;

        if (options.DryRun is false)
        {
          iconBlob = await _atProtoClient.UploadBlobAsync(
            options.PdsUrl,
            accessJwt,
            preparedIcon.Bytes,
            preparedIcon.MimeType,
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
    PreparedDocument docPlan,
    RecordEntry<DocumentRecord>? existing,
    CancellationToken cancellationToken
  )
  {
    var parsedPost = docPlan.ParsedPost;
    var post = parsedPost.Post;
    var rkey = docPlan.Rkey;
    var docUri = StandardSiteUriBuilder.BuildDocumentUri(did, rkey);
    var path = $"/{post.Slug}";
    var description = NormalizeOptional(post.Lead);
    var textContent = NormalizeOptional(parsedPost.PlainText);
    var publishedAt = FormatUtcTimestamp(post.PublishedAt);

    BlobRef? coverBlob = null;
    string? expectedCoverCid = null;
    var blobUploaded = false;

    if (docPlan.CoverImage is not null)
    {
      expectedCoverCid = docPlan.CoverImage.Cid;

      if (string.Equals(existing?.Value.CoverImage?.Ref.Link, docPlan.CoverImage.Cid, StringComparison.Ordinal))
      {
        coverBlob = existing!.Value.CoverImage;
      }
      else
      {
        blobUploaded = true;

        if (options.DryRun is false)
        {
          coverBlob = await _atProtoClient.UploadBlobAsync(
            options.PdsUrl,
            accessJwt,
            docPlan.CoverImage.Bytes,
            docPlan.CoverImage.MimeType,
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
      var parsed = PostMarkdownParser.Parse(
        markdownText,
        slug,
        includeHtml: false,
        includePlainText: true
      );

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

  private static void ValidateLexiconString(
    string value,
    int maxGraphemes,
    int maxUtf8Bytes,
    string fieldName
  )
  {
    var graphemeCount = new StringInfo(value).LengthInTextElements;

    if (graphemeCount > maxGraphemes)
    {
      throw new InvalidOperationException(
        $"Standard.site {fieldName} is {graphemeCount} graphemes, exceeding the lexicon limit of {maxGraphemes} graphemes."
      );
    }

    var byteCount = Encoding.UTF8.GetByteCount(value);

    if (byteCount > maxUtf8Bytes)
    {
      throw new InvalidOperationException(
        $"Standard.site {fieldName} is {byteCount} UTF-8 bytes, exceeding the lexicon limit of {maxUtf8Bytes} bytes."
      );
    }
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

  private sealed record PreparedBlob(byte[] Bytes, string MimeType, string Cid);
  private sealed record PreparedDocument(string Rkey, ParsedPost ParsedPost, PreparedBlob? CoverImage);
  private sealed record PreparedSyncPlan(
    string PublicationRkey,
    PreparedBlob? PublicationIcon,
    List<PreparedDocument> Documents
  );
}