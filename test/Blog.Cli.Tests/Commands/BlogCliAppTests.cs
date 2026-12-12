using Spectre.Console;

namespace Blog.Cli.Tests.Commands;

[TestFixture]
public class BlogCliAppTests
{
  private string _tempDir = string.Empty;
  private string _wwwrootDir = string.Empty;
  private string _postsDir = string.Empty;

  private string _emptyConfigPath = string.Empty;

  [SetUp]
  public void SetUp()
  {
    _tempDir = Path.Combine(Path.GetTempPath(), $"blog-cli-tests-{Guid.NewGuid():N}");
    _wwwrootDir = Path.Combine(_tempDir, "wwwroot");
    _postsDir = Path.Combine(_wwwrootDir, "posts");
    Directory.CreateDirectory(_postsDir);
    _emptyConfigPath = Path.Combine(_tempDir, "empty-appsettings.json");
    File.WriteAllText(_emptyConfigPath, "{}");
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
  public async Task TidCommand_WithoutPostsDir_ItShouldGenerateFreshValidTid()
  {
    var (app, output) = CreateTestApp();

    var exitCode = await app.InvokeAsync(["tid"]);

    exitCode.Should().Be(0);
    var rendered = System.Text.RegularExpressions.Regex.Replace(output.ToString(), @"\x1b\[[0-9;]*m", string.Empty);
    var match = System.Text.RegularExpressions.Regex.Match(rendered, @"\b[234567a-z]{13}\b");
    match.Success.Should().BeTrue($"expected a valid 13-character ATProto TID in output:\n{rendered}");
    AtProtoTid.IsValid(match.Value).Should().BeTrue($"'{match.Value}' should be a valid ATProto TID in output:\n{rendered}");
  }

  [Test]
  public async Task TidCommand_WithPostsDir_ItShouldRenderPostTidTable()
  {
    await WriteSamplePostAsync("hello-world", "2026-08-28");
    var (app, output) = CreateTestApp();

    var exitCode = await app.InvokeAsync(["tid", "--posts-dir", _postsDir]);

    exitCode.Should().Be(0);
    var expectedTid = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "hello-world");
    var rendered = output.ToString();
    rendered.Should().Contain("hello-world");
    rendered.Should().Contain(expectedTid);
  }

  [Test]
  public async Task SyncCommand_WhenMissingRequiredOptions_ItShouldReturnErrorExitCode()
  {
    var (app, output) = CreateTestApp(envLookup: _ => null);

    var exitCode = await app.InvokeAsync(["sync", "--config", _emptyConfigPath, "--posts-dir", _postsDir]);

    exitCode.Should().Be(1);
    output.ToString().Should().Contain("Missing required sync options");
  }

  [Test]
  public async Task SyncCommand_WhenDryRunWithMockPds_ItShouldReturnSuccessAndRenderSummary()
  {
    await WriteSamplePostAsync("sample-post", "2026-08-28");

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, "https://pds.example.com/xrpc/com.atproto.server.createSession")
      .Respond("application/json", """{"did":"did:plc:testdid","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", """{"records":[]}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"records":[]}""");

    var (app, output) = CreateTestApp(
      clientFactory: () => new AtProtoClient(mockHttp.ToHttpClient()),
      envLookup: name => name == "STANDARD_SITE_URL" ? string.Empty : null
    );

    var exitCode = await app.InvokeAsync([
      "sync",
      "--config", _emptyConfigPath,
      "--posts-dir", _postsDir,
      "--wwwroot", _wwwrootDir,
      "--pds-url", "https://pds.example.com",
      "--identifier", "stevan.bsky.social",
      "--app-password", "secret",
      "--publication-rkey", "3m2testpubrky",
      "--dry-run",
    ]);

    exitCode.Should().Be(0);
    var rendered = output.ToString();
    rendered.Should().Contain("DRY RUN");
    rendered.Should().Contain("sample-post");
    rendered.Should().Contain("Would Create");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncCommand_WhenStandardSiteUrlEnvVarIsEmpty_ItShouldFallbackToDefaultCanonicalUrl()
  {
    await WriteSamplePostAsync("default-url-post", "2026-08-28");

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, "https://pds.example.com/xrpc/com.atproto.server.createSession")
      .Respond("application/json", """{"did":"did:plc:testdid","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", """{"records":[]}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"records":[]}""");
    mockHttp
      .Expect(HttpMethod.Post, "https://pds.example.com/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent("\"url\":\"https://blog.stevanfreeborn.com\"")
      .Respond("application/json", """{"uri":"at://did:plc:testdid/site.standard.publication/3m2testpubrky","cid":"bafyreipub"}""");
    mockHttp
      .Expect(HttpMethod.Post, "https://pds.example.com/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"uri":"at://did:plc:testdid/site.standard.document/3m2docaaaaaaa","cid":"bafyreidoc"}""");

    var (app, _) = CreateTestApp(
      clientFactory: () => new AtProtoClient(mockHttp.ToHttpClient()),
      envLookup: name => name == "STANDARD_SITE_URL" ? string.Empty : null
    );

    var exitCode = await app.InvokeAsync([
      "sync",
      "--config", _emptyConfigPath,
      "--posts-dir", _postsDir,
      "--wwwroot", _wwwrootDir,
      "--pds-url", "https://pds.example.com",
      "--identifier", "stevan.bsky.social",
      "--app-password", "secret",
      "--publication-rkey", "3m2testpubrky",
    ]);

    exitCode.Should().Be(0);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task OptimizeImagesCommand_WhenDryRun_ItShouldReturnSuccessAndRenderTable()
  {
    await WriteSamplePostAsync("image-post", "2026-08-28");
    var (app, output) = CreateTestApp();

    var exitCode = await app.InvokeAsync(["optimize-images", "--posts-dir", _postsDir, "--dry-run"]);

    exitCode.Should().Be(0);
    output.ToString().Should().Contain("OG Image Optimization");
  }

  [Test]
  public async Task GenerateIconCommand_WhenValidSource_ItShouldCreateSquareIconAndReturnSuccess()
  {
    var sourcePath = Path.Combine(_wwwrootDir, "site-og.png");
    var outputPath = Path.Combine(_wwwrootDir, "site-icon.png");

    using (var bitmap = new SkiaSharp.SKBitmap(400, 200))
    using (var canvas = new SkiaSharp.SKCanvas(bitmap))
    {
      canvas.Clear(SkiaSharp.SKColors.Navy);
      using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
      using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
      await using var stream = File.OpenWrite(sourcePath);
      data.SaveTo(stream);
    }

    var (app, output) = CreateTestApp();

    var exitCode = await app.InvokeAsync(["generate-icon", "--source", sourcePath, "--output", outputPath, "--size", "128"]);

    exitCode.Should().Be(0);
    File.Exists(outputPath).Should().BeTrue();
    output.ToString().Should().Contain("128x128px");
  }

  [Test]
  public async Task SyncCommand_WhenConfiguredViaAppSettingsJson_ItShouldLoadValuesAndRespectPrecedence()
  {
    await WriteSamplePostAsync("config-post", "2026-08-28");
    var configPath = Path.Combine(_tempDir, "appsettings.json");
    await File.WriteAllTextAsync(configPath, $$"""
      {
        "StandardSite": {
          "PdsUrl": "https://pds-from-config.example.com",
          "Identifier": "config.bsky.social",
          "AppPassword": "config-password",
          "PublicationRkey": "3m2configrky2",
          "SiteUrl": "https://from-config.example.com",
          "PostsDirectory": "{{_postsDir.Replace("\\", "\\\\")}}",
          "WwwrootDirectory": "{{_wwwrootDir.Replace("\\", "\\\\")}}"
        }
      }
      """);

    using var mockHttp = new MockHttpMessageHandler();
    // Env var overrides appsettings.json PdsUrl, and CLI --site-url overrides env var & appsettings.json
    mockHttp
      .Expect(HttpMethod.Post, "https://pds-from-env.example.com/xrpc/com.atproto.server.createSession")
      .WithContent("""{"identifier":"config.bsky.social","password":"config-password"}""")
      .Respond("application/json", """{"did":"did:plc:testdid","handle":"config.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds-from-env.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", """{"records":[]}""");
    mockHttp
      .Expect(HttpMethod.Get, "https://pds-from-env.example.com/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"records":[]}""");
    mockHttp
      .Expect(HttpMethod.Post, "https://pds-from-env.example.com/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent("\"url\":\"https://from-cli.example.com\"")
      .Respond("application/json", """{"uri":"at://did:plc:testdid/site.standard.publication/3m2configrky2","cid":"bafyreipub"}""");
    mockHttp
      .Expect(HttpMethod.Post, "https://pds-from-env.example.com/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"uri":"at://did:plc:testdid/site.standard.document/3m2docaaaaaaa","cid":"bafyreidoc"}""");

    var (app, _) = CreateTestApp(
      clientFactory: () => new AtProtoClient(mockHttp.ToHttpClient()),
      envLookup: name => name switch
      {
        "STANDARD_SITE_PDS_URL" => "https://pds-from-env.example.com",
        "STANDARD_SITE_URL" => "https://from-env.example.com",
        _ => null,
      }
    );

    var exitCode = await app.InvokeAsync([
      "sync",
      "--config", configPath,
      "--site-url", "https://from-cli.example.com",
    ]);

    exitCode.Should().Be(0);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  private static (BlogCliApp app, StringWriter output) CreateTestApp(
    Func<IAtProtoClient>? clientFactory = null,
    Func<string, string?>? envLookup = null
  )
  {
    var writer = new StringWriter();
    var console = AnsiConsole.Create(new AnsiConsoleSettings
    {
      Ansi = AnsiSupport.No,
      ColorSystem = ColorSystemSupport.NoColors,
      Interactive = InteractionSupport.No,
      Out = new AnsiConsoleOutput(writer),
    });

    var app = new BlogCliApp(console, clientFactory, TimeProvider.System, envLookup);
    return (app, writer);
  }

  private async Task WriteSamplePostAsync(string slug, string publishedAt)
  {
    var dir = Path.Combine(_postsDir, slug);
    Directory.CreateDirectory(dir);
    await File.WriteAllTextAsync(Path.Combine(dir, "index.md"), $$"""
      ```json meta
      {
        "title": "Sample Post",
        "lead": "Sample lead",
        "isPublished": true,
        "publishedAt": "{{publishedAt}}"
      }
      ```

      Hello world!
      """);
  }
}