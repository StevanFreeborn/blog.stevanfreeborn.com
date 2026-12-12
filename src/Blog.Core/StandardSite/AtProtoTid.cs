using System.Security.Cryptography;
using System.Text;

namespace Blog.Core.StandardSite;

public static class AtProtoTid
{
  private const string Base32SortableAlphabet = "234567abcdefghijklmnopqrstuvwxyz";
  private const string ValidFirstChars = "234567abcdefghij";
  private const int TidLength = 13;

  private static readonly Lock SyncLock = new();
  private static long _lastMicros;

  public static string FromPost(DateTime publishedAt, string slug)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(slug);

    var utc = publishedAt.Kind == DateTimeKind.Unspecified
      ? DateTime.SpecifyKind(publishedAt, DateTimeKind.Utc)
      : publishedAt.ToUniversalTime();

    if (utc < DateTime.UnixEpoch)
    {
      throw new ArgumentOutOfRangeException(nameof(publishedAt), "PublishedAt must be on or after Unix epoch.");
    }

    var micros = (ulong)((utc - DateTime.UnixEpoch).Ticks / 10L) & 0x001F_FFFF_FFFF_FFFFUL;
    var hash = SHA256.HashData(Encoding.UTF8.GetBytes(slug));
    var clockId = (((ulong)hash[0] << 2) | ((ulong)hash[1] >> 6)) & 0x3FFUL;
    var combined = (micros << 10) | clockId;

    return Encode(combined);
  }

  public static string Next()
  {
    long micros;

    lock (SyncLock)
    {
      var currentMicros = (DateTime.UtcNow - DateTime.UnixEpoch).Ticks / 10L;
      micros = currentMicros > _lastMicros ? currentMicros : _lastMicros + 1;
      _lastMicros = micros;
    }

    var clockId = (ulong)RandomNumberGenerator.GetInt32(0, 1024);
    var combined = (((ulong)micros & 0x001F_FFFF_FFFF_FFFFUL) << 10) | clockId;

    return Encode(combined);
  }

  public static bool IsValid(string? tid)
  {
    if (string.IsNullOrEmpty(tid) || tid.Length != TidLength)
    {
      return false;
    }

    if (ValidFirstChars.Contains(tid[0]) is false)
    {
      return false;
    }

    for (var i = 1; i < TidLength; i++)
    {
      if (Base32SortableAlphabet.Contains(tid[i]) is false)
      {
        return false;
      }
    }

    return true;
  }

  private static string Encode(ulong value)
  {
    return string.Create(TidLength, value, static (span, val) =>
    {
      for (var i = TidLength - 1; i >= 0; i--)
      {
        span[i] = Base32SortableAlphabet[(int)(val & 0x1FUL)];
        val >>= 5;
      }
    });
  }
}