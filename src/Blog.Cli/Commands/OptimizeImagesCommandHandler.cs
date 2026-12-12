using System.CommandLine;

using Blog.Cli.Images;

using Spectre.Console;

namespace Blog.Cli.Commands;

internal sealed class OptimizeImagesCommandHandler(CliConsoleRenderer renderer)
{
  private readonly CliConsoleRenderer _renderer = renderer;

  public Command BuildCommand()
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

    command.SetAction((parseResult, cancellationToken) => HandleAsync(
      parseResult,
      postsDirOption,
      fileOption,
      maxBytesOption,
      maxWidthOption,
      dryRunOption,
      cancellationToken
    ));

    return command;
  }

  private async Task<int> HandleAsync(
    ParseResult parseResult,
    Option<string> postsDirOption,
    Option<string?> fileOption,
    Option<int> maxBytesOption,
    Option<int> maxWidthOption,
    Option<bool> dryRunOption,
    CancellationToken cancellationToken
  )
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

      _renderer.RenderOptimizationResults(items, dryRun);
      return 0;
    }
    catch (Exception ex)
    {
      _renderer.RenderError($"[red]Image optimization failed:[/] {Markup.Escape(ex.Message)}");
      return 1;
    }
  }
}