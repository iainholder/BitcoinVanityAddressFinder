using Vanity.Core;
using NBitcoin;

var random = new Random(42);
foreach (var network in new[] { Network.Main, Network.TestNet, Network.RegTest })
{
    // Exercise both ends of the batch, including the zero tweak.
    foreach (int offset in new[] { 0, 1, 127, 255 })
    {
        int index = 0;
        string? candidate = null;
        var worker = new SearchWorker(network, address =>
        {
            candidate = address;
            return index++ == offset;
        }, null);
        using var key = worker.SearchBatch(out int attempts);
        if (key == null || attempts != offset + 1 ||
            key.PubKey.GetAddress(ScriptPubKeyType.Legacy, network).ToString() != candidate)
            throw new Exception($"Incorrect candidate at offset {offset} on {network}.");
    }

    // No real prefix may be filtered out, even for short or zero-padded addresses.
    var hash = new byte[20];
    for (int sample = 0; sample < 512; sample++)
    {
        random.NextBytes(hash);
        if (sample <= hash.Length) hash.AsSpan(0, sample).Clear();
        if (sample == hash.Length + 1) Array.Fill(hash, byte.MaxValue);
        var address = new KeyId(hash).GetAddress(network).ToString();
        for (int length = 1; length <= SearchPlan.MaxTextLength; length++)
        {
            var filter = new PrefixFilter(network, address.Substring(1, length));
            if (!filter.Allows(hash)) throw new Exception($"Missed a {length}-character prefix on {network}.");
        }
    }
}
Console.WriteLine("Batch and prefix checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
}

static void Reject(params string[] args)
{
    try { Options.Parse(args).CreatePlan(); }
    catch (ArgumentException) { return; }
    throw new Exception($"Unexpectedly allowed {string.Join(" ", args)}");
}

var longText = Options.Parse(["123456789ABCDEFG", "--suffix"]).CreatePlan();
Check(longText.Matches("1xxx123456789ABCDEFG"), "16-character suffix");
Check(longText.Estimate(1e7).Contains("Warning"), "Long duration warning");
Check(!longText.Estimate(0).Contains("Warning"), "Wait for throughput");
Reject("123456789ABCDEFGH");
Reject("--dictionary", "--min-length", "2");
Reject("--dictionary", "--min-length", "21");
Reject("--dictionary", "--min-length", "23", "--ignore-case");
Check(SearchPlan.MaxWordLength(false) == 20 && SearchPlan.MaxWordLength(true) == 22, "Word limits");
var longest = Options.Parse(["--dictionary", "--ignore-case", "--min-length", "22"]).CreatePlan();
Check(longest.Matches("1CounterrevoLutionaries"), "Longest case-folded word");
Check(!longest.Matches("1Counter"), "Minimum word length enforced");
var exact = Options.Parse(["--dictionary", "--min-length", "20"]).CreatePlan();
Check(exact.Matches("1Magnetohydrodynamics"), "Longest exact word");
var ten = Options.Parse(["--dictionary", "--min-length", "10", "--ignore-case"]).CreatePlan();
Check(ten.Summary.Contains($"{17683:N0}"), "Eligible word count");
var suffix = Options.Parse(["Az", "--suffix"]).CreatePlan();
var folded = Options.Parse(["Az", "--suffix", "--ignore-case"]).CreatePlan();
Check(Math.Abs(suffix.ExpectedAttempts - 58 * 58) < 0.001, "Suffix probability");
Check(Math.Abs(suffix.ExpectedAttempts / folded.ExpectedAttempts - 4) < 0.001, "Case-folded probability");
Check(suffix.Estimate(1e6).Contains("under 1 second"), "Short search estimate");
Console.WriteLine("Length, dictionary and estimate checks passed.");
