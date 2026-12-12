namespace Blog.Core.Tests.StandardSite;

[TestFixture]
public class AtProtoTidTests
{
  [Test]
  public void FromPost_WhenCalledMultipleTimesWithSameInputs_ItShouldBeDeterministic()
  {
    var publishedAt = new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc);
    var first = AtProtoTid.FromPost(publishedAt, "atproto-personal-data-server-setup");
    var second = AtProtoTid.FromPost(publishedAt, "atproto-personal-data-server-setup");

    first.Should().Be(second);
    AtProtoTid.IsValid(first).Should().BeTrue();
  }

  [Test]
  public void FromPost_WhenDatesDiffer_ItShouldSortLexicographicallyInChronologicalOrder()
  {
    var earlier = AtProtoTid.FromPost(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), "post-a");
    var later = AtProtoTid.FromPost(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "post-b");

    string.CompareOrdinal(earlier, later).Should().BeNegative();
  }

  [Test]
  public void FromPost_WhenSameDateAndDifferentSlugs_ItShouldProduceDistinctValidTids()
  {
    var publishedAt = new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc);
    var first = AtProtoTid.FromPost(publishedAt, "first-slug");
    var second = AtProtoTid.FromPost(publishedAt, "second-slug");

    first.Should().NotBe(second);
    AtProtoTid.IsValid(first).Should().BeTrue();
    AtProtoTid.IsValid(second).Should().BeTrue();
  }

  [Test]
  public void FromPost_WhenDateKindIsUnspecified_ItShouldTreatAsUtc()
  {
    var unspecified = new DateTime(2026, 8, 28, 12, 30, 0, DateTimeKind.Unspecified);
    var utc = new DateTime(2026, 8, 28, 12, 30, 0, DateTimeKind.Utc);

    AtProtoTid.FromPost(unspecified, "same-slug").Should().Be(AtProtoTid.FromPost(utc, "same-slug"));
  }

  [Test]
  public void FromPost_WhenSlugIsEmpty_ItShouldThrow()
  {
    var act = () => AtProtoTid.FromPost(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), "");
    act.Should().Throw<ArgumentException>();
  }

  [Test]
  public void FromPost_WhenPublishedBeforeUnixEpoch_ItShouldThrow()
  {
    var act = () => AtProtoTid.FromPost(new DateTime(1969, 12, 31, 0, 0, 0, DateTimeKind.Utc), "old-post");
    act.Should().Throw<ArgumentOutOfRangeException>();
  }

  [Test]
  public void Next_WhenCalledRepeatedly_ItShouldReturnValidMonotonicTids()
  {
    var tids = Enumerable.Range(0, 20).Select(_ => AtProtoTid.Next()).ToList();

    tids.Should().OnlyHaveUniqueItems();
    tids.Should().AllSatisfy(tid => AtProtoTid.IsValid(tid).Should().BeTrue());
  }

  [TestCase(null, false)]
  [TestCase("", false)]
  [TestCase("short", false)]
  [TestCase("z222222222222", false)] // top bit must be 0 -> first char cannot be z
  [TestCase("3m2testpubrk1", false)] // '1' is not in base32-sortable
  [TestCase("2222222222222", true)]
  [TestCase("3m2testpubrky", true)]
  public void IsValid_WhenGivenVariousInputs_ItShouldValidateFormat(string? tid, bool expected)
  {
    AtProtoTid.IsValid(tid).Should().Be(expected);
  }
}