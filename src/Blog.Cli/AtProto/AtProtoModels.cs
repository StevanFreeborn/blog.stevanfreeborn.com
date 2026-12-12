using System.Text.Json.Serialization;

namespace Blog.Cli.AtProto;

public sealed record CreateSessionRequest(string Identifier, string Password);

public sealed record CreateSessionResponse
{
  public string Did { get; init; } = string.Empty;
  public string Handle { get; init; } = string.Empty;
  public string AccessJwt { get; init; } = string.Empty;
  public string RefreshJwt { get; init; } = string.Empty;
}

public sealed record BlobLink
{
  [JsonPropertyName("$link")]
  public string Link { get; init; } = string.Empty;
}

public sealed record BlobRef
{
  [JsonPropertyName("$type")]
  public string Type { get; init; } = "blob";

  public BlobLink Ref { get; init; } = new();
  public string MimeType { get; init; } = string.Empty;
  public long Size { get; init; }
}

public sealed record UploadBlobResponse
{
  public BlobRef Blob { get; init; } = new();
}

public sealed record PublicationPreferences
{
  public bool ShowInDiscover { get; init; } = true;
}

public sealed record PublicationRecord
{
  [JsonPropertyName("$type")]
  public string Type { get; init; } = "site.standard.publication";

  public string Url { get; init; } = string.Empty;
  public string Name { get; init; } = string.Empty;
  public string? Description { get; init; }
  public BlobRef? Icon { get; init; }
  public PublicationPreferences? Preferences { get; init; }
}

public sealed record DocumentRecord
{
  [JsonPropertyName("$type")]
  public string Type { get; init; } = "site.standard.document";

  public string Site { get; init; } = string.Empty;
  public string? Path { get; init; }
  public string Title { get; init; } = string.Empty;
  public string? Description { get; init; }
  public string PublishedAt { get; init; } = string.Empty;
  public string? UpdatedAt { get; init; }
  public string? TextContent { get; init; }
  public BlobRef? CoverImage { get; init; }
}

public sealed record RecordEntry<TRecord>
{
  public string Uri { get; init; } = string.Empty;
  public string Cid { get; init; } = string.Empty;
  public TRecord Value { get; init; } = default!;

  [JsonIgnore]
  public string Rkey => Uri.Split('/').LastOrDefault() ?? string.Empty;
}

public sealed record ListRecordsResponse<TRecord>
{
  public List<RecordEntry<TRecord>> Records { get; init; } = [];
  public string? Cursor { get; init; }
}

public sealed record PutRecordRequest<TRecord>
{
  public string Repo { get; init; } = string.Empty;
  public string Collection { get; init; } = string.Empty;
  public string Rkey { get; init; } = string.Empty;
  public TRecord Record { get; init; } = default!;
}

public sealed record PutRecordResponse
{
  public string Uri { get; init; } = string.Empty;
  public string Cid { get; init; } = string.Empty;
}