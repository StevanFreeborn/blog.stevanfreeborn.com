using System.CommandLine;

using Blog.Core.StandardSite;
using Blog.Posts;

using Spectre.Console;

namespace Blog.Cli.Commands;

internal sealed class TidCommandHandler(CliConsoleRenderer renderer)
{
  private readonly CliConsoleRenderer _renderer = renderer;

  public Command BuildCommand()
  {
    var postsDirOption = new Option<string?>("--posts-dir")
    {
      Description = "Optional posts directory to display deterministic TIDs for all published posts.",
    };

    var command = new Command("tid", "Generate a fresh ATProto TID or inspect deterministic post TIDs.")
    {
      postsDirOption,
    };

    command.SetAction((parseResult, cancellationToken) => HandleAsync(
      parseResult,
      postsDirOption,
      cancellationToken
    ));

    return command;
  }

  private async Task<int> HandleAsync(
    ParseResult parseResult,
    Option<string?> postsDirOption,
    CancellationToken cancellationToken
  )
  {
    var postsDir = parseResult.GetValue(postsDirOption);

    if (string.IsNullOrWhiteSpace(postsDir))
    {
      _renderer.RenderFreshTid(AtProtoTid.Next());
      return 0;
    }

    var fullDir = Path.GetFullPath(postsDir);

    if (Directory.Exists(fullDir) is false)
    {
      _renderer.RenderError($"[red]Posts directory not found:[/] {Markup.Escape(fullDir)}");
      return 1;
    }

    var entries = await PostDirectoryReader.ReadPostsAsync(
      fullDir,
      includeUnpublished: false,
      includeHtml: false,
      includePlainText: false,
      cancellationToken: cancellationToken
    );

    _renderer.RenderPostTids(entries);
    return 0;
  }
}