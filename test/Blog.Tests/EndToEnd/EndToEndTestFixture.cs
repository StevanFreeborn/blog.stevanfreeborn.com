namespace Blog.Tests.EndToEnd;

[SetUpFixture]
public class EndToEndTestFixture
{
  private static readonly Lazy<BlogHostFactory<Program>> LazyFactory = new(
    () => new BlogHostFactory<Program>()
  );

  public static BlogHostFactory<Program> Factory => LazyFactory.Value;

  [OneTimeTearDown]
  public async Task OneTimeTearDownAsync()
  {
    if (LazyFactory.IsValueCreated)
    {
      await LazyFactory.Value.DisposeAsync();
    }
  }
}