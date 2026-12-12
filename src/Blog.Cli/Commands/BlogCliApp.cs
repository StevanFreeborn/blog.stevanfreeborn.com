using System.CommandLine;

using Blog.Cli.AtProto;

using Spectre.Console;

namespace Blog.Cli.Commands;

public sealed class BlogCliApp
{
  private readonly SyncCommandHandler _syncHandler;
  private readonly OptimizeImagesCommandHandler _optimizeImagesHandler;
  private readonly GenerateIconCommandHandler _generateIconHandler;
  private readonly TidCommandHandler _tidHandler;

  public BlogCliApp(
    IAnsiConsole? console = null,
    Func<IAtProtoClient>? atProtoClientFactory = null,
    TimeProvider? timeProvider = null,
    Func<string, string?>? getEnvironmentVariable = null
  )
  {
    var renderer = new CliConsoleRenderer(console ?? AnsiConsole.Console);
    _syncHandler = new SyncCommandHandler(
      renderer,
      atProtoClientFactory,
      timeProvider ?? TimeProvider.System,
      getEnvironmentVariable ?? Environment.GetEnvironmentVariable
    );
    _optimizeImagesHandler = new OptimizeImagesCommandHandler(renderer);
    _generateIconHandler = new GenerateIconCommandHandler(renderer);
    _tidHandler = new TidCommandHandler(renderer);
  }

  public RootCommand BuildRootCommand()
  {
    var rootCommand = new RootCommand("CLI utilities for managing journal blog assets and Standard.site ATProto records.");

    rootCommand.Subcommands.Add(_syncHandler.BuildCommand());
    rootCommand.Subcommands.Add(_optimizeImagesHandler.BuildCommand());
    rootCommand.Subcommands.Add(_generateIconHandler.BuildCommand());
    rootCommand.Subcommands.Add(_tidHandler.BuildCommand());

    return rootCommand;
  }

  public Task<int> InvokeAsync(string[] args, CancellationToken cancellationToken = default)
  {
    var rootCommand = BuildRootCommand();
    var parseResult = rootCommand.Parse(args);
    return parseResult.InvokeAsync(cancellationToken: cancellationToken);
  }
}