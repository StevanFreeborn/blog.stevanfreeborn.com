using System.Text.RegularExpressions;

using Blog.Posts;

using Markdig;
using Markdig.Syntax;

using SkiaSharp;

namespace Blog.Cli.Images;

public enum OptimizationStatus
{
  Optimized,
  Skipped,
}

public sealed record ImageOptimizationItem(
  string OriginalPath,
  string OutputPath,
  long OriginalBytes,
  long OptimizedBytes,
  int OriginalWidth,
  int OriginalHeight,
  int OptimizedWidth,
  int OptimizedHeight,
  OptimizationStatus Status,
  bool IndexMdUpdated
);

public static partial class ImageOptimizer
{
  private const string MetaFence = "meta";
  private const int DefaultQuality = 88;
  private const int MinQuality = 45;
  private const int QualityStep = 5;

  private static readonly SKSamplingOptions CubicSampling = new(SKCubicResampler.Mitchell);

  [GeneratedRegex("""("openGraphImage"\s*:\s*")([^"]*)(")""", RegexOptions.IgnoreCase)]
  private static partial Regex OpenGraphImageJsonRegex();

  public static async Task<List<ImageOptimizationItem>> OptimizePostsAsync(
    string postsDirectory,
    int maxBytes = 1_000_000,
    int maxWidth = 1200,
    bool dryRun = false,
    CancellationToken cancellationToken = default
  )
  {
    if (Directory.Exists(postsDirectory) is false)
    {
      throw new DirectoryNotFoundException($"Posts directory '{postsDirectory}' does not exist.");
    }

    var wwwrootDirectory = Path.GetFullPath(Path.Combine(postsDirectory, ".."));
    var results = new List<ImageOptimizationItem>();
    var subDirectories = Directory.GetDirectories(postsDirectory).OrderBy(x => x, StringComparer.Ordinal);

    foreach (var subDirectory in subDirectories)
    {
      var indexPath = Path.Combine(subDirectory, "index.md");

      if (File.Exists(indexPath) is false)
      {
        continue;
      }

      var markdown = await File.ReadAllTextAsync(indexPath, cancellationToken);
      var slug = Path.GetFileName(subDirectory);
      var parsed = PostMarkdownParser.Parse(markdown, slug);

      if (parsed is null || string.IsNullOrWhiteSpace(parsed.Post.OpenGraphImage))
      {
        continue;
      }

      var relativePath = parsed.Post.OpenGraphImage
        .TrimStart('/')
        .Replace('/', Path.DirectorySeparatorChar);
      var imagePath = Path.Combine(wwwrootDirectory, relativePath);

      if (File.Exists(imagePath) is false)
      {
        continue;
      }

      var item = await OptimizeFileAsync(imagePath, indexPath, maxBytes, maxWidth, dryRun, cancellationToken);
      results.Add(item);
    }

    return results;
  }

  public static async Task<ImageOptimizationItem> OptimizeFileAsync(
    string imagePath,
    string? indexMdPath = null,
    int maxBytes = 1_000_000,
    int maxWidth = 1200,
    bool dryRun = false,
    CancellationToken cancellationToken = default
  )
  {
    if (File.Exists(imagePath) is false)
    {
      throw new FileNotFoundException($"Image file '{imagePath}' was not found.", imagePath);
    }

    var originalBytes = await File.ReadAllBytesAsync(imagePath, cancellationToken);
    var (originalWidth, originalHeight) = ProbeDimensions(originalBytes, imagePath);

    if (originalBytes.Length <= maxBytes && originalWidth <= maxWidth)
    {
      return new ImageOptimizationItem(
        imagePath,
        imagePath,
        originalBytes.Length,
        originalBytes.Length,
        originalWidth,
        originalHeight,
        originalWidth,
        originalHeight,
        OptimizationStatus.Skipped,
        false
      );
    }

    using var decoded = SKBitmap.Decode(originalBytes)
      ?? throw new InvalidOperationException($"Could not decode image '{imagePath}'.");
    using var whiteComposited = decoded.AlphaType == SKAlphaType.Opaque ? null : CompositeOntoWhite(decoded);
    var sourceBitmap = whiteComposited ?? decoded;

    var (encodedBytes, finalWidth, finalHeight) = EncodeToJpegUnderLimit(
      sourceBitmap,
      maxBytes,
      maxWidth
    );

    var outputPath = Path.ChangeExtension(imagePath, ".jpg");
    var oldFileName = Path.GetFileName(imagePath);
    var newFileName = Path.GetFileName(outputPath);

    string? updatedIndexContent = null;

    if (
      string.IsNullOrWhiteSpace(indexMdPath) is false &&
      File.Exists(indexMdPath) &&
      string.Equals(oldFileName, newFileName, StringComparison.Ordinal) is false
    )
    {
      var currentIndexContent = await File.ReadAllTextAsync(indexMdPath, cancellationToken);
      updatedIndexContent = ComputeUpdatedIndexMdContent(currentIndexContent, oldFileName, newFileName);
    }

    var indexUpdated = updatedIndexContent is not null;

    if (dryRun is false)
    {
      await File.WriteAllBytesAsync(outputPath, encodedBytes, cancellationToken);

      if (updatedIndexContent is not null)
      {
        await File.WriteAllTextAsync(indexMdPath!, updatedIndexContent, cancellationToken);
      }

      if (string.Equals(imagePath, outputPath, StringComparison.OrdinalIgnoreCase) is false && File.Exists(imagePath))
      {
        File.Delete(imagePath);
      }
    }

    return new ImageOptimizationItem(
      imagePath,
      outputPath,
      originalBytes.Length,
      encodedBytes.Length,
      originalWidth,
      originalHeight,
      finalWidth,
      finalHeight,
      OptimizationStatus.Optimized,
      indexUpdated
    );
  }

  public static async Task<(long bytes, int width, int height)> GenerateIconAsync(
    string sourcePath,
    string outputPath,
    int size = 512,
    CancellationToken cancellationToken = default
  )
  {
    if (File.Exists(sourcePath) is false)
    {
      throw new FileNotFoundException($"Source image '{sourcePath}' was not found.", sourcePath);
    }

    if (size <= 0)
    {
      throw new ArgumentOutOfRangeException(nameof(size), "Icon size must be greater than zero.");
    }

    var sourceBytes = await File.ReadAllBytesAsync(sourcePath, cancellationToken);
    byte[] outputBytes;

    using (var original = SKBitmap.Decode(sourceBytes) ?? throw new InvalidOperationException($"Could not decode source image '{sourcePath}'."))
    {
      var cropSize = Math.Min(original.Width, original.Height);
      var left = (original.Width - cropSize) / 2;
      var top = (original.Height - cropSize) / 2;
      var sourceRect = new SKRectI(left, top, left + cropSize, top + cropSize);

      using var cropped = new SKBitmap(cropSize, cropSize, original.ColorType, original.AlphaType);

      if (original.ExtractSubset(cropped, sourceRect) is false)
      {
        throw new InvalidOperationException($"Failed to extract square subset from '{sourcePath}'.");
      }

      using var resized = cropped.Resize(new SKImageInfo(size, size), CubicSampling)
        ?? throw new InvalidOperationException($"Failed to resize icon from '{sourcePath}'.");

      using var image = SKImage.FromBitmap(resized);
      using var data = image.Encode(SKEncodedImageFormat.Png, 100);
      outputBytes = data.ToArray();
    }

    if (outputBytes.Length > 1_000_000)
    {
      throw new InvalidOperationException(
        $"Generated icon is {outputBytes.Length:N0} bytes, exceeding the 1,000,000 byte Standard.site limit."
      );
    }

    var outputDirectory = Path.GetDirectoryName(outputPath);

    if (string.IsNullOrWhiteSpace(outputDirectory) is false)
    {
      Directory.CreateDirectory(outputDirectory);
    }

    await File.WriteAllBytesAsync(outputPath, outputBytes, cancellationToken);

    return (outputBytes.Length, size, size);
  }

  private static (int width, int height) ProbeDimensions(byte[] originalBytes, string imagePath)
  {
    using var stream = new MemoryStream(originalBytes);
    using var codec = SKCodec.Create(stream)
      ?? throw new InvalidOperationException($"Could not decode image '{imagePath}'.");

    return (codec.Info.Width, codec.Info.Height);
  }

  private static SKBitmap CompositeOntoWhite(SKBitmap source)
  {
    var opaque = new SKBitmap(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
    using var canvas = new SKCanvas(opaque);
    canvas.Clear(SKColors.White);
    canvas.DrawBitmap(source, 0f, 0f, SKSamplingOptions.Default);
    return opaque;
  }

  private static (byte[] bytes, int width, int height) EncodeToJpegUnderLimit(
    SKBitmap original,
    int maxBytes,
    int maxWidth
  )
  {
    var targetWidth = Math.Min(original.Width, maxWidth);

    while (true)
    {
      SKBitmap? resizedBitmap = null;
      var working = original;

      if (targetWidth < original.Width)
      {
        var targetHeight = Math.Max(1, (int)Math.Round(original.Height * ((double)targetWidth / original.Width)));
        resizedBitmap = original.Resize(new SKImageInfo(targetWidth, targetHeight), CubicSampling)
          ?? throw new InvalidOperationException("Failed to resize bitmap.");
        working = resizedBitmap;
      }

      try
      {
        using var image = SKImage.FromBitmap(working);
        long smallestSize = 0;

        for (var quality = DefaultQuality; quality >= MinQuality; quality -= QualityStep)
        {
          using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
          smallestSize = data.Size;

          if (data.Size <= maxBytes)
          {
            return (data.ToArray(), working.Width, working.Height);
          }
        }

        if (targetWidth <= 320)
        {
          throw new InvalidOperationException(
            $"Unable to compress image under {maxBytes:N0} bytes (smallest size at {working.Width}x{working.Height} was {smallestSize:N0} bytes)."
          );
        }

        targetWidth = Math.Max(320, (int)(working.Width * 0.85));
      }
      finally
      {
        resizedBitmap?.Dispose();
      }
    }
  }

  private static string? ComputeUpdatedIndexMdContent(
    string content,
    string oldFileName,
    string newFileName
  )
  {
    var document = Markdown.Parse(content);
    var metaBlock = document
      .OfType<FencedCodeBlock>()
      .FirstOrDefault(block =>
        block.Arguments is not null &&
        block.Arguments.Contains(MetaFence)
      );

    if (metaBlock is null)
    {
      return null;
    }

    var start = metaBlock.Span.Start;
    var length = Math.Min(content.Length - start, metaBlock.Span.End - start + 1);
    var metaSlice = content.Substring(start, length);

    var updatedSlice = OpenGraphImageJsonRegex().Replace(
      metaSlice,
      match =>
      {
        var currentValue = match.Groups[2].Value;
        var normalizedCurrent = currentValue.Replace('\\', '/');
        var currentFileName = Path.GetFileName(normalizedCurrent);

        if (string.Equals(currentFileName, oldFileName, StringComparison.OrdinalIgnoreCase) is false)
        {
          return match.Value;
        }

        var nextValue = string.Concat(
          currentValue.AsSpan(0, currentValue.Length - currentFileName.Length),
          newFileName
        );

        return $"{match.Groups[1].Value}{nextValue}{match.Groups[3].Value}";
      },
      1
    );

    if (string.Equals(metaSlice, updatedSlice, StringComparison.Ordinal))
    {
      return null;
    }

    return string.Concat(content.AsSpan(0, start), updatedSlice, content.AsSpan(start + length));
  }
}