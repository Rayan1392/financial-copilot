using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

// Feature 188 part A: the underlyings that have listed options, with their counts. Read-only, free (OQ-401).

/// <summary>
/// Stored facts of one underlying with at least one unexpired listed contract, as the reader counts them. The
/// application decides what the facts mean (class, book freshness, order).
/// </summary>
/// <param name="Symbol">Display symbol (the company's exchange symbol when known), as the plain underlyings list.</param>
/// <param name="Isin">ISIN of the underlying, for the share / fund unit class (OQ-177); empty when unknown.</param>
/// <param name="UnderlyingTradingDate">Session of the underlying's latest quote; null without a quote.</param>
/// <param name="PutsWithAsk">Unexpired puts whose stored best level has an ask with volume.</param>
/// <param name="UnderlyingLastPrice">
/// Latest price of the underlying (rial) from the same quote the hedge engine reads; null without a quote. Change
/// hedge-input-form: the hedge form estimates a share count from an amount with it.
/// </param>
public sealed record OptionUnderlyingFacts(
    string Symbol,
    string Isin,
    DateOnly? UnderlyingTradingDate,
    int ActiveCalls,
    int ActivePuts,
    DateOnly NearestExpiry,
    DateOnly FarthestExpiry,
    long PutOpenInterest,
    int PutsWithAsk,
    decimal? UnderlyingLastPrice = null);

/// <summary>All underlyings with an unexpired listed contract and the last successful order-book sync.</summary>
public sealed record OptionUnderlyingFactsList(IReadOnlyList<OptionUnderlyingFacts> Underlyings, DateTimeOffset? OrderBookObservedAt);

/// <summary>
/// Reads the counts behind the underlyings list. Separate from <see cref="IOptionMarketSnapshotReader"/> so its existing
/// implementations and fakes stay as they are; the EF option chain reader implements both.
/// </summary>
public interface IOptionUnderlyingFactsReader
{
    Task<OptionUnderlyingFactsList> ListUnderlyingFactsAsync(CancellationToken cancellationToken);
}

/// <summary>Which side the question asked about: «نمادهای دارای اختیار فروش» lists underlyings with puts only.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OptionUnderlyingsSide>))]
public enum OptionUnderlyingsSide
{
    Any,
    Calls,
    Puts
}

/// <summary>One row of the list (AC-A01).</summary>
/// <param name="PutsWithAsk">
/// Puts with an ask in a current book; null when the book is not current for the underlying's session (stale rows are
/// never counted as executable).
/// </param>
/// <param name="LastPrice">Latest price of the underlying (rial); null without a positive quote (change hedge-input-form).</param>
/// <param name="PriceDate">Session of <paramref name="LastPrice"/>; null with it.</param>
public sealed record OptionUnderlyingsRow(
    string Symbol,
    OptionUnderlyingClass UnderlyingClass,
    int ActiveCalls,
    int ActivePuts,
    DateOnly NearestExpiry,
    DateOnly FarthestExpiry,
    long PutOpenInterest,
    int? PutsWithAsk,
    decimal? LastPrice = null,
    DateOnly? PriceDate = null);

/// <summary>
/// The list answer (Feature 188 part A), carried as <see cref="OptionAnalyticsKind.Underlyings"/>. Rows are ordered by
/// put open interest, then symbol. With <see cref="RequestedSymbol"/> the question was about one symbol and the list
/// holds its row only.
/// </summary>
/// <param name="TotalUnderlyings">Underlyings with any unexpired listed contract, whatever the side asked.</param>
public sealed record OptionUnderlyingsAnalysis(
    OptionUnderlyingsSide Side,
    string? RequestedSymbol,
    IReadOnlyList<OptionUnderlyingsRow> Rows,
    int TotalUnderlyings,
    DateTimeOffset? OrderBookObservedAt);

public sealed record OptionUnderlyingsQuery(OptionUnderlyingsSide Side = OptionUnderlyingsSide.Any, string? Symbol = null);

/// <param name="Analysis">Null with <see cref="OptionAnalyticsFailure.NoOptionContracts"/>: the symbol (or the market) has none.</param>
public sealed record OptionUnderlyingsOutcome(OptionUnderlyingsAnalysis? Analysis, OptionAnalyticsFailure Failure);

public interface IOptionUnderlyingsUseCase
{
    Task<OptionUnderlyingsOutcome> ExecuteAsync(OptionUnderlyingsQuery query, CancellationToken cancellationToken);
}

/// <summary>Use case: the underlyings list for chat and the <c>underlyings?detail=true</c> route.</summary>
public sealed class OptionUnderlyingsUseCase(IOptionUnderlyingFactsReader reader) : IOptionUnderlyingsUseCase
{
    public async Task<OptionUnderlyingsOutcome> ExecuteAsync(OptionUnderlyingsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var facts = await reader.ListUnderlyingFactsAsync(cancellationToken);
        var analysis = Build(facts, query);
        return analysis.Rows.Count == 0
            ? new OptionUnderlyingsOutcome(null, OptionAnalyticsFailure.NoOptionContracts)
            : new OptionUnderlyingsOutcome(analysis, OptionAnalyticsFailure.None);
    }

    /// <summary>Pure: rows of the side asked, with the book rule of Feature 168, ordered by put open interest.</summary>
    public static OptionUnderlyingsAnalysis Build(OptionUnderlyingFactsList facts, OptionUnderlyingsQuery query)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(query);
        var wanted = string.IsNullOrWhiteSpace(query.Symbol) ? null : PersianSymbolNormalizer.Normalize(query.Symbol);
        var all = facts.Underlyings.Where(row => row.ActiveCalls + row.ActivePuts > 0).ToArray();
        var rows = all
            .Where(row => wanted is null || PersianSymbolNormalizer.Normalize(row.Symbol) == wanted)
            // One symbol is answered with its row whatever the side; the side then only frames the sentence.
            .Where(row => wanted is not null || query.Side switch
            {
                OptionUnderlyingsSide.Puts => row.ActivePuts > 0,
                OptionUnderlyingsSide.Calls => row.ActiveCalls > 0,
                _ => true
            })
            .Select(row => new OptionUnderlyingsRow(
                row.Symbol,
                OptionUnderlyingClassifier.FromIsin(row.Isin),
                row.ActiveCalls,
                row.ActivePuts,
                row.NearestExpiry,
                row.FarthestExpiry,
                row.PutOpenInterest,
                row.UnderlyingTradingDate is { } session &&
                OptionComparisonPolicy.IsOrderBookCurrent(facts.OrderBookObservedAt, session)
                    ? row.PutsWithAsk
                    : null,
                row.UnderlyingLastPrice is > 0 && row.UnderlyingTradingDate is not null ? row.UnderlyingLastPrice : null,
                row.UnderlyingLastPrice is > 0 ? row.UnderlyingTradingDate : null))
            .OrderByDescending(row => row.PutOpenInterest)
            .ThenBy(row => row.Symbol, StringComparer.Ordinal)
            .ToArray();
        return new OptionUnderlyingsAnalysis(
            query.Side,
            wanted is null ? null : rows.FirstOrDefault()?.Symbol ?? query.Symbol!.Trim(),
            rows,
            all.Length,
            facts.OrderBookObservedAt);
    }
}
