using System.Text;
using System.Text.Json;

namespace Blog.Cli.Tests.Sync;

[TestFixture]
public class StandardSiteSyncServiceTests
{
  private const string PdsUrl = "https://pds.example.com";
  private const string Did = "did:plc:testdid123456789";
  private const string PubRkey = "3m2testpubrky";

  private string _tempDir = string.Empty;
  private string _wwwrootDir = string.Empty;
  private string _postsDir = string.Empty;

  [SetUp]
  public void SetUp()
  {
    _tempDir = Path.Combine(Path.GetTempPath(), $"blog-sync-tests-{Guid.NewGuid():N}");
    _wwwrootDir = Path.Combine(_tempDir, "wwwroot");
    _postsDir = Path.Combine(_wwwrootDir, "posts");
    Directory.CreateDirectory(_postsDir);
  }

  [TearDown]
  public void TearDown()
  {
    if (Directory.Exists(_tempDir))
    {
      Directory.Delete(_tempDir, recursive: true);
    }
  }

  [Test]
  public async Task SyncAsync_WhenBlankSlatePds_ItShouldCreatePublicationAndPublishedDocuments()
  {
    var iconBytes = Encoding.UTF8.GetBytes("png-icon-data");
    var iconPath = Path.Combine(_wwwrootDir, "site-icon.png");
    await File.WriteAllBytesAsync(iconPath, iconBytes);
    var iconCid = AtProtoCid.ComputeRawCid(iconBytes);

    var coverBytes = Encoding.UTF8.GetBytes("jpg-cover-data");
    await CreatePostAsync(
      "first-post",
      title: "First Post",
      lead: "First lead",
      isPublished: true,
      publishedAt: "2026-08-28",
      body: "# Hello\n\nSome **markdown** content.",
      coverBytes: coverBytes,
      coverExtension: ".jpg"
    );
    var coverCid = AtProtoCid.ComputeRawCid(coverBytes);

    await CreatePostAsync(
      "draft-post",
      title: "Draft Post",
      lead: "Draft lead",
      isPublished: false,
      publishedAt: "2026-08-29",
      body: "Draft content"
    );

    using var mockHttp = new MockHttpMessageHandler();
    MockSessionAndEmptyLists(mockHttp);

    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.uploadBlob")
      .With(req => req.Content?.Headers.ContentType?.MediaType == "image/png")
      .Respond("application/json", BlobResponseJson(iconCid, "image/png", iconBytes.Length));

    PutRecordRequest<PublicationRecord>? capturedPubPut = null;
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.PublicationCollection)
      .With(req =>
      {
        var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        capturedPubPut = JsonSerializer.Deserialize(body, AtProtoJsonContext.Default.PutRecordRequestPublicationRecord);
        return true;
      })
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.publication/{{PubRkey}}","cid":"bafyreipub"}""");

    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.uploadBlob")
      .With(req => req.Content?.Headers.ContentType?.MediaType == "image/jpeg")
      .Respond("application/json", BlobResponseJson(coverCid, "image/jpeg", coverBytes.Length));

    var expectedDocRkey = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "first-post");
    PutRecordRequest<DocumentRecord>? capturedDocPut = null;
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.DocumentCollection)
      .With(req =>
      {
        var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        capturedDocPut = JsonSerializer.Deserialize(body, AtProtoJsonContext.Default.PutRecordRequestDocumentRecord);
        return true;
      })
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.document/{{expectedDocRkey}}","cid":"bafyreidoc"}""");

    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var result = await service.SyncAsync(CreateSyncOptions(iconPath));

    result.PublicationAction.Should().Be(SyncAction.Created);
    result.PublicationIconUploaded.Should().BeTrue();
    result.Documents.Should().ContainSingle();
    result.Documents[0].Slug.Should().Be("first-post");
    result.Documents[0].Rkey.Should().Be(expectedDocRkey);
    result.Documents[0].Action.Should().Be(SyncAction.Created);
    result.Documents[0].BlobUploaded.Should().BeTrue();
    result.OrphanedRecords.Should().BeEmpty();

    capturedPubPut.Should().NotBeNull();
    capturedPubPut!.Record.Url.Should().Be("https://blog.stevanfreeborn.com");
    capturedPubPut.Record.Icon!.Ref.Link.Should().Be(iconCid);
    capturedPubPut.Record.Preferences!.ShowInDiscover.Should().BeTrue();

    capturedDocPut.Should().NotBeNull();
    capturedDocPut!.Rkey.Should().Be(expectedDocRkey);
    capturedDocPut.Record.Path.Should().Be("/first-post");
    capturedDocPut.Record.UpdatedAt.Should().BeNull();
    capturedDocPut.Record.TextContent.Should().Contain("Hello");
    capturedDocPut.Record.TextContent.Should().NotContain("json meta");
    capturedDocPut.Record.CoverImage!.Ref.Link.Should().Be(coverCid);

    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenRecordsAndCidsMatch_ItShouldSkipUploadsAndPuts()
  {
    var iconBytes = Encoding.UTF8.GetBytes("png-icon-data");
    var iconPath = Path.Combine(_wwwrootDir, "site-icon.png");
    await File.WriteAllBytesAsync(iconPath, iconBytes);
    var iconCid = AtProtoCid.ComputeRawCid(iconBytes);

    var coverBytes = Encoding.UTF8.GetBytes("jpg-cover-data");
    await CreatePostAsync(
      "unchanged-post",
      title: "Unchanged",
      lead: "Same lead",
      isPublished: true,
      publishedAt: "2026-08-28",
      body: "Same body.",
      coverBytes: coverBytes,
      coverExtension: ".jpg"
    );
    var coverCid = AtProtoCid.ComputeRawCid(coverBytes);
    var docRkey = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "unchanged-post");
    var pubUri = StandardSiteUriBuilder.BuildPublicationUri(Did, PubRkey);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "{{pubUri}}",
              "cid": "bafyreipub",
              "value": {
                "$type": "site.standard.publication",
                "url": "https://blog.stevanfreeborn.com",
                "name": "journal",
                "description": "A blog by Stevan Freeborn",
                "icon": { "$type": "blob", "ref": { "$link": "{{iconCid}}" }, "mimeType": "image/png", "size": {{iconBytes.Length}} },
                "preferences": { "showInDiscover": true }
              }
            }
          ]
        }
        """);

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "at://{{Did}}/site.standard.document/{{docRkey}}",
              "cid": "bafyreidoc",
              "value": {
                "$type": "site.standard.document",
                "site": "{{pubUri}}",
                "path": "/unchanged-post",
                "title": "Unchanged",
                "description": "Same lead",
                "publishedAt": "2026-08-28T00:00:00Z",
                "textContent": "Same body.",
                "coverImage": { "$type": "blob", "ref": { "$link": "{{coverCid}}" }, "mimeType": "image/jpeg", "size": {{coverBytes.Length}} }
              }
            }
          ]
        }
        """);

    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var result = await service.SyncAsync(CreateSyncOptions(iconPath));

    result.PublicationAction.Should().Be(SyncAction.Skipped);
    result.PublicationIconUploaded.Should().BeFalse();
    result.Documents.Should().ContainSingle(x => x.Action == SyncAction.Skipped && x.BlobUploaded == false);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenPostContentEditedAndCoverUnchanged_ItShouldReuseBlobAndSetUpdatedAt()
  {
    var coverBytes = Encoding.UTF8.GetBytes("unchanged-cover");
    await CreatePostAsync(
      "edited-post",
      title: "New Title",
      lead: "Same lead",
      isPublished: true,
      publishedAt: "2026-08-28",
      body: "Updated body text.",
      coverBytes: coverBytes,
      coverExtension: ".jpg"
    );
    var coverCid = AtProtoCid.ComputeRawCid(coverBytes);
    var docRkey = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "edited-post");
    var pubUri = StandardSiteUriBuilder.BuildPublicationUri(Did, PubRkey);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "{{pubUri}}",
              "cid": "bafyreipub",
              "value": {
                "$type": "site.standard.publication",
                "url": "https://blog.stevanfreeborn.com",
                "name": "journal",
                "description": "A blog by Stevan Freeborn",
                "preferences": { "showInDiscover": true }
              }
            }
          ]
        }
        """);

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "at://{{Did}}/site.standard.document/{{docRkey}}",
              "cid": "bafyreidoc",
              "value": {
                "$type": "site.standard.document",
                "site": "{{pubUri}}",
                "path": "/edited-post",
                "title": "Old Title",
                "description": "Same lead",
                "publishedAt": "2026-08-28T00:00:00Z",
                "textContent": "Old body text.",
                "coverImage": { "$type": "blob", "ref": { "$link": "{{coverCid}}" }, "mimeType": "image/jpeg", "size": {{coverBytes.Length}} }
              }
            }
          ]
        }
        """);

    PutRecordRequest<DocumentRecord>? capturedDocPut = null;
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.DocumentCollection)
      .With(req =>
      {
        var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        capturedDocPut = JsonSerializer.Deserialize(body, AtProtoJsonContext.Default.PutRecordRequestDocumentRecord);
        return true;
      })
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.document/{{docRkey}}","cid":"bafyreidoc2"}""");

    var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 12, 5, 30, 0, TimeSpan.Zero));
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()), fixedTime);

    var result = await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    result.PublicationAction.Should().Be(SyncAction.Skipped);
    result.Documents.Should().ContainSingle(x => x.Action == SyncAction.Updated && x.BlobUploaded == false);
    capturedDocPut.Should().NotBeNull();
    capturedDocPut!.Record.Title.Should().Be("New Title");
    capturedDocPut.Record.UpdatedAt.Should().Be("2026-12-12T05:30:00Z");
    capturedDocPut.Record.CoverImage!.Ref.Link.Should().Be(coverCid);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenDryRunAndOrphanExists_ItShouldReportChangesAndOrphansWithoutWriting()
  {
    await CreatePostAsync("live-post", "Live", "Lead", true, "2026-08-28", "Body");
    var pubUri = StandardSiteUriBuilder.BuildPublicationUri(Did, PubRkey);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", """{"records":[]}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "at://{{Did}}/site.standard.document/3m2orphanaaaa",
              "cid": "bafyreiorphan",
              "value": {
                "$type": "site.standard.document",
                "site": "{{pubUri}}",
                "path": "/deleted-post",
                "title": "Deleted Post",
                "publishedAt": "2025-01-01T00:00:00Z"
              }
            }
          ]
        }
        """);

    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var result = await service.SyncAsync(CreateSyncOptions(publicationIconPath: null, dryRun: true));

    result.DryRun.Should().BeTrue();
    result.PublicationAction.Should().Be(SyncAction.Created);
    result.Documents.Should().ContainSingle(x => x.Action == SyncAction.Created);
    result.OrphanedRecords.Should().ContainSingle(x => x.Rkey == "3m2orphanaaaa" && x.Path == "/deleted-post");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenCoverImageExceeds1Mb_ItShouldThrowBeforeMakingAnyHttpCalls()
  {
    var oversizedBytes = new byte[1_000_001];
    await CreatePostAsync("big-post", "Big", "Lead", true, "2026-08-28", "Body", oversizedBytes, ".png");

    using var mockHttp = new MockHttpMessageHandler();
    // No HTTP expectations: pre-flight validation must fail before createSession.
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var act = async () => await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    await act.Should().ThrowAsync<InvalidOperationException>()
      .WithMessage("*optimize-images*");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenDuplicateDocumentRkey_ItShouldThrowBeforeMakingAnyHttpCalls()
  {
    const string sharedRkey = "3m2customrky2";
    await CreatePostAsync("first-post", "First", "Lead", true, "2026-08-28", "Body 1", standardDocumentRkey: sharedRkey);
    await CreatePostAsync("second-post", "Second", "Lead", true, "2026-08-28", "Body 2", standardDocumentRkey: sharedRkey);

    using var mockHttp = new MockHttpMessageHandler();
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var act = async () => await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    await act.Should().ThrowAsync<InvalidOperationException>()
      .WithMessage("*Duplicate*");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenPublicationRkeyIsInvalidTid_ItShouldThrowBeforeMakingAnyHttpCalls()
  {
    await CreatePostAsync("valid-post", "Valid", "Lead", true, "2026-08-28", "Body");

    using var mockHttp = new MockHttpMessageHandler();
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var invalidOptions = CreateSyncOptions(publicationIconPath: null) with { PublicationRkey = "not-a-tid" };

    var act = async () => await service.SyncAsync(invalidOptions);

    await act.Should().ThrowAsync<FormatException>();
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenTitleExceedsLexiconGraphemeLimit_ItShouldThrowBeforeMakingAnyHttpCalls()
  {
    var longTitle = new string('a', 501);
    await CreatePostAsync("long-title-post", longTitle, "Lead", true, "2026-08-28", "Body");

    using var mockHttp = new MockHttpMessageHandler();
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));

    var act = async () => await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    await act.Should().ThrowAsync<InvalidOperationException>()
      .WithMessage("*500 graphemes*");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenPublicationIconOmittedAndExistingIconPresent_ItShouldPreserveIconAndSkipPut()
  {
    await CreatePostAsync("unchanged-post", "Unchanged", "Same lead", true, "2026-08-28", "Same body.");
    var docRkey = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "unchanged-post");
    var pubUri = StandardSiteUriBuilder.BuildPublicationUri(Did, PubRkey);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "{{pubUri}}",
              "cid": "bafyreipub",
              "value": {
                "$type": "site.standard.publication",
                "url": "https://blog.stevanfreeborn.com",
                "name": "journal",
                "description": "A blog by Stevan Freeborn",
                "icon": { "$type": "blob", "ref": { "$link": "bafkreiexistingiconcid" }, "mimeType": "image/png", "size": 1234 },
                "preferences": { "showInDiscover": true }
              }
            }
          ]
        }
        """);

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "at://{{Did}}/site.standard.document/{{docRkey}}",
              "cid": "bafyreidoc",
              "value": {
                "$type": "site.standard.document",
                "site": "{{pubUri}}",
                "path": "/unchanged-post",
                "title": "Unchanged",
                "description": "Same lead",
                "publishedAt": "2026-08-28T00:00:00Z",
                "textContent": "Same body."
              }
            }
          ]
        }
        """);

    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var result = await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    result.PublicationAction.Should().Be(SyncAction.Skipped);
    result.PublicationIconUploaded.Should().BeFalse();
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenCoverImageChanges_ItShouldUploadNewBlobAndSetUpdatedAt()
  {
    var oldCoverBytes = Encoding.UTF8.GetBytes("old-cover");
    var oldCoverCid = AtProtoCid.ComputeRawCid(oldCoverBytes);
    var newCoverBytes = Encoding.UTF8.GetBytes("new-cover");
    var newCoverCid = AtProtoCid.ComputeRawCid(newCoverBytes);

    await CreatePostAsync(
      "cover-changed-post",
      title: "Same Title",
      lead: "Same lead",
      isPublished: true,
      publishedAt: "2026-08-28",
      body: "Same body.",
      coverBytes: newCoverBytes,
      coverExtension: ".jpg"
    );

    var docRkey = AtProtoTid.FromPost(new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc), "cover-changed-post");
    var pubUri = StandardSiteUriBuilder.BuildPublicationUri(Did, PubRkey);

    using var mockHttp = new MockHttpMessageHandler();
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");
    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "{{pubUri}}",
              "cid": "bafyreipub",
              "value": {
                "$type": "site.standard.publication",
                "url": "https://blog.stevanfreeborn.com",
                "name": "journal",
                "description": "A blog by Stevan Freeborn",
                "preferences": { "showInDiscover": true }
              }
            }
          ]
        }
        """);
    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", $$"""
        {
          "records": [
            {
              "uri": "at://{{Did}}/site.standard.document/{{docRkey}}",
              "cid": "bafyreidoc",
              "value": {
                "$type": "site.standard.document",
                "site": "{{pubUri}}",
                "path": "/cover-changed-post",
                "title": "Same Title",
                "description": "Same lead",
                "publishedAt": "2026-08-28T00:00:00Z",
                "textContent": "Same body.",
                "coverImage": { "$type": "blob", "ref": { "$link": "{{oldCoverCid}}" }, "mimeType": "image/jpeg", "size": {{oldCoverBytes.Length}} }
              }
            }
          ]
        }
        """);
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.uploadBlob")
      .With(req => req.Content?.Headers.ContentType?.MediaType == "image/jpeg")
      .Respond("application/json", BlobResponseJson(newCoverCid, "image/jpeg", newCoverBytes.Length));

    PutRecordRequest<DocumentRecord>? capturedDocPut = null;
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.DocumentCollection)
      .With(req =>
      {
        var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        capturedDocPut = JsonSerializer.Deserialize(body, AtProtoJsonContext.Default.PutRecordRequestDocumentRecord);
        return true;
      })
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.document/{{docRkey}}","cid":"bafyreidoc2"}""");

    var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 12, 7, 0, 0, TimeSpan.Zero));
    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()), fixedTime);
    var result = await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    result.Documents.Should().ContainSingle(x => x.Action == SyncAction.Updated && x.BlobUploaded);
    capturedDocPut!.Record.CoverImage!.Ref.Link.Should().Be(newCoverCid);
    capturedDocPut.Record.UpdatedAt.Should().Be("2026-12-12T07:00:00Z");
    mockHttp.VerifyNoOutstandingExpectation();
  }

  [Test]
  public async Task SyncAsync_WhenStandardDocumentRkeyOverridePresent_ItShouldUseOverrideRkey()
  {
    const string overrideRkey = "3m2customrky2";
    await CreatePostAsync("override-post", "Title", "Lead", true, "2026-08-28", "Body", standardDocumentRkey: overrideRkey);

    using var mockHttp = new MockHttpMessageHandler();
    MockSessionAndEmptyLists(mockHttp);
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent(StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.publication/{{PubRkey}}","cid":"bafyreipub"}""");
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.repo.putRecord")
      .WithPartialContent($"\"rkey\":\"{overrideRkey}\"")
      .Respond("application/json", $$"""{"uri":"at://{{Did}}/site.standard.document/{{overrideRkey}}","cid":"bafyreidoc"}""");

    var service = new StandardSiteSyncService(new AtProtoClient(mockHttp.ToHttpClient()));
    var result = await service.SyncAsync(CreateSyncOptions(publicationIconPath: null));

    result.Documents.Should().ContainSingle(x => x.Rkey == overrideRkey);
    mockHttp.VerifyNoOutstandingExpectation();
  }

  private StandardSiteSyncOptions CreateSyncOptions(string? publicationIconPath, bool dryRun = false) =>
    new()
    {
      PdsUrl = PdsUrl,
      Identifier = "stevan.bsky.social",
      AppPassword = "app-password",
      SiteUrl = "https://blog.stevanfreeborn.com/",
      PublicationRkey = PubRkey,
      PublicationName = "journal",
      PublicationDescription = "A blog by Stevan Freeborn",
      PublicationIconPath = publicationIconPath,
      PostsDirectory = _postsDir,
      WwwrootDirectory = _wwwrootDir,
      DryRun = dryRun,
    };

  private async Task CreatePostAsync(
    string slug,
    string title,
    string lead,
    bool isPublished,
    string publishedAt,
    string body,
    byte[]? coverBytes = null,
    string coverExtension = ".jpg",
    string? standardDocumentRkey = null
  )
  {
    var postDir = Path.Combine(_postsDir, slug);
    Directory.CreateDirectory(postDir);

    var openGraphLine = string.Empty;

    if (coverBytes is not null)
    {
      var imageName = $"og-image{coverExtension}";
      await File.WriteAllBytesAsync(Path.Combine(postDir, imageName), coverBytes);
      openGraphLine = $"""
        ,
          "openGraphImage": "posts/{slug}/{imageName}"
        """;
    }

    var rkeyLine = string.IsNullOrWhiteSpace(standardDocumentRkey)
      ? string.Empty
      : $"""
        ,
          "standardDocumentRkey": "{standardDocumentRkey}"
        """;

    var markdown = $$"""
      ```json meta
      {
        "title": "{{title}}",
        "lead": "{{lead}}",
        "isPublished": {{(isPublished ? "true" : "false")}},
        "publishedAt": "{{publishedAt}}"{{openGraphLine}}{{rkeyLine}}
      }
      ```

      {{body}}
      """;

    await File.WriteAllTextAsync(Path.Combine(postDir, "index.md"), markdown);
  }

  private static void MockSessionAndEmptyLists(MockHttpMessageHandler mockHttp)
  {
    mockHttp
      .Expect(HttpMethod.Post, $"{PdsUrl}/xrpc/com.atproto.server.createSession")
      .Respond("application/json", $$"""{"did":"{{Did}}","handle":"stevan.bsky.social","accessJwt":"jwt","refreshJwt":"ref"}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.PublicationCollection)
      .Respond("application/json", """{"records":[]}""");

    mockHttp
      .Expect(HttpMethod.Get, $"{PdsUrl}/xrpc/com.atproto.repo.listRecords")
      .WithQueryString("collection", StandardSiteUriBuilder.DocumentCollection)
      .Respond("application/json", """{"records":[]}""");
  }

  private static string BlobResponseJson(string cid, string mimeType, int size) =>
    $$$"""{"blob":{"$type":"blob","ref":{"$link":"{{{cid}}}"},"mimeType":"{{{mimeType}}}","size":{{{size}}}}}""";

  private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => utcNow;
  }
}