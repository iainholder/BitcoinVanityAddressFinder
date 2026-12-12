using System.Diagnostics;
using NBitcoin;

if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("""
        Usage: vanity TEXT [options]
               vanity --dictionary [--min-length N] [options]

        TEXT                Match 1–8 Base58 characters anywhere, case-sensitive
        --prefix            Match after the first network character
        --suffix            Match at the end (combine with --prefix for both)
        --ignore-case       Ignore letter case
        --dictionary        Match a word from the bundled dictionary
        --min-length N      Minimum dictionary word length (3–7, default 3)
        --network NAME      main (default), testnet or regtest
        --threads N         Worker count (default: logical processors minus one)
        --address-only      Discard the private key. Never fund this address.

        Press Ctrl+C to stop. The private key is printed once to the terminal.
        """);
    return 0;
}

try
{
    var options = Options.Parse(args);
    if (Console.IsOutputRedirected && !options.AddressOnly)
        throw new ArgumentException("Private keys require a terminal. Use --address-only for a disposable search.");

    var matches = options.CreateMatcher();
    var filter = options.CreatePrefixFilter();
    using var cancel = new CancellationTokenSource();
    ConsoleCancelEventHandler stop = (_, e) =>
    {
        e.Cancel = true;
        cancel.Cancel();
    };
    Console.CancelKeyPress += stop;
    try
    {
        Console.Error.WriteLine($"Searching {options.Network} with {options.Threads} worker(s). Press Ctrl+C to stop.");
        if (options.AddressOnly)
            Console.Error.WriteLine("Discarding the key. Never send funds to this address.");
        else
            Console.Error.WriteLine("The private key will appear in terminal scrollback. Keep it secret.");

        long attempts = 0;
        var clock = Stopwatch.StartNew();
        void Report()
        {
            long count = Interlocked.Read(ref attempts);
            Console.Error.WriteLine($"{clock.Elapsed:hh\\:mm\\:ss}  {count:N0} attempts  {count / clock.Elapsed.TotalSeconds:N0} keys/s");
        }

        string? result = null;
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = options.Threads, CancellationToken = cancel.Token };
        using var timer = new Timer(_ => Report(), null, 1000, 1000);
        Parallel.For(0, options.Threads, parallel, (_, state) =>
        {
            var worker = new SearchWorker(options.Network, matches, filter);
            while (!state.ShouldExitCurrentIteration)
            {
                using var key = worker.SearchBatch(out int count);
                Interlocked.Add(ref attempts, count);
                if (key == null) continue;
                state.Stop();
                string address = key.PubKey.GetAddress(ScriptPubKeyType.Legacy, options.Network).ToString();
                string output = options.AddressOnly ? address
                    : $"Address: {address}{Environment.NewLine}Private key (WIF): {key.GetWif(options.Network)}";
                Interlocked.CompareExchange(ref result, output, null);
                break;
            }
        });
        Report();
        Console.WriteLine(result);
        return 0;
    }
    catch (OperationCanceledException) when (cancel.IsCancellationRequested)
    {
        Console.Error.WriteLine("Search cancelled.");
        return 130;
    }
    finally
    {
        Console.CancelKeyPress -= stop;
    }
}
catch (ArgumentException error)
{
    Console.Error.WriteLine($"{error.Message} See --help for usage.");
    return 2;
}
