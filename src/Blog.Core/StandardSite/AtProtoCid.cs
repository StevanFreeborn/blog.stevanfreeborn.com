using System.Security.Cryptography;
using System.Text;

namespace Blog.Core.StandardSite;

public static class AtProtoCid
{
  private const string Rfc4648LowercaseAlphabet = "abcdefghijklmnopqrstuvwxyz234567";

  public static string ComputeRawCid(ReadOnlySpan<byte> data)
  {
    Span<byte> digest = stackalloc byte[32];
    SHA256.HashData(data, digest);

    Span<byte> cidBytes = stackalloc byte[36];
    cidBytes[0] = 0x01; // CIDv1
    cidBytes[1] = 0x55; // raw multicodec
    cidBytes[2] = 0x12; // sha2-256
    cidBytes[3] = 0x20; // 32 bytes digest length
    digest.CopyTo(cidBytes[4..]);

    return "b" + EncodeBase32Lowercase(cidBytes);
  }

  private static string EncodeBase32Lowercase(ReadOnlySpan<byte> bytes)
  {
    var builder = new StringBuilder((bytes.Length * 8 + 4) / 5);
    var buffer = 0;
    var bitsLeft = 0;

    foreach (var b in bytes)
    {
      buffer = (buffer << 8) | b;
      bitsLeft += 8;

      while (bitsLeft >= 5)
      {
        bitsLeft -= 5;
        var index = (buffer >> bitsLeft) & 0x1F;
        builder.Append(Rfc4648LowercaseAlphabet[index]);
      }
    }

    if (bitsLeft > 0)
    {
      var index = (buffer << (5 - bitsLeft)) & 0x1F;
      builder.Append(Rfc4648LowercaseAlphabet[index]);
    }

    return builder.ToString();
  }
}