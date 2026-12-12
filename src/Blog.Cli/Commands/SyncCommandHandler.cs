using System.CommandLine;

using Blog.Cli.AtProto;
using Blog.Cli.Configuration;
using Blog.Cli.Sync;

using Spectre.Console;

namespace Blog.Cli.Commands;

internal sealed class SyncCommandHandler(
  CliConsoleRenderer renderer,
  Func<IAtProtoClient>? atProtoClientFactory,
  TimeProvider timeProvider,
  Func<string, string?> getEnvironmentVariable
)
{
  private readonly CliConsoleRenderer _renderer = renderer;
  private readonly Func<IAtProtoClient>? _atProtoClientFactory = atProtoClientFactory;
  private readonly TimeProvider _timeProvider = timeProvider;
  private readonly Func<string, string?> _getEnvironmentVariable = getEnvironmentVariable;

  public Command BuildCommand()
  {
    var configOption = new Option<string?>("--config")
    {
      Description = "Optional path to appsettings.json configuration file.",
    };

    var postsDirOption = new Option<string?>("--posts-dir")
    {
      Description = "Path to the posts directory.",
    };

    var wwwrootOption = new Option<string?>("--wwwroot")
    {
      Description = "Path to wwwroot directory (defaults to parent of --posts-dir).",
    };

    var pdsUrlOption = new Option<string?>("--pds-url")
    {
      Description = "ATProto PDS URL (or STANDARD_SITE_PDS_URL).",
    };

    var identifierOption = new Option<string?>("--identifier")
    {
      Description = "ATProto handle or DID (or STANDARD_SITE_IDENTIFIER).",
    };

    var appPasswordOption = new Option<string?>("--app-password")
    {
      Description = "ATProto app password (or STANDARD_SITE_APP_PASSWORD).",
    };

    var siteUrlOption = new Option<string?>("--site-url")
    {
      Description = "Canonical publication URL (or STANDARD_SITE_URL).",
    };

    var publicationRkeyOption = new Option<string?>("--publication-rkey")
    {
      Description = "ATProto record key for site.standard.publication (or STANDARD_SITE_PUBLICATION_RKEY).",
    };

    var publicationNameOption = new Option<string?>("--publication-name")
    {
      Description = "Publication display name.",
    };

    var publicationDescriptionOption = new Option<string?>("--publication-description")
    {
      Description = "Publication description.",
    };

    var publicationIconOption = new Option<string?>("--publication-icon")
    {
      Description = "Optional path to publication icon image (<= 1 MB).",
    };

    var dryRunOption = new Option<bool>("--dry-run")
    {
      Description = "Preview changes without uploading blobs or writing records to PDS.",
    };

    var command = new Command("sync", "Synchronize publication and published posts to your ATProto PDS.")
    {
      configOption,
      postsDirOption,
      wwwrootOption,
      pdsUrlOption,
      identifierOption,
      appPasswordOption,
      siteUrlOption,
      publicationRkeyOption,
      publicationNameOption,
      publicationDescriptionOption,
      publicationIconOption,
      dryRunOption,
    };

    command.SetAction((parseResult, cancellationToken) => HandleAsync(
      parseResult,
      configOption,
      postsDirOption,
      wwwrootOption,
      pdsUrlOption,
      identifierOption,
      appPasswordOption,
      siteUrlOption,
      publicationRkeyOption,
      publicationNameOption,
      publicationDescriptionOption,
      publicationIconOption,
      dryRunOption,
      cancellationToken
    ));

    return command;
  }

  private async Task<int> HandleAsync(
    ParseResult parseResult,
    Option<string?> configOption,
    Option<string?> postsDirOption,
    Option<string?> wwwrootOption,
    Option<string?> pdsUrlOption,
    Option<string?> identifierOption,
    Option<string?> appPasswordOption,
    Option<string?> siteUrlOption,
    Option<string?> publicationRkeyOption,
    Option<string?> publicationNameOption,
    Option<string?> publicationDescriptionOption,
    Option<string?> publicationIconOption,
    Option<bool> dryRunOption,
    CancellationToken cancellationToken
  )
  {
    StandardSiteCliSettings fileConfig;

    try
    {
      fileConfig = CliConfigLoader.Load(parseResult.GetValue(configOption));
    }
    catch (Exception ex)
    {
      _renderer.RenderError($"[red]Configuration error:[/] {Markup.Escape(ex.Message)}");
      return 1;
    }

    var postsDirValue = FirstNonWhiteSpace(
      parseResult.GetValue(postsDirOption),
      null,
      fileConfig.PostsDirectory,
      Path.Combine("src", "Blog", "wwwroot", "posts")
    )!;
    var postsDir = Path.GetFullPath(postsDirValue);

    var wwwrootArg = FirstNonWhiteSpace(
      parseResult.GetValue(wwwrootOption),
      null,
      fileConfig.WwwrootDirectory
    );
    var wwwroot = string.IsNullOrWhiteSpace(wwwrootArg)
      ? Path.GetFullPath(Path.Combine(postsDir, ".."))
      : Path.GetFullPath(wwwrootArg);

    var pdsUrl = FirstNonWhiteSpace(
      parseResult.GetValue(pdsUrlOption),
      _getEnvironmentVariable("STANDARD_SITE_PDS_URL"),
      fileConfig.PdsUrl
    );
    var identifier = FirstNonWhiteSpace(
      parseResult.GetValue(identifierOption),
      _getEnvironmentVariable("STANDARD_SITE_IDENTIFIER"),
      fileConfig.Identifier
    );
    var appPassword = FirstNonWhiteSpace(
      parseResult.GetValue(appPasswordOption),
      _getEnvironmentVariable("STANDARD_SITE_APP_PASSWORD"),
      fileConfig.AppPassword
    );
    var siteUrl = FirstNonWhiteSpace(
      parseResult.GetValue(siteUrlOption),
      _getEnvironmentVariable("STANDARD_SITE_URL"),
      fileConfig.SiteUrl,
      "https://blog.stevanfreeborn.com"
    )!;
    var publicationRkey = FirstNonWhiteSpace(
      parseResult.GetValue(publicationRkeyOption),
      _getEnvironmentVariable("STANDARD_SITE_PUBLICATION_RKEY"),
      fileConfig.PublicationRkey
    );
    var publicationName = FirstNonWhiteSpace(
      parseResult.GetValue(publicationNameOption),
      null,
      fileConfig.PublicationName,
      "journal"
    )!;
    var publicationDescription = FirstNonWhiteSpace(
      parseResult.GetValue(publicationDescriptionOption),
      null,
      fileConfig.PublicationDescription,
      "A blog by Stevan Freeborn"
    )!;
    var publicationIcon = FirstNonWhiteSpace(
      parseResult.GetValue(publicationIconOption),
      null,
      fileConfig.PublicationIconPath
    );
    var dryRun = parseResult.GetValue(dryRunOption);

    if (
      string.IsNullOrWhiteSpace(pdsUrl) ||
      string.IsNullOrWhiteSpace(identifier) ||
      string.IsNullOrWhiteSpace(appPassword) ||
      string.IsNullOrWhiteSpace(publicationRkey)
    )
    {
      _renderer.RenderError("[red]Missing required sync options.[/] Provide [bold]--pds-url[/], [bold]--identifier[/], [bold]--app-password[/], and [bold]--publication-rkey[/], set the [bold]STANDARD_SITE_*[/] environment variables, or configure [bold]StandardSite[/] in [bold]appsettings.json[/].");
      return 1;
    }

    var options = new StandardSiteSyncOptions
    {
      PdsUrl = pdsUrl,
      Identifier = identifier,
      AppPassword = appPassword,
      SiteUrl = siteUrl,
      PublicationRkey = publicationRkey,
      PublicationName = publicationName,
      PublicationDescription = publicationDescription,
      PublicationIconPath = string.IsNullOrWhiteSpace(publicationIcon) ? null : Path.GetFullPath(publicationIcon),
      PostsDirectory = postsDir,
      WwwrootDirectory = wwwroot,
      DryRun = dryRun,
    };

    try
    {
      using var ownedHttpClient = _atProtoClientFactory is null
        ? new HttpClient { Timeout = TimeSpan.FromSeconds(30) }
        : null;
      var client = _atProtoClientFactory is not null
        ? _atProtoClientFactory()
        : new AtProtoClient(ownedHttpClient!);
      var syncService = new StandardSiteSyncService(client, _timeProvider);
      var result = await syncService.SyncAsync(options, cancellationToken);
      _renderer.RenderSyncResult(result);
      return 0;
    }
    catch (Exception ex)
    {
      _renderer.RenderError($"[red]Sync failed:[/] {Markup.Escape(ex.Message)}");
      return 1;
    }
  }

  private static string? FirstNonWhiteSpace(params string?[] candidates)
  {
    foreach (var candidate in candidates)
    {
      if (string.IsNullOrWhiteSpace(candidate) is false)
      {
        return candidate;
      }
    }

    return null;
  }
}