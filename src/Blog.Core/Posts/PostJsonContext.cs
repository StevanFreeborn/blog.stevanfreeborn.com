using System.Text.Json.Serialization;

namespace Blog.Posts;

[JsonSourceGenerationOptions(
  PropertyNameCaseInsensitive = true,
  AllowTrailingCommas = true
)]
[JsonSerializable(typeof(Post))]
[JsonSerializable(typeof(PostWithContent))]
internal sealed partial class PostJsonContext : JsonSerializerContext
{
}