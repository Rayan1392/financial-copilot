namespace FinancialCopilot.Application.FinancialData.Technical.Universe;

/// <summary>
/// Feature 199 B11 groundwork: a read-only census of the stored instrument catalogue, grouped by the raw TSETMC codes
/// (market code, instrument kind, first four ISIN characters). It exists so the universe classification rules (share,
/// fund, index, right, bond, option…) are written from what production actually holds, not guessed. Nothing is
/// classified here.
/// </summary>
public interface IInstrumentKindCensusSource
{
    /// <summary>One entry per stored catalogue row (an instrument may have rows from several providers).</summary>
    Task<IReadOnlyList<CensusInstrument>> ListInstrumentsAsync(CancellationToken cancellationToken);

    /// <summary>Distinct trading days with a positive close and the last such day, per instrument code.</summary>
    Task<IReadOnlyList<CensusBarStats>> ListBarStatsAsync(CancellationToken cancellationToken);
}

public sealed record CensusInstrument(
    long InstrumentCode,
    string ProviderName,
    string Isin,
    string Symbol,
    string Name,
    string MarketCode,
    string InstrumentKind,
    bool IsActive);

public sealed record CensusBarStats(long InstrumentCode, int Bars, DateOnly LastTradingDate);

public sealed record InstrumentKindCensusRequest(int MinimumBars = 200, int ExamplesPerGroup = 5, int RecentTradingDays = 30)
{
    public string? Validate() =>
        MinimumBars is < 1 or > 5000 ? "minimumBars must be between 1 and 5000."
        : ExamplesPerGroup is < 0 or > 50 ? "examples must be between 0 and 50."
        : RecentTradingDays is < 1 or > 3650 ? "recentDays must be between 1 and 3650."
        : null;
}

public sealed record InstrumentKindCensus(
    DateOnly AsOf,
    int MinimumBars,
    DateOnly RecentSince,
    int Instruments,
    int InstrumentsWithoutBars,
    IReadOnlyList<InstrumentKindGroup> Groups);

/// <summary>
/// One raw code combination. <c>WithMinimumBars</c>: instruments with at least the requested number of trading days;
/// <c>TradedRecently</c>: last trade on or after <c>RecentSince</c>.
/// </summary>
public sealed record InstrumentKindGroup(
    string MarketCode,
    string InstrumentKind,
    string IsinPrefix,
    int Instruments,
    int Active,
    int WithBars,
    int WithMinimumBars,
    int TradedRecently,
    IReadOnlyList<InstrumentKindExample> Examples);

public sealed record InstrumentKindExample(long InstrumentCode, string Symbol, string Name, string Isin, bool IsActive, int Bars, DateOnly? LastTradingDate);

/// <summary>Builds the census; pure, so it is tested without a database.</summary>
public static class InstrumentKindCensusBuilder
{
    public static InstrumentKindCensus Build(
        IReadOnlyList<CensusInstrument> rows,
        IReadOnlyList<CensusBarStats> barStats,
        InstrumentKindCensusRequest request,
        DateOnly asOf,
        DateOnly recentSince)
    {
        var stats = barStats.ToDictionary(item => item.InstrumentCode);

        // One entry per instrument code: the active row first, then the row with the longest ISIN, then provider name,
        // so a code that several providers store is counted once.
        var instruments = rows
            .GroupBy(row => row.InstrumentCode)
            .Select(group => group
                .OrderByDescending(row => row.IsActive)
                .ThenByDescending(row => row.Isin.Length)
                .ThenBy(row => row.ProviderName, StringComparer.Ordinal)
                .First())
            .ToList();

        var groups = instruments
            .GroupBy(item => (Market: Clean(item.MarketCode), Kind: Clean(item.InstrumentKind), Prefix: IsinPrefix(item.Isin)))
            .Select(group =>
            {
                var members = group
                    .Select(item => (Item: item, Stats: stats.GetValueOrDefault(item.InstrumentCode)))
                    .ToList();
                return new InstrumentKindGroup(
                    group.Key.Market,
                    group.Key.Kind,
                    group.Key.Prefix,
                    members.Count,
                    members.Count(member => member.Item.IsActive),
                    members.Count(member => member.Stats is not null),
                    members.Count(member => member.Stats is { } value && value.Bars >= request.MinimumBars),
                    members.Count(member => member.Stats is { } value && value.LastTradingDate >= recentSince),
                    members
                        .OrderByDescending(member => member.Item.IsActive)
                        .ThenByDescending(member => member.Stats?.Bars ?? 0)
                        .ThenBy(member => member.Item.Symbol, StringComparer.Ordinal)
                        .Take(request.ExamplesPerGroup)
                        .Select(member => new InstrumentKindExample(
                            member.Item.InstrumentCode, member.Item.Symbol, member.Item.Name, member.Item.Isin,
                            member.Item.IsActive, member.Stats?.Bars ?? 0, member.Stats?.LastTradingDate))
                        .ToList());
            })
            .OrderByDescending(group => group.Instruments)
            .ThenBy(group => group.MarketCode, StringComparer.Ordinal)
            .ThenBy(group => group.InstrumentKind, StringComparer.Ordinal)
            .ThenBy(group => group.IsinPrefix, StringComparer.Ordinal)
            .ToList();

        return new InstrumentKindCensus(
            asOf,
            request.MinimumBars,
            recentSince,
            instruments.Count,
            instruments.Count(item => !stats.ContainsKey(item.InstrumentCode)),
            groups);
    }

    private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? "(empty)" : value.Trim();

    private static string IsinPrefix(string isin) =>
        string.IsNullOrWhiteSpace(isin) ? "(empty)" : isin.Trim()[..Math.Min(4, isin.Trim().Length)].ToUpperInvariant();
}
