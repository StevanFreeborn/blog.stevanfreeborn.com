namespace Blog.Tests.EndToEnd;

[TestFixture]
public class StandardSiteTests : BlogTest
{
  [Test]
  public async Task WellKnownPublication_WhenConfigured_ItShouldReturnPublicationUri()
  {
    var response = await Page.APIRequest.GetAsync("/.well-known/site.standard.publication");

    response.Status.Should().Be((int)HttpStatusCode.OK);
    response.Headers["content-type"].Should().Contain("text/plain");
    var body = await response.TextAsync();
    body.Should().Be("at://did:plc:testblogdid123456789/site.standard.publication/3m2testpubrky");
  }

  [Test]
  public async Task WellKnownPublication_WhenUnconfigured_ItShouldReturnNotFound()
  {
    await using var factory = new UnconfiguredStandardSiteHostFactory();
    using var client = new HttpClient { BaseAddress = new Uri(factory.ServerAddress) };

    var response = await client.GetAsync("/.well-known/site.standard.publication");

    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
  }

  [Test]
  public async Task PostPage_WhenDidSetWithoutPublicationRkey_ItShouldNotRenderStandardSiteDocumentLink()
  {
    await using var factory = new PartialStandardSiteHostFactory();
    using var client = new HttpClient { BaseAddress = new Uri(factory.ServerAddress) };

    var html = await client.GetStringAsync("/test-blog");

    html.Should().NotContain("rel=\"site.standard.document\"");
  }

  private sealed class UnconfiguredStandardSiteHostFactory : BlogHostFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      base.ConfigureWebHost(builder);
      builder.ConfigureTestServices(services =>
      {
        services.AddSingleton(Options.Create(new StandardSiteOptions()));
      });
    }
  }

  private sealed class PartialStandardSiteHostFactory : BlogHostFactory<Program>
  {
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
      base.ConfigureWebHost(builder);
      builder.ConfigureTestServices(services =>
      {
        services.AddSingleton(Options.Create(new StandardSiteOptions
        {
          Did = "did:plc:testblogdid123456789",
          PublicationRkey = string.Empty,
        }));
      });
    }
  }
}