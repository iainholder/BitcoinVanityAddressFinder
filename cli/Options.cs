using Vanity.Core;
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
                    if (!int.TryParse(Value(), out options.minLength) || options.minLength < 3)
                        throw new ArgumentException("--min-length must be at least 3.");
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
        return options;
    }

    public SearchPlan CreatePlan() => new(Network, text, minLength, ignoreCase, prefix, suffix);
}
