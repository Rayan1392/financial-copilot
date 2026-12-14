using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Universe;

/// <summary>One catalogue row of an instrument code (an instrument may have rows from several providers).</summary>
public sealed record UniverseCatalogueRow(
    Guid TradingInstrumentId,
    long InsCode,
    string ProviderName,
    string Symbol,
    string Name,
    string Isin,
    string MarketCode,
    string InstrumentKind,
    bool IsActive);

/// <summary>Feature 199 B11 inputs. Read-only.</summary>
public interface ITechnicalUniverseSource
{
    Task<IReadOnlyList<UniverseCatalogueRow>> ListCatalogueAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The market's trading days on or before <paramref name="asOf"/>, newest last, at most <paramref name="count"/>:
    /// days on which at least <paramref name="minimumInstruments"/> instruments traded.
    /// </summary>
    Task<IReadOnlyList<DateOnly>> MarketDaysAsync(DateOnly asOf, int count, int minimumInstruments, CancellationToken cancellationToken);

    /// <summary>Traded value (rials) per day for the given codes, between the two days inclusive.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>> TradedValuesAsync(
        IReadOnlyCollection<long> insCodes, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

public sealed record TechnicalUniverseRequest(DateOnly AsOf, bool IncludeInstruments = false);

public sealed record UniverseInstrument(
    long InsCode,
    string Symbol,
    string Name,
    string Isin,
    string MarketCode,
    TechnicalUniverseClass Class,
    TechnicalUniverseExclusion Exclusion,
    FundCategory? FundCategory,
    bool IsEligible,
    TechnicalIneligibility Ineligibility,
    int TradedDays,
    decimal MedianDailyValueRial,
    DateOnly? LastTradedDay,
    int LongestHaltMarketDays = 0,
    int RequiredTradedDays = 0);

/// <summary>Counts of one class. Eligibility is evaluated for analysed classes except indices (they always trade).</summary>
public sealed record UniverseClassSummary(
    TechnicalUniverseClass Class,
    int Instruments,
    int Active,
    int Eligible,
    IReadOnlyDictionary<string, int> Ineligibility,
    IReadOnlyDictionary<string, decimal> MedianValuePercentilesRial);

public sealed record TechnicalUniverseReport(
    DateOnly AsOf,
    TechnicalEligibilitySettings Settings,
    int MarketDaysInWindow,
    DateOnly? WindowFirstDay,
    DateOnly? WindowLastDay,
    int CatalogueInstruments,
    IReadOnlyList<UniverseClassSummary> Classes,
    IReadOnlyDictionary<string, int> Exclusions,
    IReadOnlyList<UniverseInstrument> Instruments);

/// <summary>
/// Feature 199 B11: classifies the stored catalogue into the technical universe and evaluates eligibility on a day.
/// The rules live in <see cref="TechnicalUniverseRules"/> and <see cref="TechnicalEligibilityRules"/>; this service only
/// loads, joins the Feature 187 fund categories and counts.
/// </summary>
public sealed class TechnicalUniverseService(
    ITechnicalUniverseSource source,
    IFundClassificationStore fundClassifications,
    TechnicalEligibilitySettings settings)
{
    /// <summary>A day counts as a market day when at least this many instruments traded.</summary>
    public const int MarketDayMinimumInstruments = 50;

    private static readonly decimal[] Percentiles = [0.10m, 0.25m, 0.50m, 0.75m, 0.90m];

    public async Task<IReadOnlyList<UniverseInstrument>> EvaluateAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        var (instruments, _) = await EvaluateCoreAsync(asOf, cancellationToken);
        return instruments;
    }

    public async Task<TechnicalUniverseReport> ReportAsync(TechnicalUniverseRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (instruments, window) = await EvaluateCoreAsync(request.AsOf, cancellationToken);

        var classes = Enum.GetValues<TechnicalUniverseClass>()
            .Where(value => value != TechnicalUniverseClass.Excluded)
            .Select(value =>
            {
                var members = instruments.Where(item => item.Class == value).ToList();
                var evaluated = members.Where(item => item.Class != TechnicalUniverseClass.Index).ToList();
                return new UniverseClassSummary(
                    value,
                    members.Count,
                    members.Count(item => item.LastTradedDay is not null),
                    members.Count(item => item.IsEligible),
                    Enum.GetValues<TechnicalIneligibility>()
                        .Where(flag => flag != TechnicalIneligibility.None)
                        .ToDictionary(flag => flag.ToString(), flag => evaluated.Count(item => item.Ineligibility.HasFlag(flag)), StringComparer.Ordinal),
                    PercentilesOf(evaluated.Where(item => item.TradedDays > 0).Select(item => item.MedianDailyValueRial).ToList()));
            })
            .ToList();

        var exclusions = instruments
            .Where(item => item.Class == TechnicalUniverseClass.Excluded)
            .GroupBy(item => item.Exclusion.ToString(), StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        var listed = request.IncludeInstruments
            ? instruments.Where(item => item.Class != TechnicalUniverseClass.Excluded)
                .OrderBy(item => item.Class).ThenByDescending(item => item.MedianDailyValueRial).ThenBy(item => item.Symbol, StringComparer.Ordinal)
                .ToList()
            : [];

        return new TechnicalUniverseReport(
            request.AsOf, settings, window.Count, window.Count == 0 ? null : window[0], window.Count == 0 ? null : window[^1],
            instruments.Count, classes, exclusions, listed);
    }

    private async Task<(IReadOnlyList<UniverseInstrument> Instruments, IReadOnlyList<DateOnly> Window)> EvaluateCoreAsync(
        DateOnly asOf, CancellationToken cancellationToken)
    {
        var rows = await source.ListCatalogueAsync(cancellationToken);
        var categories = (await fundClassifications.LoadAllAsync(cancellationToken))
            .Where(item => item.Key.TradingInstrumentId is not null)
            .GroupBy(item => item.Key.TradingInstrumentId!.Value)
            .ToDictionary(group => group.Key, group => group.First().Category);

        var decided = rows
            .GroupBy(row => row.InsCode)
            .Select(group =>
            {
                var row = group.OrderByDescending(item => item.IsActive).ThenByDescending(item => item.Isin.Length)
                    .ThenBy(item => item.ProviderName, StringComparer.Ordinal).First();
                // A fund category may sit on any provider row of the same code.
                FundCategory? category = group.Select(item => categories.TryGetValue(item.TradingInstrumentId, out var value) ? value : (FundCategory?)null)
                    .FirstOrDefault(value => value is not null and not FundCategory.Unknown)
                    ?? group.Select(item => categories.TryGetValue(item.TradingInstrumentId, out var value) ? value : (FundCategory?)null).FirstOrDefault(value => value is not null);
                var decision = TechnicalUniverseRules.Classify(new TechnicalCatalogueCodes(row.MarketCode, row.InstrumentKind, row.Isin), category);
                var isFund = TechnicalUniverseRules.FundPrefixes.Contains(TechnicalUniverseRules.IsinPrefix(row.Isin));
                return (Row: row, Decision: decision, Category: isFund ? category ?? FundCategory.Unknown : (FundCategory?)null);
            })
            .ToList();

        var window = await source.MarketDaysAsync(asOf, settings.WindowMarketDays, MarketDayMinimumInstruments, cancellationToken);
        var evaluatedCodes = decided
            .Where(item => item.Decision.Class is not TechnicalUniverseClass.Excluded and not TechnicalUniverseClass.Index)
            .Select(item => item.Row.InsCode)
            .ToList();
        var values = window.Count == 0
            ? new Dictionary<long, IReadOnlyDictionary<DateOnly, decimal>>()
            : await source.TradedValuesAsync(evaluatedCodes, window[0], window[^1], cancellationToken);

        var instruments = decided.Select(item =>
        {
            var (row, decision, category) = item;
            if (decision.Class is TechnicalUniverseClass.Excluded or TechnicalUniverseClass.Index)
                return new UniverseInstrument(row.InsCode, row.Symbol, row.Name, row.Isin, row.MarketCode, decision.Class, decision.Exclusion, category,
                    decision.Class == TechnicalUniverseClass.Index, TechnicalIneligibility.None, 0, 0, null);

            var activity = new TechnicalActivity(values.TryGetValue(row.InsCode, out var days) ? days : new Dictionary<DateOnly, decimal>());
            var result = TechnicalEligibilityRules.Evaluate(window, activity, settings);
            // An unclassified fund is listed for an administrator but never eligible until its category is known.
            var eligible = result.IsEligible && decision.IsAnalysed;
            return new UniverseInstrument(row.InsCode, row.Symbol, row.Name, row.Isin, row.MarketCode, decision.Class, decision.Exclusion, category,
                eligible, result.Reasons, result.TradedDays, result.MedianDailyValueRial, result.LastTradedDay,
                result.LongestHaltMarketDays, result.RequiredTradedDays);
        }).ToList();

        return (instruments, window);
    }

    private static IReadOnlyDictionary<string, decimal> PercentilesOf(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0) return new Dictionary<string, decimal>();
        var sorted = values.Order().ToList();
        return Percentiles.ToDictionary(
            p => $"p{(int)(p * 100)}",
            p => Math.Round(sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(p * sorted.Count))], 0),
            StringComparer.Ordinal);
    }
}
