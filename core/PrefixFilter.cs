using System.Buffers.Binary;
using System.Numerics;
using NBitcoin;
using NBitcoin.DataEncoders;

namespace Vanity.Core;

// Reject impossible prefixes before calculating the checksum and encoding Base58.
// Compare only the high 64 bits of the hash. Boundary cases and suffixes are
// always checked by the full string matcher.
internal sealed class PrefixFilter
{
    private readonly List<(ulong Low, ulong High)> ranges = [];

    public PrefixFilter(Network network, string text)
    {
        if (network == Network.Main)
        {
            // An additional leading '1' requires a zero first hash byte.
            if (text[0] == '1')
                ranges.Add((0, ulong.MaxValue >> 8));
            else
                AddRanges(text, 0);
        }
        else
        {
            AddRanges("m" + text, 111);
            AddRanges("n" + text, 111);
        }
    }

    private void AddRanges(string digits, int version)
    {
        // Each trailing Base58 digit multiplies the prefix interval by 58.
        // Strip the version byte and intersect with the 20-byte hash + 4-byte checksum.
        var prefix = new BigInteger(Encoders.Base58.DecodeData(digits), isUnsigned: true, isBigEndian: true);
        var origin = (BigInteger)version << 192;
        var limit = BigInteger.One << 192;
        // A nonzero first hash byte means at least 2^184 (32 digits).
        // Test addresses always have 34 digits including the network character.
        int minDigits = version == 0 ? 32 : 34;
        var firstScale = BigInteger.Pow(58, minDigits - digits.Length);
        for (var scale = firstScale; prefix * scale < origin + limit; scale *= 58)
        {
            var low = BigInteger.Max(0, prefix * scale - origin);
            var high = BigInteger.Min(limit - 1, (prefix + 1) * scale - 1 - origin);
            if (low <= high)
                ranges.Add(((ulong)(low >> 128), (ulong)(high >> 128)));
        }
    }

    internal double Probability => ranges.Sum(r => (double)(r.High - r.Low) + 1) / Math.Pow(2, 64);

    public bool Allows(ReadOnlySpan<byte> hash)
    {
        ulong value = BinaryPrimitives.ReadUInt64BigEndian(hash);
        foreach (var (low, high) in ranges)
            if (value >= low && value <= high) return true;
        return false;
    }
}
