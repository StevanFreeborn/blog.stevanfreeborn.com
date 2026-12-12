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
    string? baseDirectory = null,
    string? currentDirectory = null
  )
  {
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

      return ReadSettings(fullExplicitPath) ?? new StandardSiteCliSettings();
    }

    var effectiveCurrentDirectory = currentDirectory ?? Directory.GetCurrentDirectory();
    var effectiveBaseDirectory = baseDirectory ?? AppContext.BaseDirectory;

    var candidates = new[]
    {
      Path.Combine(effectiveCurrentDirectory, "src", "Blog.Cli", "appsettings.json"),
      Path.Combine(effectiveBaseDirectory, "appsettings.json"),
      Path.Combine(effectiveCurrentDirectory, "appsettings.json"),
    };

    foreach (var candidate in candidates)
    {
      if (File.Exists(candidate) is false)
      {
        continue;
      }

      var settings = ReadSettings(candidate);

      if (settings is not null)
      {
        return settings;
      }
    }

    return new StandardSiteCliSettings();
  }

  private static StandardSiteCliSettings? ReadSettings(string path)
  {
    var json = File.ReadAllText(path);
    var parsed = JsonSerializer.Deserialize(json, CliConfigJsonContext.Default.CliAppSettings);
    return parsed?.StandardSite;
  }
}