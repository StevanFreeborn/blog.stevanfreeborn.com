using Blog.Cli.Images;
using Blog.Cli.Sync;
using Blog.Core.StandardSite;
using Blog.Posts;

using Spectre.Console;

namespace Blog.Cli.Commands;

internal sealed class CliConsoleRenderer(IAnsiConsole console)
{
  private readonly IAnsiConsole _console = console;

  public void RenderError(string markupMessage)
  {
    _console.MarkupLine(markupMessage);
  }

  public void RenderSyncResult(StandardSiteSyncResult result)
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

  public void RenderOptimizationResults(List<ImageOptimizationItem> items, bool dryRun)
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

  public void RenderGeneratedIcon(string source, string output, int width, int height, long bytes)
  {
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
  }

  public void RenderFreshTid(string tid)
  {
    var panel = new Panel(new Markup($"[bold green]{tid}[/]"))
    {
      Header = new PanelHeader("ATProto TID"),
      Border = BoxBorder.Rounded,
    };

    _console.Write(panel);
  }

  public void RenderPostTids(List<PostFileEntry> entries)
  {
    var table = new Table()
      .Border(TableBorder.Rounded)
      .AddColumn("Published")
      .AddColumn("Slug")
      .AddColumn("Rkey (TID)")
      .AddColumn("Source");

    foreach (var entry in entries)
    {
      var post = entry.ParsedPost.Post;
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
    _console.MarkupLine($"[dim]Total published posts: {entries.Count}[/]");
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
}