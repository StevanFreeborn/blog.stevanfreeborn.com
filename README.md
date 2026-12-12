# blog.stevanfreeborn.com

The source code for [my blog](https://blog.stevanfreeborn.com).

You can read more in detail about building the blog in [this blog post](https://blog.stevanfreeborn.com/building-a-markdown-blog-with-blazor-and-docker).

## Projects

- [src/Blog](src/Blog/README.md): Blazor web application for the blog.
- [src/Blog.Core](src/Blog.Core/README.md): Shared post parsing and Standard.site helpers.
- [src/Blog.Cli](src/Blog.Cli/README.md): Native AOT CLI for ATProto PDS syncing and image optimization.
- [test/Blog.Tests](test/Blog.Tests/README.md): Unit, bUnit, and Playwright tests for `Blog`.
- [test/Blog.Core.Tests](test/Blog.Core.Tests): Unit tests for `Blog.Core`.
- [test/Blog.Cli.Tests](test/Blog.Cli.Tests): Unit tests for `Blog.Cli`.

## Build and Test

```sh
dotnet build
dotnet test -e DOTNET_ENVIRONMENT=CI -s ./test/Blog.Tests/ci.runsettings
```

## Technologies and Languages Used

- [C#](https://docs.microsoft.com/en-us/dotnet/csharp/)
- [HTML](https://developer.mozilla.org/en-US/docs/Web/HTML)
- [CSS](https://developer.mozilla.org/en-US/docs/Web/CSS)
- [JavaScript](https://developer.mozilla.org/en-US/docs/Web/JavaScript)
- [Markdown](https://www.markdownguide.org/)
- [.NET](https://dotnet.microsoft.com/)
- [Blazor](https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor)
- [Docker](https://www.docker.com/)
- [Nginx](https://www.nginx.com/)
- [PowerShell](https://learn.microsoft.com/en-us/powershell/)
- [Gitea Actions](https://docs.gitea.com/usage/actions/overview)
- [ATProto](https://atproto.com/)
- [Standard.site](https://standard.site/)