using NBitcoin;

namespace Vanity.Core;

public sealed class VanitySearch(SearchPlan plan)
{
    private long attempts;
    public long Attempts => Interlocked.Read(ref attempts);

    public Key Run(int threads, CancellationToken token)
    {
        Key? result = null;
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = token };
        try
        {
            Parallel.For(0, threads, parallel, (_, state) =>
            {
                var worker = new SearchWorker(plan.Network, plan.Matches, plan.Filter);
                while (!state.ShouldExitCurrentIteration)
                {
                    var key = worker.SearchBatch(out int count);
                    Interlocked.Add(ref attempts, count);
                    if (key == null) continue;
                    if (Interlocked.CompareExchange(ref result, key, null) != null) key.Dispose();
                    state.Stop();
                    break;
                }
            });
            return result ?? throw new InvalidOperationException("Search ended without a result.");
        }
        catch
        {
            result?.Dispose();
            throw;
        }
    }
}
