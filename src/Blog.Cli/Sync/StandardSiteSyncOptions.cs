namespace Blog.Cli.Sync;

public sealed record StandardSiteSyncOptions
{
  public string PdsUrl { get; init; } = string.Empty;
  public string Identifier { get; init; } = string.Empty;
  public string AppPassword { get; init; } = string.Empty;
  public string SiteUrl { get; init; } = string.Empty;
  public string PublicationRkey { get; init; } = string.Empty;
  public string PublicationName { get; init; } = "journal";
  public string PublicationDescription { get; init; } = "A blog by Stevan Freeborn";
  public string? PublicationIconPath { get; init; }
  public string PostsDirectory { get; init; } = string.Empty;
  public string WwwrootDirectory { get; init; } = string.Empty;
  public bool DryRun { get; init; }
}