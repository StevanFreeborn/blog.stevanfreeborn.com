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
      PublicationRkey = "3m2testpubrkey",
    };

    StandardSiteUriBuilder.TryBuildPublicationUri(options)
      .Should().Be("at://did:plc:abc123/site.standard.publication/3m2testpubrkey");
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
    var options = new StandardSiteOptions { Did = "did:plc:abc123" };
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
      StandardDocumentRkey = "3m2customrkey2",
    };

    StandardSiteUriBuilder.ResolveDocumentRkey(post).Should().Be("3m2customrkey2");
  }
}