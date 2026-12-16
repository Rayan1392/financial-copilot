using FinancialCopilot.Application.Authentication;
using System.Text.Json.Serialization;

namespace FinancialCopilot.Application.FinancialData.MarketViews;

public sealed record WatchlistQuote(
    string Symbol,
    decimal? LatestPrice,
    decimal? ChangePercent,
    DateTimeOffset? AsOf,
    string? SourceKind,
    bool IsStale,
    // The exchange session the price belongs to. AsOf is when it was observed or synced and can fall on a
    // later (even non-trading) day, so «last trade» labels must use this date.
    DateOnly? TradingDate = null);

public sealed record WatchlistView(
    IReadOnlyCollection<WatchlistQuote> Symbols,
    DateTimeOffset? AsOf);

public sealed record MarketIndexObservation(
    string Symbol,
    string Name,
    decimal? Value,
    decimal? ChangePercent,
    DateTimeOffset AsOf,
    string SourceKind,
    // Feature 213: points of the index since the previous session, and the last session values, oldest first.
    decimal? ChangeValue = null,
    IReadOnlyList<decimal>? History = null);

public sealed record MarketMover(
    string Symbol,
    string Name,
    decimal LatestPrice,
    decimal ChangePercent,
    DateTimeOffset AsOf,
    bool IsStale,
    // Exchange session of the price; see WatchlistQuote.TradingDate.
    DateOnly? TradingDate = null,
    // Feature 213: value traded in the session, in rials, when the daily trade is stored.
    decimal? TradeValue = null);

public sealed record MarketIndustryTrend(string Name, decimal ChangePercent);

public sealed record MarketSummary(
    IReadOnlyCollection<MarketIndexObservation> Indices,
    IReadOnlyCollection<MarketMover> TopGainers,
    IReadOnlyCollection<MarketMover> TopLosers,
    DateTimeOffset? AsOf,
    decimal? RealMoneyFlow,
    IReadOnlyCollection<MarketIndustryTrend>? TrendingIndustries,
    string? Insight)
{
    /// <summary>Feature 213: where the market is in its day and how fresh the data is.</summary>
    public MarketSummarySession? Session { get; init; }

    /// <summary>Feature 213: value traded and breadth of the listed-company universe in the latest session.</summary>
    public MarketSummaryActivity? Activity { get; init; }

    /// <summary>Feature 213: the latest session's companies with the highest value traded.</summary>
    public IReadOnlyCollection<MarketMover> TopByValue { get; init; } = [];

    /// <summary>Feature 213: how many companies share the top gain (or the deepest loss), e.g. all at the daily limit.</summary>
    public int GainersAtLimit { get; init; }

    public int LosersAtLimit { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<MarketSummarySessionState>))]
public enum MarketSummarySessionState
{
    PreOpen,
    Open,
    AfterClose,
    Closed,
    Holiday
}

/// <param name="LastDataAtUtc">When the newest quote of the universe was observed.</param>
/// <param name="LastTradingDate">The newest session any quote belongs to.</param>
/// <param name="IsLagging">Open, but the newest quote is older than the stale threshold.</param>
public sealed record MarketSummarySession(
    MarketSummarySessionState State,
    DateTimeOffset? LastDataAtUtc,
    DateOnly? LastTradingDate,
    bool IsLagging);

/// <param name="TradingDate">The session the value traded belongs to.</param>
/// <param name="TradeValue">Sum of value traded, in rials.</param>
/// <param name="TradeValueAverage">Average of the same sum over up to 20 earlier sessions; null without history.</param>
public sealed record MarketSummaryActivity(
    DateOnly TradingDate,
    decimal TradeValue,
    decimal? TradeValueAverage,
    int Advancing,
    int Declining,
    int Unchanged);

public interface IWatchlistService
{
    Task<WatchlistView> GetAsync(CurrentActor actor, CancellationToken cancellationToken);

    Task<WatchlistView> UpdateAsync(
        CurrentActor actor,
        IReadOnlyCollection<string> symbols,
        CancellationToken cancellationToken);
}

public interface IMarketSummaryService
{
    Task<MarketSummary> GetAsync(CancellationToken cancellationToken);
}

[JsonConverter(typeof(JsonStringEnumConverter<MarketPulseSessionState>))]
public enum MarketPulseSessionState
{
    PreOpen,
    Open,
    Intermission,
    Closed,
    Holiday,
    Unknown
}

[JsonConverter(typeof(JsonStringEnumConverter<MarketPulseFactStatus>))]
public enum MarketPulseFactStatus
{
    Available,
    Partial,
    Stale,
    Unavailable
}

public sealed record MarketPulseFact(
    string Code,
    string LabelFa,
    decimal? Value,
    string Unit,
    MarketPulseFactStatus Status,
    string? Reason);

public sealed record MarketPulseBreadth(
    int? Advancing,
    int? Declining,
    int? Unchanged,
    int IncludedInstruments,
    int ExcludedInstruments,
    MarketPulseFactStatus Status,
    string? Reason);

public sealed record MarketPulseIndustryDriver(
    string IndustryCode,
    string IndustryName,
    decimal ChangePercent,
    int InstrumentCount);

public sealed record MarketPulseComparison(
    string Window,
    int RequiredSessions,
    int AvailableSessions,
    decimal? BaselineAverage,
    decimal? ChangePercent,
    MarketPulseFactStatus Status,
    string? Reason);

public sealed record MarketPulseEvidence(
    string Dataset,
    string Provider,
    DateTimeOffset? WatermarkUtc,
    int IncludedRecords,
    int ExcludedRecords,
    string Unit,
    string Cutoff);

public sealed record MarketPulseSnapshot(
    Guid Id,
    DateOnly TradingDate,
    DateTimeOffset CapturedAtUtc,
    DateTimeOffset GeneratedAtUtc,
    string Segment,
    MarketPulseSessionState SessionState,
    string CadenceSlot,
    bool IsPartial,
    bool IsFinal,
    int Revision,
    Guid? SupersedesSnapshotId,
    string DefinitionVersion,
    DateTimeOffset? SourceWatermarkUtc,
    IReadOnlyCollection<MarketPulseFact> Facts,
    MarketPulseBreadth Breadth,
    IReadOnlyCollection<MarketPulseIndustryDriver> LeadingIndustries,
    IReadOnlyCollection<MarketPulseIndustryDriver> LaggingIndustries,
    IReadOnlyCollection<MarketPulseComparison> Comparisons,
    IReadOnlyCollection<MarketPulseEvidence> Evidence,
    string Disclaimer);

public sealed record MarketPulseHistoryPage(
    IReadOnlyCollection<MarketPulseSnapshot> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record MarketPulseHistoryQuery(
    DateOnly? From,
    DateOnly? To,
    MarketPulseSessionState? SessionState,
    bool? IsFinal,
    string? Segment,
    int Page = 1,
    int PageSize = 20);

public sealed class MarketPulseValidationException(string message) : Exception(message);

public sealed class MarketPulseAccessDeniedException(string message) : Exception(message);

public interface IMarketPulseService
{
    Task<MarketPulseSnapshot> GetLatestAsync(
        CurrentActor actor,
        string? segment,
        CancellationToken cancellationToken);

    Task<MarketPulseHistoryPage> GetHistoryAsync(
        CurrentActor actor,
        MarketPulseHistoryQuery query,
        CancellationToken cancellationToken);
}

public interface IMarketPulseSnapshotGenerator
{
    Task<MarketPulseSnapshot> CaptureAsync(string? segment, CancellationToken cancellationToken);
}

public interface IMarketViewCache
{
    Task<MarketSummary?> GetSummaryAsync(CancellationToken cancellationToken);

    Task SetSummaryAsync(MarketSummary summary, CancellationToken cancellationToken);

    Task InvalidateAsync(CancellationToken cancellationToken);
}
