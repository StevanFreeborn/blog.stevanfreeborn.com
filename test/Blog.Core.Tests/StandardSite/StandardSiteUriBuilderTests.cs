namespace Blog.Core.Tests.StandardSite;

[TestFixture]
public class StandardSiteUriBuilderTests
{
  [Test]
  public void TryBuildPublicationUri_WhenUnconfigured_ItShouldReturnNull()
  {
    var options = new StandardSiteOptions();

    StandardSiteUriBuilder.TryBuildPublicationUri(options).Should().BeNull();
  }

  [Test]
  public void TryBuildPublicationUri_WhenConfigured_ItShouldReturnAtUri()
  {
    var options = new StandardSiteOptions
    {
      Did = "did:plc:abc123",
      PublicationRkey = "3m2testpubrky",
    };

    StandardSiteUriBuilder.TryBuildPublicationUri(options)
      .Should().Be("at://did:plc:abc123/site.standard.publication/3m2testpubrky");
  }

  [Test]
  public void TryBuildDocumentUri_WhenDidMissing_ItShouldReturnNull()
  {
    var options = new StandardSiteOptions();
    var post = new Post { Slug = "my-post", PublishedAt = new DateTime(2026, 1, 1) };

    StandardSiteUriBuilder.TryBuildDocumentUri(options, post).Should().BeNull();
  }

  [Test]
  public void TryBuildDocumentUri_WhenNoOverride_ItShouldUseDeterministicTid()
  {
    var options = new StandardSiteOptions
    {
      Did = "did:plc:abc123",
      PublicationRkey = "3m2testpubrky",
    };
    var post = new Post
    {
      Slug = "my-post",
      PublishedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    var expectedRkey = AtProtoTid.FromPost(post.PublishedAt, post.Slug);
    var uri = StandardSiteUriBuilder.TryBuildDocumentUri(options, post);

    uri.Should().Be($"at://did:plc:abc123/site.standard.document/{expectedRkey}");
  }

  [Test]
  public void ResolveDocumentRkey_WhenOverridePresent_ItShouldReturnOverride()
  {
    var post = new Post
    {
      Slug = "renamed-post",
      PublishedAt = new DateTime(2026, 1, 1),
      StandardDocumentRkey = "3m2customrky2",
    };

    StandardSiteUriBuilder.ResolveDocumentRkey(post).Should().Be("3m2customrky2");
  }

  [TestCase("not-a-did", "3m2testpubrky")]
  [TestCase("did:plc:abc123", "")]
  [TestCase("did:plc:abc123", "not-a-tid")]
  [TestCase("did:plc:abc123", "3m2testpubrkey")]
  public void StandardSiteOptions_WhenDidOrPublicationRkeyIsInvalid_IsConfiguredShouldBeFalse(string did, string publicationRkey)
  {
    var options = new StandardSiteOptions
    {
      Did = did,
      PublicationRkey = publicationRkey,
    };

    options.IsConfigured.Should().BeFalse();
  }

  [Test]
  public void TryBuildDocumentUri_WhenPublicationRkeyMissingOrInvalid_ItShouldReturnNull()
  {
    var post = new Post
    {
      Slug = "my-post",
      PublishedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    StandardSiteUriBuilder.TryBuildDocumentUri(new StandardSiteOptions { Did = "did:plc:abc123" }, post)
      .Should().BeNull();

    StandardSiteUriBuilder.TryBuildDocumentUri(
      new StandardSiteOptions { Did = "did:plc:abc123", PublicationRkey = "invalid-rkey" },
      post
    ).Should().BeNull();
  }

  [TestCase("not-a-tid")]
  [TestCase("at://did:plc:abc123/site.standard.document/3m2testpubrky")]
  [TestCase("z222222222222")]
  public void ResolveDocumentRkey_WhenOverrideIsInvalidTid_ItShouldThrowFormatException(string invalidRkey)
  {
    var post = new Post
    {
      Slug = "renamed-post",
      PublishedAt = new DateTime(2026, 1, 1),
      StandardDocumentRkey = invalidRkey,
    };

    var act = () => StandardSiteUriBuilder.ResolveDocumentRkey(post);

    act.Should().Throw<FormatException>();
  }

  [TestCase("")]
  [TestCase("   ")]
  [TestCase("/relative/path")]
  [TestCase("ftp://blog.stevanfreeborn.com")]
  public void TryBuildCanonicalUrl_WhenSiteUrlIsMissingOrInvalid_ItShouldReturnNull(string siteUrl)
  {
    var options = new StandardSiteOptions { SiteUrl = siteUrl };

    StandardSiteUriBuilder.TryBuildCanonicalUrl(options).Should().BeNull();
    StandardSiteUriBuilder.TryBuildCanonicalUrl(options, "my-post").Should().BeNull();
  }

  [TestCase("https://blog.stevanfreeborn.com", null, "https://blog.stevanfreeborn.com/")]
  [TestCase("https://blog.stevanfreeborn.com/", "", "https://blog.stevanfreeborn.com/")]
  [TestCase("https://blog.stevanfreeborn.com/", "/", "https://blog.stevanfreeborn.com/")]
  [TestCase("https://blog.stevanfreeborn.com/", "my-post", "https://blog.stevanfreeborn.com/my-post")]
  [TestCase("https://blog.stevanfreeborn.com", "/my-post/", "https://blog.stevanfreeborn.com/my-post")]
  public void TryBuildCanonicalUrl_WhenSiteUrlIsValid_ItShouldNormalizeAndBuildUrl(
    string siteUrl,
    string? path,
    string expected
  )
  {
    var options = new StandardSiteOptions { SiteUrl = siteUrl };

    StandardSiteUriBuilder.TryBuildCanonicalUrl(options, path).Should().Be(expected);
  }
}