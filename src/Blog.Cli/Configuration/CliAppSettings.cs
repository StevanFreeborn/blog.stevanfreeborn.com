using System.Text.Json;
using System.Text.Json.Serialization;

namespace Blog.Cli.Configuration;

public sealed record CliAppSettings
{
  public StandardSiteCliSettings? StandardSite { get; init; }
}

public sealed record StandardSiteCliSettings
{
  public string? PdsUrl { get; init; }
  public string? Identifier { get; init; }
  public string? AppPassword { get; init; }
  public string? PublicationRkey { get; init; }
  public string? SiteUrl { get; init; }
  public string? PublicationName { get; init; }
  public string? PublicationDescription { get; init; }
  public string? PublicationIconPath { get; init; }
  public string? PostsDirectory { get; init; }
  public string? WwwrootDirectory { get; init; }
}

[JsonSourceGenerationOptions(
  PropertyNameCaseInsensitive = true,
  AllowTrailingCommas = true,
  ReadCommentHandling = JsonCommentHandling.Skip
)]
[JsonSerializable(typeof(CliAppSettings))]
internal sealed partial class CliConfigJsonContext : JsonSerializerContext
{
}

public static class CliConfigLoader
{
  public static StandardSiteCliSettings Load(
    string? explicitConfigPath = null,
    string? baseDirectory = null
  )
  {
    string? resolvedPath = null;

    if (string.IsNullOrWhiteSpace(explicitConfigPath) is false)
    {
      var fullExplicitPath = Path.GetFullPath(explicitConfigPath);

      if (File.Exists(fullExplicitPath) is false)
      {
        throw new FileNotFoundException(
          $"Configuration file was not found at '{fullExplicitPath}'.",
          fullExplicitPath
        );
      }

      resolvedPath = fullExplicitPath;
    }
    else
    {
      var candidates = new[]
      {
        Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"),
        Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "appsettings.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "src", "Blog.Cli", "appsettings.json"),
      };

      resolvedPath = candidates.FirstOrDefault(File.Exists);
    }

    if (resolvedPath is null)
    {
      return new StandardSiteCliSettings();
    }

    var json = File.ReadAllText(resolvedPath);
    var parsed = JsonSerializer.Deserialize(json, CliConfigJsonContext.Default.CliAppSettings);
    return parsed?.StandardSite ?? new StandardSiteCliSettings();
  }
}