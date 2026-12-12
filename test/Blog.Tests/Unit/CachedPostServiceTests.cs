using Microsoft.Extensions.Caching.Memory;

namespace Blog.Tests.Unit;

[TestFixture]
class CachedPostServiceTests
{
  private Mock<IPostService> _innerMock = null!;
  private MemoryCache _cache = null!;
  private CachedPostService _sut = null!;

  [SetUp]
  public void SetUp()
  {
    _innerMock = new Mock<IPostService>();
    _cache = new MemoryCache(new MemoryCacheOptions());
    _sut = new CachedPostService(_innerMock.Object, _cache);
  }

  [TearDown]
  public void TearDown()
  {
    _cache.Dispose();
  }

  [Test]
  public async Task GetPostsAsync_WhenCalledMultipleTimes_ItShouldInvokeInnerServiceOnceAndReturnCachedPosts()
  {
    var expected = new List<Post>
    {
      new()
      {
        Title = "Cached Post",
        Lead = "Lead",
        Slug = "cached-post",
        IsPublished = true,
        PublishedAt = new DateTime(2026, 8, 28),
        ReadingTimeMinutes = 2,
      },
    };

    _innerMock.Setup(x => x.GetPostsAsync()).ReturnsAsync(expected);

    var first = await _sut.GetPostsAsync();
    var second = await _sut.GetPostsAsync();

    first.Should().BeSameAs(expected);
    second.Should().BeSameAs(expected);
    _innerMock.Verify(x => x.GetPostsAsync(), Times.Once);
  }

  [Test]
  public async Task GetPostAsync_WhenPostExistsAndCalledMultipleTimes_ItShouldInvokeInnerServiceOnceAndReturnCachedPost()
  {
    var expected = new PostWithContent
    {
      Title = "Single Post",
      Lead = "Lead",
      Slug = "single-post",
      IsPublished = true,
      PublishedAt = new DateTime(2026, 8, 28),
      ReadingTimeMinutes = 3,
      Content = "<p>Body</p>",
    };

    _innerMock.Setup(x => x.GetPostAsync("single-post")).ReturnsAsync(expected);

    var first = await _sut.GetPostAsync("single-post");
    var second = await _sut.GetPostAsync("single-post");

    first.Should().BeSameAs(expected);
    second.Should().BeSameAs(expected);
    _innerMock.Verify(x => x.GetPostAsync("single-post"), Times.Once);
  }

  [Test]
  public async Task GetPostAsync_WhenPostDoesNotExist_ItShouldNotCacheNullResult()
  {
    var recovered = new PostWithContent
    {
      Title = "Recovered Post",
      Lead = "Lead",
      Slug = "missing-post",
      IsPublished = true,
      PublishedAt = new DateTime(2026, 8, 28),
      ReadingTimeMinutes = 1,
      Content = "<p>Recovered</p>",
    };

    _innerMock
      .SetupSequence(x => x.GetPostAsync("missing-post"))
      .ReturnsAsync((PostWithContent?)null)
      .ReturnsAsync(recovered);

    var first = await _sut.GetPostAsync("missing-post");
    var second = await _sut.GetPostAsync("missing-post");

    first.Should().BeNull();
    second.Should().BeSameAs(recovered);
    _innerMock.Verify(x => x.GetPostAsync("missing-post"), Times.Exactly(2));
  }

  [Test]
  public async Task GetPostAsync_WhenSlugsDiffer_ItShouldCacheEachSlugIndependently()
  {
    var firstPost = new PostWithContent
    {
      Title = "First",
      Slug = "first",
      IsPublished = true,
      Content = "<p>First</p>",
    };
    var secondPost = new PostWithContent
    {
      Title = "Second",
      Slug = "second",
      IsPublished = true,
      Content = "<p>Second</p>",
    };

    _innerMock.Setup(x => x.GetPostAsync("first")).ReturnsAsync(firstPost);
    _innerMock.Setup(x => x.GetPostAsync("second")).ReturnsAsync(secondPost);

    (await _sut.GetPostAsync("first")).Should().BeSameAs(firstPost);
    (await _sut.GetPostAsync("second")).Should().BeSameAs(secondPost);
    (await _sut.GetPostAsync("first")).Should().BeSameAs(firstPost);

    _innerMock.Verify(x => x.GetPostAsync("first"), Times.Once);
    _innerMock.Verify(x => x.GetPostAsync("second"), Times.Once);
  }
}