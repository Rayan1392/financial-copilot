using System.Text.Json;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Benchmarks.Hedging;

/// <summary>
/// The representative benchmark's input (design B.11): a read-only export of every underlying's unexpired puts and ask
/// levels, market data only. Produced once by an admin read with the owner's approval (see
/// <c>specs/188-protective-put-planner/verification.md</c>); holdings are 0.1×, 1× and 10× each underlying's median
/// put open interest.
/// </summary>
public sealed record HedgeSnapshot(IReadOnlyList<HedgeSnapshotUnderlying> Underlyings)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static HedgeSnapshot Load(string path) =>
        JsonSerializer.Deserialize<HedgeSnapshot>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException("The snapshot file is empty.");

    public IReadOnlyList<HedgeBenchmarkCase> Cases()
    {
        var scale = HedgeScale.For(HedgeBenchmarkChains.Costs);
        var cases = new List<HedgeBenchmarkCase>();
        foreach (var underlying in Underlyings)
        {
            var expiries = underlying.Expiries
                .Select(expiry => new HedgeExpiry(expiry.Expiry, expiry.DaysToExpiry, HedgeItemSet.Create(scale, expiry.Puts.Select(put =>
                    new HedgePutQuote(put.Symbol, put.StrikeRial, put.ContractSize, put.Asks.Select(ask => new HedgeAskLevel(ask.PriceRial, ask.Contracts)).ToList())))))
                .ToList();
            var interests = underlying.Expiries.SelectMany(expiry => expiry.Puts).Select(put => put.OpenInterest).Where(oi => oi > 0).Order().ToArray();
            var median = interests.Length == 0 ? 100 : Math.Max(1, interests[interests.Length / 2]);
            var size = underlying.Expiries.SelectMany(expiry => expiry.Puts).Select(put => put.ContractSize).DefaultIfEmpty(1_000).First();
            foreach (var (label, contracts) in new[] { ("0.1×", Math.Max(1, median / 10)), ("1×", median), ("10×", median * 10) })
            {
                var request = new HedgeRequest(contracts * size, underlying.PriceRial);
                cases.Add(new HedgeBenchmarkCase($"{underlying.Symbol} {label} median OI", request, scale, expiries));
            }
        }

        return cases;
    }
}

public sealed record HedgeSnapshotUnderlying(string Symbol, long PriceRial, IReadOnlyList<HedgeSnapshotExpiry> Expiries);

public sealed record HedgeSnapshotExpiry(DateOnly Expiry, int DaysToExpiry, IReadOnlyList<HedgeSnapshotPut> Puts);

public sealed record HedgeSnapshotPut(string Symbol, long StrikeRial, long ContractSize, long OpenInterest, IReadOnlyList<HedgeSnapshotAsk> Asks);

public sealed record HedgeSnapshotAsk(long PriceRial, long Contracts);
