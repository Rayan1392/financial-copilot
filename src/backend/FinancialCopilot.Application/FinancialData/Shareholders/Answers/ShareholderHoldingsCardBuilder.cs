using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>
/// Change 182 «holder-holdings» requirements 6, 7, 11–14 (OQ-358, OQ-359): the holders that match a typed name and the
/// shares each holds, from the newest lists. Pure: the caller reads the lists and the prices.
/// </summary>
public static class ShareholderHoldingsCardBuilder
{
    /// <summary>Holders shown in one card (OQ-358).</summary>
    public const int MaximumHolders = 8;

    /// <summary>A closing price older than this before the row's list date is not used for a value.</summary>
    public const int MaximumPriceAgeDays = 7;

    private const decimal RialPerToman = 10m;

    /// <summary>The matched holders, best first: rank, then all their holdings. Empty when none matches.</summary>
    public static IReadOnlyList<MatchedHolder> Match(HolderNameQuery query, IEnumerable<CurrentHolding> holdings) =>
        holdings
            .GroupBy(holding => holding.HolderKey, StringComparer.Ordinal)
            .Select(group => query.Rank(group.Key) is { } rank ? new MatchedHolder(group.Key, rank, group.ToArray()) : null)
            .OfType<MatchedHolder>()
            .ToArray();

    public static ShareholderHoldingsCard Build(
        HolderNameQuery query,
        IReadOnlyList<MatchedHolder> matched,
        IReadOnlyCollection<InstrumentClosingPrice> prices)
    {
        var byCode = prices.GroupBy(price => price.InstrumentCode).ToDictionary(group => group.Key, group => group.MaxBy(price => price.TradingDate)!);
        var holders = matched
            .Select(holder => (holder.Rank, Card: Holder(holder, byCode)))
            .OrderBy(item => item.Rank)
            .ThenByDescending(item => item.Card.TotalValueToman ?? -1m)
            .ThenBy(item => item.Card.Name, StringComparer.Ordinal)
            .Select(item => item.Card)
            .ToArray();
        return new ShareholderHoldingsCard(
            ShareholderHoldingsCard.CurrentSchemaVersion,
            query.Text,
            holders.Take(MaximumHolders).ToArray(),
            Math.Max(0, holders.Length - MaximumHolders));
    }

    private static ShareholderHoldingsHolder Holder(MatchedHolder holder, IReadOnlyDictionary<long, InstrumentClosingPrice> prices)
    {
        var asOf = holder.Holdings.Max(holding => holding.ListDate);
        var rows = holder.Holdings
            .Select(holding => (Holding: holding, Value: Value(holding, prices)))
            .OrderBy(item => item.Value is null ? 1 : 0)
            .ThenByDescending(item => item.Value ?? 0m)
            .ThenByDescending(item => item.Holding.Percent)
            .ThenBy(item => item.Holding.Symbol, StringComparer.Ordinal)
            .Select(item => new ShareholderHoldingRow(
                item.Holding.Symbol,
                item.Holding.CompanyName,
                item.Holding.Percent,
                item.Holding.Shares,
                item.Value,
                item.Holding.ListDate == asOf ? null : Day(item.Holding.ListDate)))
            .ToArray();
        var values = rows.Where(row => row.ValueToman is not null).Select(row => row.ValueToman!.Value).ToArray();
        // Several spellings of one name fold to one key; the most common display stands for the holder.
        var name = holder.Holdings
            .GroupBy(holding => holding.HolderName, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .First().Key;
        return new ShareholderHoldingsHolder(
            holder.Key,
            name,
            Day(asOf),
            rows.Length,
            values.Length > 0 ? values.Sum() : null,
            rows.Length - values.Length,
            rows);
    }

    private static decimal? Value(CurrentHolding holding, IReadOnlyDictionary<long, InstrumentClosingPrice> prices) =>
        prices.TryGetValue(holding.InstrumentCode, out var price) &&
        price.ClosingPriceRial > 0 &&
        price.TradingDate >= holding.ListDate.AddDays(-MaximumPriceAgeDays)
            ? holding.Shares * price.ClosingPriceRial / RialPerToman
            : null;

    private static MajorShareholdersDay Day(DateOnly date) => new(date, FiscalCalendarPolicy.ToJalali(date), false);
}

/// <summary>One holder that matched the typed name, with all its holdings in the newest lists.</summary>
public sealed record MatchedHolder(string Key, HolderMatchRank Rank, IReadOnlyList<CurrentHolding> Holdings);

/// <summary>
/// Change 182 «holder-holdings» requirements 8–17: typed name → stored lists (cached) → matched holders → prices of the
/// shown shares → card. No outbound call.
/// </summary>
public sealed class GetShareholderHoldingsCardUseCase(IShareholderHoldingsReader reader) : IGetShareholderHoldingsCardUseCase
{
    public async Task<ShareholderHoldingsResult> ExecuteAsync(string holderText, CancellationToken cancellationToken)
    {
        if (HolderNameQuery.Create(holderText) is not { } query)
            return new ShareholderHoldingsResult(null, ShareholderHoldingsFailure.QueryTooShort);

        var holdings = await reader.LoadCurrentAsync(cancellationToken);
        if (holdings.Count == 0) return new ShareholderHoldingsResult(null, ShareholderHoldingsFailure.NoLists);

        var matched = ShareholderHoldingsCardBuilder.Match(query, holdings);
        if (matched.Count == 0) return new ShareholderHoldingsResult(null, ShareholderHoldingsFailure.NoHolder);

        var rows = matched.SelectMany(holder => holder.Holdings).ToArray();
        var codes = rows.Select(holding => holding.InstrumentCode).Distinct().ToArray();
        // Older prices give no value (requirement 12), so they are not read.
        var since = rows.Min(holding => holding.ListDate).AddDays(-ShareholderHoldingsCardBuilder.MaximumPriceAgeDays);
        var prices = await reader.LoadClosingPricesAsync(codes, since, cancellationToken);
        return new ShareholderHoldingsResult(
            ShareholderHoldingsCardBuilder.Build(query, matched, prices), ShareholderHoldingsFailure.None);
    }
}
