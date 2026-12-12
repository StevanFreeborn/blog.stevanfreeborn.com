using System.Net.Http.Headers;
using System.Text;

namespace Blog.Cli.Tests.AtProto;

[TestFixture]
public class AtProtoClientTests
{
  private const string PdsUrl = "https://pds.example.com";

  [Test]
  public async Task CreateSessionAsync_WhenValidCredentials_ItShouldPostAndReturnSession()
  {
    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .WithContent("""{"identifier":"stevan.bsky.social","password":"secret-app-password"}""")
      .Respond("application/json", """{"did":"did:plc:testdid","handle":"stevan.bsky.social","accessJwt":"jwt-token","refreshJwt":"refresh-token"}""");

    var client = new AtProtoClient(mockHttp.ToHttpClient());

    var session = await client.CreateSessionAsync(PdsUrl, "stevan.bsky.social", "secret-app-password");

    session.Did.Should().Be("did:plc:testdid");
    session.Handle.Should().Be("stevan.bsky.social");
    session.AccessJwt.Should().Be("jwt-token");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task ListRecordsAsync_WhenPaginatedWithCursor_ItShouldFetchAllPages()
  {
    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("repo", "did:plc:testdid")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .WithQueryString("limit", "100")
      .Respond("application/json", """
        {
          "records": [
            {
              "uri": "at://did:plc:testdid/site.standard.document/3m2first00001",
              "cid": "bafyreione",
              "value": {
                "$type": "site.standard.document",
                "site": "at://did:plc:testdid/site.standard.publication/3m2pub0000001",
                "title": "First",
                "publishedAt": "2026-01-01T00:00:00Z"
              }
            }
          ],
          "cursor": "page-2"
        }
        """);

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("repo", "did:plc:testdid")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .WithQueryString("limit", "100")
      .WithQueryString("cursor", "page-2")
      .Respond("application/json", """
        {
          "records": [
            {
              "uri": "at://did:plc:testdid/site.standard.document/3m2second0002",
              "cid": "bafyreitwo",
              "value": {
                "$type": "site.standard.document",
                "site": "at://did:plc:testdid/site.standard.publication/3m2pub0000001",
                "title": "Second",
                "publishedAt": "2026-01-02T00:00:00Z"
              }
            }
          ]
        }
        """);

    var client = new AtProtoClient(mockHttp.ToHttpClient());

    var records = await client.ListRecordsAsync(
      PdsUrl,
      "did:plc:testdid",
      StandardSiteUriBuilder.DocumentCollection,
      AtProtoJsonContext.Default.ListRecordsResponseDocumentRecord
    );

    records.Should().HaveCount(2);
    records[0].Rkey.Should().Be("3m2first00001");
    records[1].Rkey.Should().Be("3m2second0002");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task PutRecordAsync_WhenCalled_ItShouldSendBearerAuthAndPayload()
  {
    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithHeaders("Authorization", "Bearer jwt-token")
      .WithPartialContent("\"rkey\":\"3m2pub0000001\"")
      .Respond("application/json", """{"uri":"at://did:plc:testdid/site.standard.publication/3m2pub0000001","cid":"bafyreipub"}""");

    var client = new AtProtoClient(mockHttp.ToHttpClient());

    var request = new PutRecordRequest<PublicationRecord>
    {
      Repo = "did:plc:testdid",
      Collection = StandardSiteUriBuilder.PublicationCollection,
      Rkey = "3m2pub0000001",
      Record = new PublicationRecord
      {
        Url = "https://blog.stevanfreeborn.com",
        Name = "journal",
      },
    };

    var response = await client.PutRecordAsync(
      PdsUrl,
      "jwt-token",
      request,
      AtProtoJsonContext.Default.PutRecordRequestPublicationRecord
    );

    response.Uri.Should().Be("at://did:plc:testdid/site.standard.publication/3m2pub0000001");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task UploadBlobAsync_WhenCalled_ItShouldSendRawBytesAndReturnBlobRef()
  {
    var bytes = Encoding.UTF8.GetBytes("fake-jpeg-bytes");
    var expectedCid = AtProtoCid.ComputeRawCid(bytes);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.uploadBlob")
      .WithHeaders("Authorization", "Bearer jwt-token")
      .With(req => req.Content?.Headers.ContentType?.MediaType == "image/jpeg")
      .Respond("application/json", $$"""
        {
          "blob": {
            "$type": "blob",
            "ref": { "$link": "{{expectedCid}}" },
            "mimeType": "image/jpeg",
            "size": {{bytes.Length}}
          }
        }
        """);

    var client = new AtProtoClient(mockHttp.ToHttpClient());

    var blob = await client.UploadBlobAsync(PdsUrl, "jwt-token", bytes, "image/jpeg");

    blob.Ref.Link.Should().Be(expectedCid);
    blob.MimeType.Should().Be("image/jpeg");
    blob.Size.Should().Be(bytes.Length);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task CreateSessionAsync_WhenErrorStatusReturned_ItShouldThrowHttpRequestException()
  {
    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond(HttpStatusCode.Unauthorized, "application/json", """{"error":"AuthenticationRequired"}""");

    var client = new AtProtoClient(mockHttp.ToHttpClient());

    var act = async () => await client.CreateSessionAsync(PdsUrl, "user", "bad-password");

    await act.Should().ThrowAsync<HttpRequestException>()
      .WithMessage("*401*AuthenticationRequired*");
  }
}