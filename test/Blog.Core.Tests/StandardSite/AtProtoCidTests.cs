using System.Text;

namespace Blog.Core.Tests.StandardSite;

[TestFixture]
public class AtProtoCidTests
{
  [Test]
  public void ComputeRawCid_WhenGivenEmptyBytes_ItShouldMatchAtProtoRawCidTestVector()
  {
    var cid = AtProtoCid.ComputeRawCid([]);

    cid.Should().Be("bafkreihdwdcefgh4dqkjv67uzcmw7ojee6xedzdetojuzjevtenxquvyku");
  }

  [Test]
  public void ComputeRawCid_WhenGivenPayload_ItShouldBeDeterministicAndStartWithBafkrei()
  {
    var data = Encoding.UTF8.GetBytes("hello standard.site");

    var first = AtProtoCid.ComputeRawCid(data);
    var second = AtProtoCid.ComputeRawCid(data);

    first.Should().StartWith("bafkrei");
    first.Should().Be(second);
    first.Should().NotBe(AtProtoCid.ComputeRawCid(Encoding.UTF8.GetBytes("different")));
  }
}