# Blog.Cli

Native AOT CLI for optimizing images and syncing published posts to an ATProto PDS.

## Commands

Run `dotnet run --project src/Blog.Cli/Blog.Cli.csproj -- --help` for full options.

- `sync`: Syncs the publication and posts to an ATProto PDS.
- `optimize-images`: Resizes and converts oversized post Open Graph images and updates `index.md`.
- `generate-icon`: Center-crops and resizes a square PNG publication icon.
- `tid`: Generates a fresh ATProto TID or prints deterministic TIDs for published posts.

## Configuration

For `sync`, CLI flags override environment variables, which override `appsettings.json`. See `src/Blog.Cli/appsettings.example.json` for an example.

## Publishing

```sh
dotnet publish src/Blog.Cli/Blog.Cli.csproj -c Release -r linux-x64 -o ./cli-publish
```

Native AOT linking requires `clang` and `zlib1g-dev` on Linux, or Visual Studio C++ Build Tools on Windows.