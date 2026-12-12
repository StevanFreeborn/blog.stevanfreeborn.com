namespace Blog.Cli.Sync;

public enum SyncAction
{
  Created,
  Updated,
  Skipped,
}

public sealed record DocumentSyncItem(
  string Slug,
  string Title,
  string Rkey,
  string Uri,
  SyncAction Action,
  bool BlobUploaded
);

public sealed record OrphanedRecordItem(
  string Rkey,
  string Uri,
  string? Path,
  string? Title
);

public sealed record StandardSiteSyncResult
{
  public string Did { get; init; } = string.Empty;
  public string PublicationUri { get; init; } = string.Empty;
  public SyncAction PublicationAction { get; init; }
  public bool PublicationIconUploaded { get; init; }
  public List<DocumentSyncItem> Documents { get; init; } = [];
  public List<OrphanedRecordItem> OrphanedRecords { get; init; } = [];
  public bool DryRun { get; init; }
}