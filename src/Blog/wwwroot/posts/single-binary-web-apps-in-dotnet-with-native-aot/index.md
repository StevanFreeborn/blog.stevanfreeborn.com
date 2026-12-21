```json meta
{
  "title": "Single-Binary Web Apps in .NET with Native AOT",
  "lead": "Recreating Go's single-executable web app workflow in C# by pairing a Minimal API, MSBuild, and ManifestEmbeddedFileProvider.",
  "isPublished": true,
  "publishedAt": "2026-12-20",
  "openGraphImage": "posts/single-binary-web-apps-in-dotnet-with-native-aot/og-image.jpg"
}
```

When I learned Go last year, one of my favorite things about it was getting a single portable executable out of a build. Using the `embed` directive to pack a whole web frontend right into the binary gives you native app speed and portability with a web UI dev experience.

I really like Go, but my heart is still with C#. So I have been trying to recreate that same workflow and single-binary output using .NET's Native AOT support.

I think I have landed on a setup I actually like. I use a Minimal API for the server and whatever TypeScript SPA framework I want for the client, then wire up MSBuild so it builds the frontend straight into the API's `wwwroot` folder.

## Pointing the Frontend Build at `wwwroot`

If you are using Vite for the client, you just point `build.outDir` straight at the API project's `wwwroot` folder in `vite.config.ts`:

```ts
import { defineConfig } from 'vite';

export default defineConfig({
  build: {
    outDir: '../server/wwwroot',
    emptyOutDir: true,
  },
});

```

## Wiring Up MSBuild and Embedding `wwwroot`

From there, I embed the `wwwroot` folder into the published binary with a generated manifest. In the API's `.csproj`, you enable Native AOT, turn on manifest generation, and add a target to build the frontend before the project compiles:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <PublishAot>true</PublishAot>
    <GenerateEmbeddedFilesManifest>true</GenerateEmbeddedFilesManifest>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.FileProviders.Embedded" Version="9.0.0" />
  </ItemGroup>

  <Target Name="BuildFrontend" BeforeTargets="BeforeBuild">
    <Exec Command="npm run build" WorkingDirectory="../client" />
  </Target>

  <ItemGroup>
    <EmbeddedResource Include="wwwroot\**" />
  </ItemGroup>

</Project>

```

## Serving the Embedded Files at Runtime

With the assets packed into the assembly, I use `ManifestEmbeddedFileProvider` to resolve and serve the static files at runtime inside `Program.cs`. Adding a fallback route at the end lets client-side routing handle deep links by serving the embedded `index.html`:

```csharp
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateSlimBuilder(args);
var app = builder.Build();

var embeddedProvider = new ManifestEmbeddedFileProvider(
  typeof(Program).Assembly,
  "wwwroot"
);

app.UseDefaultFiles(new DefaultFilesOptions
{
  FileProvider = embeddedProvider
});

app.UseStaticFiles(new StaticFileOptions
{
  FileProvider = embeddedProvider
});

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

// Fallback for client-side SPA routing
app.MapFallback(async context =>
{
  var indexFile = embeddedProvider.GetFileInfo("index.html");

  if (!indexFile.Exists)
  {
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return;
  }

  context.Response.ContentType = "text/html";
  await using var stream = indexFile.CreateReadStream();
  await stream.CopyToAsync(context.Response.Body);
});

app.Run();

```

## Trade-Offs

So far it has been working well. You still deal with the usual Native AOT trade-offs, like building on your target OS instead of Go's easy cross-compilation. Even with that, it gives me most of what I loved about Go while letting me stay in .NET.
