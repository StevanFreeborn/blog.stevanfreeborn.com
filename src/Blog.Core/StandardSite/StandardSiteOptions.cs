namespace Blog.Core.StandardSite;

public sealed class StandardSiteOptions
{
  public const string SectionName = "StandardSite";

  public string Did { get; set; } = string.Empty;
  public string PublicationRkey { get; set; } = string.Empty;
  public string SiteUrl { get; set; } = string.Empty;

  public bool IsConfigured =>
    string.IsNullOrWhiteSpace(Did) is false &&
    Did.Trim().StartsWith("did:", StringComparison.Ordinal) &&
    AtProtoTid.IsValid(PublicationRkey?.Trim());
}