using NBitcoin;
using NBitcoin.DataEncoders;

namespace Vanity.Core;

// Approximate match frequencies. Interior digits are modeled as independent,
// and overlapping words/positions can make the estimate optimistic.
internal sealed class SearchOdds(Network network, bool ignoreCase, bool prefix, bool suffix)
{
    private const string Alphabet = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
    private static readonly double[] MainFirst = FirstDigit(Network.Main);
    private static readonly double[] TestFirst = FirstDigit(Network.TestNet);
    private static readonly string LowestM = TestBoundary(0);
    private static readonly string HighestN = TestBoundary(255);
    private double starts, ends, anywhere;

    private static double[] FirstDigit(Network network)
    {
        var result = new double[128];
        foreach (char c in Alphabet)
            result[c] = new PrefixFilter(network, c.ToString()).Probability;
        return result;
    }

    private static string TestBoundary(byte fill)
    {
        var bytes = new byte[25];
        Array.Fill(bytes, fill);
        bytes[0] = 111;
        return Encoders.Base58.EncodeData(bytes)[1..];
    }

    private bool CanStart(string word)
    {
        if (network == Network.Main) return true;
        // Test addresses span mfWx... through n4rZ... . Compare valid case extremes.
        string high = ignoreCase ? word.ToLowerInvariant().Replace('l', 'L') : word;
        string low = ignoreCase ? word.ToUpperInvariant().Replace('I', 'i').Replace('O', 'o') : word;
        return high.AsSpan().SequenceCompareTo(LowestM.AsSpan(0, word.Length)) >= 0
            || low.AsSpan().SequenceCompareTo(HighestN.AsSpan(0, word.Length)) <= 0;
    }

    private int Variants(char c) =>
        ignoreCase && char.IsAsciiLetter(c) && c is not ('i' or 'I' or 'l' or 'L' or 'o' or 'O') ? 2 : 1;

    public bool Add(string word)
    {
        double single = 1;
        foreach (char c in word) single *= Variants(c) / 58d;
        ends += single;
        if (prefix && !CanStart(word)) return false;

        var distribution = network == Network.Main ? MainFirst : TestFirst;
        char first = word[0];
        double firstChance = ignoreCase && char.IsAsciiLetter(first)
            ? distribution[char.ToLowerInvariant(first)] + distribution[char.ToUpperInvariant(first)]
            : distribution[first];
        double start = firstChance * single * 58 / Variants(first);
        if (network == Network.Main && first == '1')
        {
            // Each extra leading '1' represents a zero byte.
            for (int i = 1; i < word.Length && word[i] == '1'; i++) start *= 58d / 256;
        }
        starts += start;
        anywhere += start + (33 - word.Length) * single;
        if (network == Network.Main && first == '1') anywhere += single * 58;
        return true;
    }

    public double ExpectedAttempts
    {
        get
        {
            double chance = (prefix, suffix) switch
            {
                (true, true) => starts * ends,
                (true, false) => starts,
                (false, true) => ends,
                _ => anywhere
            };
            return 1 / Math.Min(1, chance);
        }
    }
}
