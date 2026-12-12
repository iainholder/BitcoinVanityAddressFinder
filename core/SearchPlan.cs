using System.Buffers;
using NBitcoin;

namespace Vanity.Core;

public sealed class SearchPlan
{
    public const int MaxTextLength = 16;
    private static readonly Lazy<string[]> Dictionary = new(() =>
    {
        using var stream = typeof(SearchPlan).Assembly.GetManifestResourceStream("Dictionary.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    });

    private static readonly Lazy<string[]> ExactWords = new(() => LoadWords(false));
    private static readonly Lazy<string[]> FoldedWords = new(() => LoadWords(true));

    private static string[] LoadWords(bool ignoreCase) => Dictionary.Value
        .Where(w => w.Length >= 3 && IsBase58(w, ignoreCase))
        .Distinct(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
        .OrderByDescending(w => w.Length).ToArray();

    private static string[] Words(bool ignoreCase) => (ignoreCase ? FoldedWords : ExactWords).Value;
    public static int MaxWordLength(bool ignoreCase) => Words(ignoreCase)[0].Length;

    private static bool IsBase58(string value, bool ignoreCase) => value.All(c =>
        char.IsAsciiLetterOrDigit(c) && c != '0' && (ignoreCase || c is not ('O' or 'I' or 'l')));

    public Network Network { get; }
    public string Summary { get; }
    public double ExpectedAttempts { get; }
    internal PrefixFilter? Filter { get; }
    internal Func<string, bool> Matches { get; }

    public SearchPlan(Network network, string? text, int minLength, bool ignoreCase, bool prefix, bool suffix)
    {
        Network = network;
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var odds = new SearchOdds(network, ignoreCase, prefix, suffix);
        if (text != null)
        {
            if (text.Length is < 1 or > MaxTextLength || !IsBase58(text, ignoreCase))
                throw new ArgumentException($"Use 1–{MaxTextLength} Base58 characters. Base58 excludes 0, O, I and lowercase l.");
            if (!odds.Add(text))
                throw new ArgumentException("This prefix is impossible on this network. Try --ignore-case or a different prefix.");
            if (prefix && !ignoreCase) Filter = new PrefixFilter(network, text);
            Matches = !prefix && !suffix
                ? address => address.Contains(text, comparison)
                : address => (!prefix || address.AsSpan(1).StartsWith(text, comparison))
                          && (!suffix || address.EndsWith(text, comparison));
            Summary = "";
        }
        else
        {
            int max = MaxWordLength(ignoreCase);
            if (minLength < 3 || minLength > max)
                throw new ArgumentException($"Minimum word length must be 3–{max} for this case setting.");

            var words = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            int starts = 0;
            foreach (var word in Words(ignoreCase))
            {
                if (word.Length < minLength) break;
                bool canStart = odds.Add(word);
                if (canStart) starts++;
                if (canStart || suffix) words.Add(word);
            }
            if (starts == 0)
                throw new ArgumentException("No eligible prefix words on this network. Try ignoring case or changing the minimum.");
            Summary = prefix && suffix
                ? $"Eligible words: {starts:N0} prefix, {words.Count:N0} suffix"
                : $"Eligible words: {words.Count:N0}";
            Matches = DictionaryMatcher(words, comparison, prefix, suffix);
        }
        ExpectedAttempts = odds.ExpectedAttempts;
    }

    private static Func<string, bool> DictionaryMatcher(HashSet<string> words, StringComparison comparison,
        bool prefix, bool suffix)
    {
        if (!prefix && !suffix)
        {
            var search = new Lazy<SearchValues<string>>(() => SearchValues.Create(words.ToArray(), comparison));
            return address => address.AsSpan().ContainsAny(search.Value);
        }

        var lookup = words.GetAlternateLookup<ReadOnlySpan<char>>();
        var lengths = words.Select(word => word.Length).Distinct().Order().ToArray();
        bool MatchesEdge(ReadOnlySpan<char> address, bool start)
        {
            foreach (int length in lengths)
            {
                if (length > address.Length) break;
                if (lookup.Contains(start ? address[..length] : address[^length..])) return true;
            }
            return false;
        }

        return address => (!prefix || MatchesEdge(address.AsSpan(1), true))
                       && (!suffix || MatchesEdge(address, false));
    }

    public string Estimate(double rate)
    {
        if (!double.IsFinite(rate) || rate <= 0) return "Measuring speed…";
        double seconds = ExpectedAttempts / rate;
        string duration = seconds switch
        {
            < 1 => "under 1 second",
            < 60 => $"{seconds:N1} seconds",
            < 3600 => $"{seconds / 60:N1} minutes",
            < 86400 => $"{seconds / 3600:N1} hours",
            < 31557600 => $"{seconds / 86400:N1} days",
            < 31557600e6 => $"{seconds / 31557600:N1} years",
            _ => $"{seconds / 31557600:E2} years"
        };
        return (seconds >= 86400 ? "Warning: long search. " : "") + $"Estimated average: {duration}";
    }
}
