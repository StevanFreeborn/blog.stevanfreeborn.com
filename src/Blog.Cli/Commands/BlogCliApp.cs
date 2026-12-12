using System.CommandLine;

using Blog.Cli.AtProto;
using Blog.Cli.Configuration;
using Blog.Cli.Images;
using Blog.Cli.Sync;
using Blog.Core.StandardSite;
using Blog.Posts;

using Spectre.Console;

namespace Blog.Cli.Commands;

public sealed class BlogCliApp
{
  private readonly IAnsiConsole _console;
  private readonly Func<IAtProtoClient>? _atProtoClientFactory;
  private readonly TimeProvider _timeProvider;
  private readonly Func<string, string?> _getEnvironmentVariable;

  public BlogCliApp(
    IAnsiConsole? console = null,
    Func<IAtProtoClient>? atProtoClientFactory = null,
    TimeProvider? timeProvider = null,
    Func<string, string?>? getEnvironmentVariable = null
  )
  {
    _console = console ?? AnsiConsole.Console;
    _atProtoClientFactory = atProtoClientFactory;
    _timeProvider = timeProvider ?? TimeProvider.System;
    _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
  }

  public RootCommand BuildRootCommand()
  {
    var rootCommand = new RootCommand("CLI utilities for managing journal blog assets and Standard.site ATProto records.");

    rootCommand.Subcommands.Add(BuildSyncCommand());
    rootCommand.Subcommands.Add(BuildOptimizeImagesCommand());
    rootCommand.Subcommands.Add(BuildGenerateIconCommand());
    rootCommand.Subcommands.Add(BuildTidCommand());

    return rootCommand;
  }

  public Task<int> InvokeAsync(string[] args, CancellationToken cancellationToken = default)
  {
    var rootCommand = BuildRootCommand();
    var parseResult = rootCommand.Parse(args);
    return parseResult.InvokeAsync(cancellationToken: cancellationToken);
  }

  private Command BuildSyncCommand()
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

    command.SetAction(async (parseResult, cancellationToken) =>
    {
      StandardSiteCliSettings fileConfig;

      try
      {
        fileConfig = CliConfigLoader.Load(parseResult.GetValue(configOption));
      }
      catch (Exception ex)
      {
        _console.MarkupLine($"[red]Configuration error:[/] {Markup.Escape(ex.Message)}");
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
        _console.MarkupLine("[red]Missing required sync options.[/] Provide [bold]--pds-url[/], [bold]--identifier[/], [bold]--app-password[/], and [bold]--publication-rkey[/], set the [bold]STANDARD_SITE_*[/] environment variables, or configure [bold]StandardSite[/] in [bold]appsettings.json[/].");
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
        RenderSyncResult(result);
        return 0;
      }
      catch (Exception ex)
      {
        _console.MarkupLine($"[red]Sync failed:[/] {Markup.Escape(ex.Message)}");
        return 1;
      }
    });

    return command;
  }

  private Command BuildOptimizeImagesCommand()
  {
    var postsDirOption = new Option<string>("--posts-dir")
    {
      Description = "Path to posts directory to scan for oversized OG images.",
      DefaultValueFactory = _ => Path.Combine("src", "Blog", "wwwroot", "posts"),
    };

    var fileOption = new Option<string?>("--file")
    {
      Description = "Single image file to optimize instead of scanning --posts-dir.",
    };

    var maxBytesOption = new Option<int>("--max-bytes")
    {
      Description = "Maximum allowed file size in bytes.",
      DefaultValueFactory = _ => 1_000_000,
    };

    var maxWidthOption = new Option<int>("--max-width")
    {
      Description = "Maximum image width in pixels.",
      DefaultValueFactory = _ => 1200,
    };

    var dryRunOption = new Option<bool>("--dry-run")
    {
      Description = "Preview optimizations without modifying files.",
    };

    var command = new Command("optimize-images", "Resize and convert oversized post Open Graph images to JPEG <= 1 MB.")
    {
      postsDirOption,
      fileOption,
      maxBytesOption,
      maxWidthOption,
      dryRunOption,
    };

    command.SetAction(async (parseResult, cancellationToken) =>
    {
      var postsDir = parseResult.GetValue(postsDirOption)!;
      var file = parseResult.GetValue(fileOption);
      var maxBytes = parseResult.GetValue(maxBytesOption);
      var maxWidth = parseResult.GetValue(maxWidthOption);
      var dryRun = parseResult.GetValue(dryRunOption);

      try
      {
        List<ImageOptimizationItem> items;

        if (string.IsNullOrWhiteSpace(file) is false)
        {
          var fullFile = Path.GetFullPath(file);
          var candidateIndex = Path.Combine(Path.GetDirectoryName(fullFile) ?? string.Empty, "index.md");
          var indexPath = File.Exists(candidateIndex) ? candidateIndex : null;
          items = [await ImageOptimizer.OptimizeFileAsync(fullFile, indexPath, maxBytes, maxWidth, dryRun, cancellationToken)];
        }
        else
        {
          items = await ImageOptimizer.OptimizePostsAsync(
            Path.GetFullPath(postsDir),
            maxBytes,
            maxWidth,
            dryRun,
            cancellationToken
          );
        }

        RenderOptimizationResults(items, dryRun);
        return 0;
      }
      catch (Exception ex)
      {
        _console.MarkupLine($"[red]Image optimization failed:[/] {Markup.Escape(ex.Message)}");
        return 1;
      }
    });

    return command;
  }

  private Command BuildGenerateIconCommand()
  {
    var sourceOption = new Option<string>("--source")
    {
      Description = "Source image path (e.g., src/Blog/wwwroot/site-og.png).",
      DefaultValueFactory = _ => Path.Combine("src", "Blog", "wwwroot", "site-og.png"),
    };

    var outputOption = new Option<string>("--output")
    {
      Description = "Output square PNG icon path.",
      DefaultValueFactory = _ => Path.Combine("src", "Blog", "wwwroot", "site-icon.png"),
    };

    var sizeOption = new Option<int>("--size")
    {
      Description = "Square icon width and height in pixels.",
      DefaultValueFactory = _ => 512,
    };

    var command = new Command("generate-icon", "Center-crop and resize a square publication icon from an image.")
    {
      sourceOption,
      outputOption,
      sizeOption,
    };

    command.SetAction(async (parseResult, cancellationToken) =>
    {
      var source = Path.GetFullPath(parseResult.GetValue(sourceOption)!);
      var output = Path.GetFullPath(parseResult.GetValue(outputOption)!);
      var size = parseResult.GetValue(sizeOption);

      try
      {
        var (bytes, width, height) = await ImageOptimizer.GenerateIconAsync(source, output, size, cancellationToken);

        var panel = new Panel(
          new Markup(
            $"[bold]Source:[/] {Markup.Escape(source)}\n" +
            $"[bold]Output:[/] {Markup.Escape(output)}\n" +
            $"[bold]Dimensions:[/] {width}x{height}px\n" +
            $"[bold]Size:[/] {FormatBytes(bytes)}"
          )
        )
        {
          Header = new PanelHeader("[green]Publication Icon Generated[/]"),
          Border = BoxBorder.Rounded,
        };

        _console.Write(panel);
        return 0;
      }
      catch (Exception ex)
      {
        _console.MarkupLine($"[red]Icon generation failed:[/] {Markup.Escape(ex.Message)}");
        return 1;
      }
    });

    return command;
  }

  private Command BuildTidCommand()
  {
    var postsDirOption = new Option<string?>("--posts-dir")
    {
      Description = "Optional posts directory to display deterministic TIDs for all published posts.",
    };

    var command = new Command("tid", "Generate a fresh ATProto TID or inspect deterministic post TIDs.")
    {
      postsDirOption,
    };

    command.SetAction(async (parseResult, cancellationToken) =>
    {
      var postsDir = parseResult.GetValue(postsDirOption);

      if (string.IsNullOrWhiteSpace(postsDir))
      {
        var tid = AtProtoTid.Next();
        var panel = new Panel(new Markup($"[bold green]{tid}[/]"))
        {
          Header = new PanelHeader("ATProto TID"),
          Border = BoxBorder.Rounded,
        };
        _console.Write(panel);
        return 0;
      }

      var fullDir = Path.GetFullPath(postsDir);

      if (Directory.Exists(fullDir) is false)
      {
        _console.MarkupLine($"[red]Posts directory not found:[/] {Markup.Escape(fullDir)}");
        return 1;
      }

      var posts = new List<Post>();

      foreach (var subDirectory in Directory.GetDirectories(fullDir))
      {
        var indexPath = Path.Combine(subDirectory, "index.md");

        if (File.Exists(indexPath) is false)
        {
          continue;
        }

        var text = await File.ReadAllTextAsync(indexPath, cancellationToken);
        var slug = Path.GetFileName(subDirectory);
        var parsed = PostMarkdownParser.Parse(text, slug);

        if (parsed is not null && parsed.Post.IsPublished)
        {
          posts.Add(parsed.Post);
        }
      }

      var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Published")
        .AddColumn("Slug")
        .AddColumn("Rkey (TID)")
        .AddColumn("Source");

      foreach (var post in posts.OrderByDescending(x => x.PublishedAt))
      {
        var rkey = StandardSiteUriBuilder.ResolveDocumentRkey(post);
        var source = string.IsNullOrWhiteSpace(post.StandardDocumentRkey) ? "Deterministic" : "Override";
        table.AddRow(
          post.PublishedAt.ToString("yyyy-MM-dd"),
          Markup.Escape(post.Slug),
          $"[cyan]{Markup.Escape(rkey)}[/]",
          source
        );
      }

      _console.Write(new Rule("[bold]Standard.site Post Record Keys[/]").LeftJustified());
      _console.Write(table);
      _console.MarkupLine($"[dim]Total published posts: {posts.Count}[/]");
      return 0;
    });

    return command;
  }

  private void RenderSyncResult(StandardSiteSyncResult result)
  {
    var modeLabel = result.DryRun ? "[yellow](DRY RUN)[/] " : string.Empty;
    _console.Write(new Rule($"{modeLabel}[bold]Standard.site Sync Summary[/]").LeftJustified());

    var pubPanel = new Panel(
      new Markup(
        $"[bold]DID:[/] {Markup.Escape(result.Did)}\n" +
        $"[bold]Publication URI:[/] {Markup.Escape(result.PublicationUri)}\n" +
        $"[bold]Action:[/] {FormatAction(result.PublicationAction, result.DryRun)}\n" +
        $"[bold]Icon Blob:[/] {(result.PublicationIconUploaded ? "[cyan]Uploaded[/]" : "[dim]Unchanged / None[/]")}"
      )
    )
    {
      Header = new PanelHeader("Publication"),
      Border = BoxBorder.Rounded,
    };
    _console.Write(pubPanel);

    var table = new Table()
      .Border(TableBorder.Rounded)
      .AddColumn("Post")
      .AddColumn("Rkey")
      .AddColumn("Status")
      .AddColumn("Cover Blob");

    foreach (var doc in result.Documents)
    {
      table.AddRow(
        Markup.Escape(doc.Slug),
        $"[dim]{Markup.Escape(doc.Rkey)}[/]",
        FormatAction(doc.Action, result.DryRun),
        doc.BlobUploaded ? "[cyan]Uploaded[/]" : "[dim]Unchanged[/]"
      );
    }

    _console.Write(table);

    var created = result.Documents.Count(x => x.Action == SyncAction.Created);
    var updated = result.Documents.Count(x => x.Action == SyncAction.Updated);
    var skipped = result.Documents.Count(x => x.Action == SyncAction.Skipped);

    _console.MarkupLine(
      $"[green]Created:[/] {created}  [yellow]Updated:[/] {updated}  [dim]Skipped:[/] {skipped}  [bold]Total:[/] {result.Documents.Count}"
    );

    if (result.OrphanedRecords.Count > 0)
    {
      _console.MarkupLine($"[yellow]Warning:[/] Found {result.OrphanedRecords.Count} orphaned document record(s) on PDS (left untouched):");

      var orphanTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Rkey")
        .AddColumn("Path")
        .AddColumn("Title");

      foreach (var orphan in result.OrphanedRecords)
      {
        orphanTable.AddRow(
          Markup.Escape(orphan.Rkey),
          Markup.Escape(orphan.Path ?? "-"),
          Markup.Escape(orphan.Title ?? "-")
        );
      }

      _console.Write(orphanTable);
    }
  }

  private void RenderOptimizationResults(List<ImageOptimizationItem> items, bool dryRun)
  {
    var modeLabel = dryRun ? "[yellow](DRY RUN)[/] " : string.Empty;
    _console.Write(new Rule($"{modeLabel}[bold]OG Image Optimization[/]").LeftJustified());

    var table = new Table()
      .Border(TableBorder.Rounded)
      .AddColumn("Image")
      .AddColumn("Dimensions")
      .AddColumn("Before")
      .AddColumn("After")
      .AddColumn("Status");

    foreach (var item in items)
    {
      var relativeLabel = Path.GetFileName(Path.GetDirectoryName(item.OutputPath)) + "/" + Path.GetFileName(item.OutputPath);
      var dims = item.Status == OptimizationStatus.Optimized
        ? $"{item.OriginalWidth}x{item.OriginalHeight} -> {item.OptimizedWidth}x{item.OptimizedHeight}"
        : $"{item.OriginalWidth}x{item.OriginalHeight}";
      var status = item.Status == OptimizationStatus.Optimized
        ? (item.IndexMdUpdated ? "[green]Optimized + index.md[/]" : "[green]Optimized[/]")
        : "[dim]Skipped[/]";

      table.AddRow(
        Markup.Escape(relativeLabel),
        dims,
        FormatBytes(item.OriginalBytes),
        FormatBytes(item.OptimizedBytes),
        status
      );
    }

    _console.Write(table);

    var optimizedCount = items.Count(x => x.Status == OptimizationStatus.Optimized);
    var skippedCount = items.Count(x => x.Status == OptimizationStatus.Skipped);
    var savedBytes = items.Sum(x => x.OriginalBytes - x.OptimizedBytes);

    _console.MarkupLine(
      $"[green]Optimized:[/] {optimizedCount}  [dim]Skipped:[/] {skippedCount}  [cyan]Saved:[/] {FormatBytes(savedBytes)}"
    );
  }

  private static string FormatAction(SyncAction action, bool dryRun)
  {
    var prefix = dryRun ? "Would " : string.Empty;

    return action switch
    {
      SyncAction.Created => $"[green]{prefix}Create[/]",
      SyncAction.Updated => $"[yellow]{prefix}Update[/]",
      SyncAction.Skipped => "[dim]Unchanged[/]",
      _ => action.ToString(),
    };
  }

  private static string FormatBytes(long bytes)
  {
    if (bytes >= 1_000_000)
    {
      return $"{bytes / 1_000_000.0:F2} MB";
    }

    if (bytes >= 1_000)
    {
      return $"{bytes / 1_000.0:F1} KB";
    }

    return $"{bytes} B";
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