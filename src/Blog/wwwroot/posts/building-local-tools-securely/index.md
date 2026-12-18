```json meta
{
  "title": "Building Local .NET Tools Securely With SecureConfig",
  "lead": "When local C# CLIs need to persist secrets on disk, plaintext config files feel sloppy and OS-specific keychains add friction. SecureConfig is my way of bringing encrypted-at-rest JSON config straight into .NET's configuration model.",
  "isPublished": true,
  "publishedAt": "2026-12-18",
  "openGraphImage": "posts/building-local-tools-securely/og-image.jpg"
}
```

I am a sucker for a good tool. I don't understand why you wouldn't take the time to package up hard-won knowledge and process into something you can reuse over time, with all the reliability and repeatability software gives you. For me, that usually looks like stumbling through figuring out how to do something until I have a collection of scattered CLI commands and one-off scripts. Once I get the process working, I want to encode what I learned into a tool I can own and maintain myself.

I build most of those tools in C# so I can take advantage of all the kickass out-of-the-box functionality that comes with .NET. The first version almost always ends up as a CLI. It's the most natural step up from one-off scripts, and a CLI makes it easy to automate the workflow later across whatever environments I end up in.

Where I kept running into friction was configuration. .NET's hosting model has solid configuration support out of the box, and `appsettings.json` gets you pretty far for ordinary settings. More and more of the tools I want to build, though, involve configuration values you'd consider secrets like API keys, personal tokens, and credentials. Those values often need to stay persisted between runs so the user experience doesn't feel miserable.

Locally, the most common answer is writing them to a file on disk. That works, right up until you have sensitive values sitting in plaintext on your filesystem. Yes, for someone to exploit that file directly they'd already need local access to your device, which probably means you're hosed anyway. Even so, I'm a big believer in defense in depth, especially when you can make that extra layer easy enough that you'll actually use it. Plaintext files also have a habit of wandering into backups, cloud-synced folders, accidental commits, or screen shares.

You'd probably think about solving this with OS-level credential stores like Windows DPAPI or macOS Keychain. Plenty of applications take that route, and it's a valid option. For the small utilities I build, though, I want to write code without caring much about the underlying OS's capabilities or maintaining platform-specific keychain glue every time I spin up a new CLI.

That's where the built-in .NET configuration options broke down for me. `appsettings.json` is plaintext. `dotnet user-secrets` is meant for local development only, and it still stores plaintext JSON under your user profile. Environment variables work fine in CI or containers, but they get clunky fast for interactive local tools that need to remember credentials across sessions. Encrypting the config at rest and decrypting it when the app runs solves that problem. You can write your own encryption and file-locking code in any app, though nobody wants to rebuild that plumbing every time they put together a small utility.

That annoyance is why I built [SecureConfig](https://github.com/StevanFreeborn/stevanfreeborn.secureconfig).

> [!NOTE]
> The source code for SecureConfig is [on GitHub](https://github.com/StevanFreeborn/stevanfreeborn.secureconfig). Both the library (`StevanFreeborn.Extensions.Configuration.Secure`) and the CLI (`StevanFreeborn.Extensions.Configuration.Secure.Cli`) are on NuGet, with standalone Native AOT binaries on GitHub Releases.

## Extending `IConfiguration` instead of replacing it

I wanted to keep the parts of .NET configuration I already liked, mainly JSON files and standard binding, while storing sensitive data encrypted on disk and decrypting it automatically on load. If an app already reads settings through `IConfiguration`, `IOptions<T>`, or `IOptionsMonitor<T>`, that code shouldn't have to change just because a value needs encryption at rest.

The library plugs directly into the normal .NET configuration pipeline:

```txt
Your App (IConfiguration / IOptions<T> / ISecureConfig)
                          │
                          ▼
                 SecureConfigProvider
              (decrypt + flatten + reload)
                    │                    │
                    ▼                    ▼
         ISecureStorageProvider     ICryptoProvider
       (JsonFileStorageProvider)  (AesCryptoProvider)
                    │                    │
                    ▼                    ▼
         secure_config.json      IEncryptionKeyProvider
         (encrypted values)   (MachineId / Base64 / Custom)
```

I organized the repository around three pieces. `StevanFreeborn.Extensions.Configuration.Secure` is the core library, which provides an `IConfigurationSource` for reading encrypted settings through `IConfiguration` and an `ISecureConfig` service for writing or deleting entries at runtime. Alongside it is `secure-config`, a companion CLI built on top of the library for managing profiles and secrets from the terminal, plus a sample console app demonstrating DI, `IOptionsMonitor`, machine-bound keys, custom providers, and Native AOT.

## Plugging into a .NET app

Registration follows the same extension-method style as the rest of `Microsoft.Extensions`. `SecureConfigExtensions` exposes `AddSecureConfig` on `IConfigurationBuilder` so decrypted values flow into `IConfiguration` and the options pattern and on `IServiceCollection` so you can inject `ISecureConfig` when your app needs to save or remove values. Both methods take the same `ISecureConfigBuilder` callback:

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StevanFreeborn.Extensions.Configuration.Secure;
using StevanFreeborn.Extensions.Configuration.Secure.Storage;

void ConfigureSecure(ISecureConfigBuilder secure)
{
  secure
    .UseJsonFileStorage(options =>
    {
      options.DirectoryPath = AppContext.BaseDirectory;
      options.FileName = "secure_config.json";
    })
    .WithMachineIdKey()
    .WithAesCryptoProvider();
}

var host = Host.CreateDefaultBuilder(args)
  .ConfigureAppConfiguration((_, config) => config.AddSecureConfig(ConfigureSecure))
  .ConfigureServices((ctx, services) =>
  {
    services.Configure<ApiOptions>(ctx.Configuration.GetSection("ApiOptions"));
    services.AddSecureConfig(ConfigureSecure);
  })
  .Build();
```

You configure storage alongside an encryption key provider and a crypto provider right in the builder. If any of those pieces isn't configured, `AddSecureConfig` throws an `InvalidOperationException` immediately at startup rather than guessing a silent fallback.

Once that's wired up, reading a secret looks identical to reading from `appsettings.json` (`configuration["ApiOptions:ApiKey"]`), and when a CLI command like `login` needs to persist updated credentials at runtime, you inject `ISecureConfig` and call its async methods:

```csharp
await secureConfig.SetAsync("ApiOptions", new ApiOptions { ApiKey = "sk-example-token" });
var options = await secureConfig.GetAsync<ApiOptions>("ApiOptions");
await secureConfig.DeleteAsync("ApiOptions");
```

## What gets written to disk

On disk, `secure_config.json` is still valid JSON, just mapped from top-level entry names to Base64 ciphertext strings. Instead of storing plaintext like this:

```json
{
  "ApiOptions": {
    "ApiKey": "sk-example-token",
    "Endpoint": "https://api.example.com"
  }
}
```

The file on disk holds an encrypted blob per entry:

```json
{
  "ApiOptions": "v7K2mN9pQ4rS1tU8wX3yZ0aB5cD6eF7gH8iJ9kL0mN1oP2qR3sT4uV5wX6yZ7aB8cD9eF0gH1iJ2=="
}
```

When you call `ISecureConfig.SetAsync`, the library serializes your value to JSON and encrypts the resulting string through `ICryptoProvider.Encrypt` before writing it out via `ISecureStorageProvider`. Reading works in reverse. On load, `SecureConfigProvider` fetches all stored entries and decrypts each entry back into JSON. It then parses each payload with `JsonDocument` and flattens nested objects and arrays into standard .NET configuration paths (`ApiOptions:ApiKey`, `Servers:0:Host`) using `ConfigurationPath.Combine`.

`JsonFileStorageProvider` coordinates file access with a `SemaphoreSlim` lock and watches the directory using `PhysicalFileProvider` and `ChangeToken.OnChange`. If you edit an entry with the CLI while an application is running, the storage provider raises `StorageChanged` after a short 250ms delay, `SecureConfigProvider` decrypts the updated values, and `OnReload()` notifies `IOptionsMonitor<T>` and `IOptionsSnapshot<T>` consumers right away.

## Encryption, keys, and security limits

The default `AesCryptoProvider` uses authenticated AES-256-GCM through `System.Security.Cryptography.AesGcm`. On each write, it generates a fresh 12-byte nonce with `RandomNumberGenerator.Fill` before encrypting the UTF-8 bytes and collecting the 16-byte authentication tag. Those pieces get packed as `[nonce][tag][ciphertext]` and encoded to Base64. Because AES-GCM is authenticated, tampering with the ciphertext on disk causes decryption to fail with a `CryptographicException` instead of returning corrupted settings.

How you manage the secret that decrypts those bytes is where the trade-offs live, so `IEncryptionKeyProvider` is a separate interface with two built-in options.

With `WithBase64EncryptionKey`, you pass in your own 32-byte Base64 secret, usually pulled from an environment variable or deployment secret. That makes `secure_config.json` portable across machines as long as the decryption secret is provided separately.

With `WithMachineIdKey()`, `MachineIdKeyProvider` derives a 32-byte SHA-256 secret from a platform-specific machine identifier so users don't have to manage a separate master secret. On Windows it reads `MachineGuid` from `HKLM\SOFTWARE\Microsoft\Cryptography`, on Linux it reads `/etc/machine-id`, and on macOS it queries `IOPlatformUUID` via `ioreg` (falling back to `{MachineName}_{UserName}` with a logged warning if none of those are readable).

There's an obvious limit to `WithMachineIdKey()` that you should understand before reaching for it. It isn't a hardware security module, and it doesn't give you the same protection as an OS keychain protected by your login password. Anyone who can run code on the same machine and knows how the ID is derived can compute the same decryption bytes. What it gives you instead is encryption at rest without managing a master secret. Your secrets aren't sitting in readable JSON, someone glancing at the file won't see plaintext values, and a `secure_config.json` that leaks into a backup or cloud drive won't decrypt on another computer.

If your threat model needs something stronger, storage (`ISecureStorageProvider`), keys (`IEncryptionKeyProvider`), and encryption (`ICryptoProvider`) are all public interfaces. You can plug in a cloud KMS, a secret from an environment variable, or a database store through `ISecureConfigBuilder` without changing any of the code that reads `IConfiguration`.

## Native AOT support from day one

Because I built SecureConfig with local CLIs in mind, and I love compiling small .NET utilities to Native AOT for instant startup with no runtime dependency, avoiding reflection-heavy serialization mattered early on.

To run under Native AOT, you declare a source-generated `JsonSerializerContext` for your configuration types and register it on the builder via `AddJsonAotContext`. You can also call the `SetAsync` and `GetAsync` overloads that take a `JsonTypeInfo<T>` directly:

```csharp
[JsonSerializable(typeof(ApiOptions))]
internal partial class AppJsonContext : JsonSerializerContext
{
}

// During setup
secure
  .UseJsonFileStorage(options => options.FileName = "secure_config.json")
  .WithMachineIdKey()
  .WithAesCryptoProvider()
  .AddJsonAotContext(AppJsonContext.Default);

// Explicit AOT overloads
await secureConfig.SetAsync("ApiOptions", options, AppJsonContext.Default.ApiOptions);
var loaded = await secureConfig.GetAsync("ApiOptions", AppJsonContext.Default.ApiOptions);
```

Inside the library itself, `JsonFileStorageProvider` uses an internal source-generated `SecureConfigJsonContext` to read and write the encrypted dictionary on disk, so no reflection happens behind your back there either.

## A companion CLI

Encrypting your config file stops you from opening `secure_config.json` in a text editor and tweaking a field by hand. To keep day-to-day workflows easy, I built `secure-config` alongside the library. You can install it as a .NET global tool or grab a prebuilt Native AOT binary from [GitHub Releases](https://github.com/StevanFreeborn/stevanfreeborn.secureconfig/releases):

```sh
dotnet tool install --global StevanFreeborn.Extensions.Configuration.Secure.Cli
```

The CLI reads named profiles from `appsettings.json` with each defining its storage, key, and crypto settings and gives you six commands to manage secrets:

```sh
# Generate a starter appsettings.json with Default and Development profiles
secure-config init --output appsettings.json

# Generate a fresh Base64-encoded 32-byte AES-256 key
secure-config keygen

# Store, inspect, list, and remove encrypted entries
secure-config set "ApiOptions" '{"ApiKey":"sk-example-token"}'
secure-config get "ApiOptions" --pretty
secure-config list
secure-config delete "ApiOptions"

# Target a non-default profile
secure-config --profile Development set "ApiOptions" '{"ApiKey":"sk-dev-token"}'
```

I like that the CLI uses the exact same library APIs as any consuming application. Built on `Microsoft.Extensions.Hosting` and `System.CommandLine`, it passes the resolved profile into `services.AddSecureConfig(...)` and reads or writes secrets via `ISecureConfig`.

If you've got a local CLI that needs to remember a token between runs, that's the whole pitch. You get a config file that behaves like `appsettings.json` inside your app while staying encrypted on disk. It also keeps you out of writing platform-specific keychain code for every tool you build. `WithMachineIdKey()` is the easy default, and swapping in your own key or storage provider is there when you need something stronger.

Both packages are on NuGet now, the library and the `secure-config` CLI, and the standalone binaries are on [GitHub Releases](https://github.com/StevanFreeborn/stevanfreeborn.secureconfig/releases) if you'd rather skip the SDK. It's the tool I wanted the first time I wrote a CLI with a login command, and it's nice not to solve the same secret-handling problem before every new project.
