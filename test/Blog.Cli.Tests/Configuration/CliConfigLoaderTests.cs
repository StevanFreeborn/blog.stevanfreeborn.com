using Blog.Cli.Configuration;

namespace Blog.Cli.Tests.Configuration;

[TestFixture]
public class CliConfigLoaderTests
{
  private string _tempDir = string.Empty;

  [SetUp]
  public void SetUp()
  {
    _tempDir = Path.Combine(Path.GetTempPath(), $"blog-cli-config-tests-{Guid.NewGuid():N}");
    Directory.CreateDirectory(_tempDir);
  }

  [TearDown]
  public void TearDown()
  {
    if (Directory.Exists(_tempDir))
    {
      Directory.Delete(_tempDir, recursive: true);
    }
  }

  [Test]
  public async Task Load_WhenExplicitConfigExists_ItShouldDeserializeStandardSiteSettings()
  {
    var configPath = Path.Combine(_tempDir, "appsettings.json");
    await File.WriteAllTextAsync(configPath, """
      {
        // Supports comments and trailing commas
        "StandardSite": {
          "PdsUrl": "https://pds.example.com",
          "Identifier": "stevan.bsky.social",
          "AppPassword": "app-password",
          "PublicationRkey": "3m2testpubrkey",
          "SiteUrl": "https://blog.stevanfreeborn.com",
          "PublicationName": "journal",
          "PublicationDescription": "A blog by Stevan Freeborn",
          "PublicationIconPath": "src/Blog/wwwroot/site-icon.png",
          "PostsDirectory": "src/Blog/wwwroot/posts",
          "WwwrootDirectory": "src/Blog/wwwroot",
        }
      }
      """);

    var settings = CliConfigLoader.Load(configPath);

    settings.PdsUrl.Should().Be("https://pds.example.com");
    settings.Identifier.Should().Be("stevan.bsky.social");
    settings.AppPassword.Should().Be("app-password");
    settings.PublicationRkey.Should().Be("3m2testpubrkey");
    settings.SiteUrl.Should().Be("https://blog.stevanfreeborn.com");
    settings.PublicationName.Should().Be("journal");
    settings.PublicationDescription.Should().Be("A blog by Stevan Freeborn");
    settings.PublicationIconPath.Should().Be("src/Blog/wwwroot/site-icon.png");
    settings.PostsDirectory.Should().Be("src/Blog/wwwroot/posts");
    settings.WwwrootDirectory.Should().Be("src/Blog/wwwroot");
  }

  [Test]
  public void Load_WhenExplicitConfigIsMissing_ItShouldThrowFileNotFoundException()
  {
    var missingPath = Path.Combine(_tempDir, "missing.json");

    var act = () => CliConfigLoader.Load(missingPath);

    act.Should().Throw<FileNotFoundException>();
  }

  [Test]
  public void Load_WhenNoDefaultConfigExists_ItShouldReturnEmptySettings()
  {
    var originalCwd = Directory.GetCurrentDirectory();

    try
    {
      Directory.SetCurrentDirectory(_tempDir);
      var settings = CliConfigLoader.Load(explicitConfigPath: null, baseDirectory: _tempDir);

      settings.Should().NotBeNull();
      settings.PdsUrl.Should().BeNull();
      settings.AppPassword.Should().BeNull();
    }
    finally
    {
      Directory.SetCurrentDirectory(originalCwd);
    }
  }
}