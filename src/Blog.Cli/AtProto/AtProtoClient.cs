using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Blog.Cli.AtProto;

public sealed class AtProtoClient(HttpClient httpClient) : IAtProtoClient
{
  private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

  public async Task<CreateSessionResponse> CreateSessionAsync(
    string pdsUrl,
    string identifier,
    string appPassword,
    CancellationToken cancellationToken = default
  )
  {
    var baseUrl = NormalizeBaseUrl(pdsUrl);
    var url = $"{baseUrl}/xrpc/com.atproto.server.createSession";
    var payload = new CreateSessionRequest(identifier, appPassword);
    var json = JsonSerializer.Serialize(payload, AtProtoJsonContext.Default.CreateSessionRequest);

    using var request = new HttpRequestMessage(HttpMethod.Post, url)
    {
      Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    using var response = await _httpClient.SendAsync(request, cancellationToken);
    return await ReadResponseAsync(response, AtProtoJsonContext.Default.CreateSessionResponse, cancellationToken);
  }

  public async Task<List<RecordEntry<TRecord>>> ListRecordsAsync<TRecord>(
    string pdsUrl,
    string repo,
    string collection,
    JsonTypeInfo<ListRecordsResponse<TRecord>> responseTypeInfo,
    CancellationToken cancellationToken = default
  )
  {
    var baseUrl = NormalizeBaseUrl(pdsUrl);
    var results = new List<RecordEntry<TRecord>>();
    string? cursor = null;

    do
    {
      var queryBuilder = new StringBuilder();
      queryBuilder.Append($"{baseUrl}/xrpc/com.atproto.repo.listRecords");
      queryBuilder.Append($"?repo={Uri.EscapeDataString(repo)}");
      queryBuilder.Append($"&collection={Uri.EscapeDataString(collection)}");
      queryBuilder.Append("&limit=100");

      if (string.IsNullOrWhiteSpace(cursor) is false)
      {
        queryBuilder.Append($"&cursor={Uri.EscapeDataString(cursor)}");
      }

      using var request = new HttpRequestMessage(HttpMethod.Get, queryBuilder.ToString());
      using var response = await _httpClient.SendAsync(request, cancellationToken);
      var page = await ReadResponseAsync(response, responseTypeInfo, cancellationToken);

      results.AddRange(page.Records);
      cursor = string.IsNullOrWhiteSpace(page.Cursor) ? null : page.Cursor;
    }
    while (cursor is not null);

    return results;
  }

  public async Task<PutRecordResponse> PutRecordAsync<TRecord>(
    string pdsUrl,
    string accessJwt,
    PutRecordRequest<TRecord> request,
    JsonTypeInfo<PutRecordRequest<TRecord>> requestTypeInfo,
    CancellationToken cancellationToken = default
  )
  {
    var baseUrl = NormalizeBaseUrl(pdsUrl);
    var url = $"{baseUrl}/xrpc/com.atproto.repo.putRecord";
    var json = JsonSerializer.Serialize(request, requestTypeInfo);

    using var message = new HttpRequestMessage(HttpMethod.Post, url)
    {
      Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessJwt);

    using var response = await _httpClient.SendAsync(message, cancellationToken);
    return await ReadResponseAsync(response, AtProtoJsonContext.Default.PutRecordResponse, cancellationToken);
  }

  public async Task<BlobRef> UploadBlobAsync(
    string pdsUrl,
    string accessJwt,
    byte[] data,
    string mimeType,
    CancellationToken cancellationToken = default
  )
  {
    var baseUrl = NormalizeBaseUrl(pdsUrl);
    var url = $"{baseUrl}/xrpc/com.atproto.repo.uploadBlob";

    using var content = new ByteArrayContent(data);
    content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);

    using var message = new HttpRequestMessage(HttpMethod.Post, url)
    {
      Content = content,
    };
    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessJwt);

    using var response = await _httpClient.SendAsync(message, cancellationToken);
    var uploaded = await ReadResponseAsync(response, AtProtoJsonContext.Default.UploadBlobResponse, cancellationToken);
    return uploaded.Blob;
  }

  private static string NormalizeBaseUrl(string pdsUrl)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(pdsUrl);
    return pdsUrl.Trim().TrimEnd('/');
  }

  private static async Task<T> ReadResponseAsync<T>(
    HttpResponseMessage response,
    JsonTypeInfo<T> typeInfo,
    CancellationToken cancellationToken
  )
  {
    var body = await response.Content.ReadAsStringAsync(cancellationToken);

    if (response.IsSuccessStatusCode is false)
    {
      throw new HttpRequestException(
        $"ATProto XRPC request to '{response.RequestMessage?.RequestUri}' failed with {(int)response.StatusCode} ({response.StatusCode}): {body}",
        null,
        response.StatusCode
      );
    }

    var result = JsonSerializer.Deserialize(body, typeInfo);
    return result ?? throw new InvalidOperationException($"ATProto XRPC response from '{response.RequestMessage?.RequestUri}' was empty.");
  }
}