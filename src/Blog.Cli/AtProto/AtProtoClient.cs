using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Blog.Cli.AtProto;

public sealed class AtProtoClient : IAtProtoClient
{
  private static readonly TimeSpan DefaultBaseRetryDelay = TimeSpan.FromMilliseconds(500);
  private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

  private readonly HttpClient _httpClient;
  private readonly int _maxRetries;
  private readonly TimeSpan _baseRetryDelay;

  public AtProtoClient(
    HttpClient httpClient,
    int maxRetries = 3,
    TimeSpan? baseRetryDelay = null
  )
  {
    ArgumentNullException.ThrowIfNull(httpClient);
    ArgumentOutOfRangeException.ThrowIfNegative(maxRetries);

    _httpClient = httpClient;
    _maxRetries = maxRetries;
    _baseRetryDelay = baseRetryDelay ?? DefaultBaseRetryDelay;
  }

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

    using var response = await SendWithRetryAsync(
      () => new HttpRequestMessage(HttpMethod.Post, url)
      {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
      },
      cancellationToken
    );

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

      var pageUrl = queryBuilder.ToString();

      using var response = await SendWithRetryAsync(
        () => new HttpRequestMessage(HttpMethod.Get, pageUrl),
        cancellationToken
      );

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

    using var response = await SendWithRetryAsync(
      () =>
      {
        var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
          Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessJwt);
        return message;
      },
      cancellationToken
    );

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

    using var response = await SendWithRetryAsync(
      () =>
      {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);

        var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
          Content = content,
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessJwt);
        return message;
      },
      cancellationToken
    );

    var uploaded = await ReadResponseAsync(response, AtProtoJsonContext.Default.UploadBlobResponse, cancellationToken);
    return uploaded.Blob;
  }

  private async Task<HttpResponseMessage> SendWithRetryAsync(
    Func<HttpRequestMessage> requestFactory,
    CancellationToken cancellationToken
  )
  {
    for (var attempt = 0; ; attempt++)
    {
      using var request = requestFactory();
      var response = await _httpClient.SendAsync(request, cancellationToken);

      if (attempt < _maxRetries && IsTransientStatus(response.StatusCode))
      {
        var delay = GetRetryDelay(response, attempt);
        response.Dispose();

        if (delay > TimeSpan.Zero)
        {
          await Task.Delay(delay, cancellationToken);
        }

        continue;
      }

      return response;
    }
  }

  private static bool IsTransientStatus(HttpStatusCode statusCode) =>
    statusCode is
      HttpStatusCode.TooManyRequests or
      HttpStatusCode.InternalServerError or
      HttpStatusCode.BadGateway or
      HttpStatusCode.ServiceUnavailable or
      HttpStatusCode.GatewayTimeout;

  private TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
  {
    var retryAfter = response.Headers.RetryAfter;

    if (retryAfter?.Delta is { } delta)
    {
      return ClampDelay(delta);
    }

    if (retryAfter?.Date is { } date)
    {
      return ClampDelay(date - DateTimeOffset.UtcNow);
    }

    if (_baseRetryDelay <= TimeSpan.Zero)
    {
      return TimeSpan.Zero;
    }

    var exponentialMs = _baseRetryDelay.TotalMilliseconds * Math.Pow(2, attempt);
    return ClampDelay(TimeSpan.FromMilliseconds(exponentialMs));
  }

  private static TimeSpan ClampDelay(TimeSpan delay)
  {
    if (delay <= TimeSpan.Zero)
    {
      return TimeSpan.Zero;
    }

    return delay > MaxRetryDelay ? MaxRetryDelay : delay;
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