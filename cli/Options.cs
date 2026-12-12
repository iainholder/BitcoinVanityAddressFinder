using System.Buffers;
using NBitcoin;

internal sealed class Options
{
    public Network Network { get; private set; } = Network.Main;
    public int Threads { get; private set; } = Math.Max(1, Environment.ProcessorCount - 1);
    public bool AddressOnly { get; private set; }
    private string? text;
    private bool prefix, suffix, ignoreCase;
    private int minLength = 3;

    public static Options Parse(string[] args)
    {
        var options = new Options();
        bool dictionary = false, hasLength = false;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"Missing value for {arg}.");
            int Number(int min, int max) => int.TryParse(Value(), out int n) && n >= min && n <= max
                ? n : throw new ArgumentException($"{arg} must be between {min} and {max}.");

            switch (arg)
            {
                case "--prefix": options.prefix = true; break;
                case "--suffix": options.suffix = true; break;
                case "--ignore-case": options.ignoreCase = true; break;
                case "--address-only": options.AddressOnly = true; break;
                case "--dictionary": dictionary = true; break;
                case "--min-length":
                    hasLength = true;
                    options.minLength = Number(3, 7);
                    break;
                case "--threads": options.Threads = Number(1, Environment.ProcessorCount); break;
                case "--network":
                    options.Network = Value().ToLowerInvariant() switch
                    {
                        "main" or "mainnet" => Network.Main,
                        "testnet" => Network.TestNet,
                        "regtest" => Network.RegTest,
                        _ => throw new ArgumentException("Choose main, testnet or regtest.")
                    };
                    break;
                default:
                    if (arg.StartsWith('-')) throw new ArgumentException($"Unknown option {arg}.");
                    if (options.text != null) throw new ArgumentException("Specify a single search string.");
                    options.text = arg;
                    break;
            }
        }

        if (dictionary == (options.text != null)) throw new ArgumentException("Specify either TEXT or --dictionary.");
        if (hasLength && !dictionary) throw new ArgumentException("--min-length requires --dictionary.");
        if (options.text is string text && (text.Length is < 1 or > 8 || !options.IsBase58(text)))
            throw new ArgumentException("Use 1–8 Base58 characters. Base58 excludes 0, O, I and lowercase l.");
        return options;
    }

    private bool IsBase58(string value) => value.All(c =>
        char.IsAsciiLetterOrDigit(c) && c != '0' && (ignoreCase || c is not ('O' or 'I' or 'l')));

    // Legacy test addresses span mfWx... through n4rZ... . After skipping
    // the first character, a prefix must fit the m range or the n range.
    private static readonly string LowestM = TestBoundary(0);
    private static readonly string HighestN = TestBoundary(255);

    private static string TestBoundary(byte fill)
    {
        var bytes = new byte[25];
        Array.Fill(bytes, fill);
        bytes[0] = 111; // TestNet and RegTest P2PKH version
        return NBitcoin.DataEncoders.Encoders.Base58.EncodeData(bytes)[1..];
    }

    private bool CanStartWith(string value)
    {
        if (!prefix || Network == Network.Main) return true;
        // Base58 sorts in ASCII order. Use only valid case variants.
        string high = ignoreCase ? value.ToLowerInvariant().Replace('l', 'L') : value;
        string low = ignoreCase ? value.ToUpperInvariant().Replace('I', 'i').Replace('O', 'o') : value;
        return high.AsSpan().SequenceCompareTo(LowestM.AsSpan(0, value.Length)) >= 0
            || low.AsSpan().SequenceCompareTo(HighestN.AsSpan(0, value.Length)) <= 0;
    }

    public PrefixFilter? CreatePrefixFilter() =>
        prefix && !ignoreCase && text != null ? new PrefixFilter(Network, text) : null;

    public Func<string, bool> CreateMatcher()
    {
        if (text != null)
        {
            if (!CanStartWith(text))
                throw new ArgumentException("This prefix is impossible on this network. Try --ignore-case or a different prefix.");
            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!prefix && !suffix) return address => address.Contains(text, comparison);
            return address => (!prefix || address.AsSpan(1).StartsWith(text, comparison))
                           && (!suffix || address.EndsWith(text, comparison));
        }

        using var stream = typeof(Options).Assembly.GetManifestResourceStream("Dictionary.txt")!;
        using var reader = new StreamReader(stream);
        var words = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        while (reader.ReadLine() is string word)
            if (word.Length >= minLength && IsBase58(word)) words.Add(word);

        if (!words.Any(CanStartWith))
            throw new ArgumentException("No dictionary word can start here on this network. Try --ignore-case.");

        // Build one read-only search index for all workers.
        if (!prefix && !suffix)
        {
            var search = SearchValues.Create(words.ToArray(),
                ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            return address => address.AsSpan().ContainsAny(search);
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
}
