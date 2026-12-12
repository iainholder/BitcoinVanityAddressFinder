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
        for (int length = 1; length <= 8; length++)
        {
            var filter = new PrefixFilter(network, address.Substring(1, length));
            if (!filter.Allows(hash)) throw new Exception($"Missed a {length}-character prefix on {network}.");
        }
    }
}
Console.WriteLine("Batch and prefix checks passed.");
