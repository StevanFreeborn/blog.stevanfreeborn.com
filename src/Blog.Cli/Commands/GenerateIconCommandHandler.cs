using System.CommandLine;

using Blog.Cli.Images;

using Spectre.Console;

namespace Blog.Cli.Commands;

internal sealed class GenerateIconCommandHandler(CliConsoleRenderer renderer)
{
  private readonly CliConsoleRenderer _renderer = renderer;

  public Command BuildCommand()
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

    command.SetAction((parseResult, cancellationToken) => HandleAsync(
      parseResult,
      sourceOption,
      outputOption,
      sizeOption,
      cancellationToken
    ));

    return command;
  }

  private async Task<int> HandleAsync(
    ParseResult parseResult,
    Option<string> sourceOption,
    Option<string> outputOption,
    Option<int> sizeOption,
    CancellationToken cancellationToken
  )
  {
    var source = Path.GetFullPath(parseResult.GetValue(sourceOption)!);
    var output = Path.GetFullPath(parseResult.GetValue(outputOption)!);
    var size = parseResult.GetValue(sizeOption);

    try
    {
      var (bytes, width, height) = await ImageOptimizer.GenerateIconAsync(source, output, size, cancellationToken);
      _renderer.RenderGeneratedIcon(source, output, width, height, bytes);
      return 0;
    }
    catch (Exception ex)
    {
      _renderer.RenderError($"[red]Icon generation failed:[/] {Markup.Escape(ex.Message)}");
      return 1;
    }
  }
}