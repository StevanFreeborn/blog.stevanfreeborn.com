namespace Blog.Core.StandardSite;

public sealed class StandardSiteOptions
{
  public const string SectionName = "StandardSite";

  public string Did { get; set; } = string.Empty;
  public string PublicationRkey { get; set; } = string.Empty;

  public bool IsConfigured =>
    string.IsNullOrWhiteSpace(Did) is false &&
    string.IsNullOrWhiteSpace(PublicationRkey) is false;
}