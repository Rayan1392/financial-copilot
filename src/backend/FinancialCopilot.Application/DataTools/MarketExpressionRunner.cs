using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.DataTools;

/// <summary>One instrument's outcome in a run: evaluated (Match set) or left out before evaluation (Excluded set).</summary>
/// <param name="Series">The series the expression read (raw, adjusted and/or with ta.* values); null when left out early.</param>
/// <param name="Aligned">The raw bars aligned to the market days, for the row's published close and volume.</param>
public sealed record MarketExpressionResult(
    MarketInstrument Instrument,
    FilterMatch? Match,
    string? UnknownOrExcludedReason,
    IInstrumentBarSeries? Series,
    AlignedBarSeries? Aligned,
    bool AdjustmentInWindow)
{
    public bool Evaluated => Match is not null;
}

/// <summary>A run over a set of instruments on one as-of day; <see cref="TradingDays"/> newest first (offset 0 = as-of).</summary>
public sealed record MarketExpressionRun(IReadOnlyList<DateOnly> TradingDays, IReadOnlyList<MarketExpressionResult> Results, bool ReadsTechnical);

/// <summary>
/// Feature 204 phase 3 task 5: evaluates one Market Filter Expression per instrument on one as-of day. The one owner of
/// how bars, adjustment factors, the adjustment-in-window exclusion and <c>ta.*</c> snapshot values are loaded and
/// combined, so <c>screen_market</c> and the general scanner give the same answer for the same expression (AC-2).
/// </summary>
public sealed class MarketExpressionRunner(IMarketDataReader reader)
{
    /// <param name="candidates">Instruments to evaluate (already filtered by universe and scope).</param>
    /// <param name="readAllInstruments">True when the candidates are every stored instrument, so reads skip the id list.</param>
    /// <param name="requireBarOnAsOf">True for all_traded: an instrument without an as-of bar is not a member.</param>
    /// <param name="extraExpressions">Other expressions read on the same series (the sort), for lookback and ta.* reads.</param>
    public async Task<MarketExpressionRun> RunAsync(
        FilterExpression expression,
        PriceAdjustmentBasis basis,
        DateOnly asOf,
        IReadOnlyList<MarketInstrument> candidates,
        bool readAllInstruments,
        bool requireBarOnAsOf,
        CancellationToken cancellationToken,
        IReadOnlyCollection<FilterExpression>? extraExpressions = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(candidates);
        var expressions = new List<FilterExpression> { expression };
        if (extraExpressions is not null)
            expressions.AddRange(extraExpressions);

        var lookback = Math.Max(1, expressions.Max(item => item.LookbackBars));
        var tradingDays = await reader.GetTradingDaysAsync(asOf, lookback, cancellationToken);
        if (tradingDays.Count == 0)
            return new MarketExpressionRun(tradingDays, [], false);

        // Load only the candidates: the stored trades also hold options and orphan codes, which made long windows read
        // several times the rows a screen can use (prod: a 60-day window ran past the time limit).
        Guid[]? candidateIds = readAllInstruments ? null : candidates.Select(instrument => instrument.Id).ToArray();
        long[]? candidateCodes = readAllInstruments ? null : candidates.Select(instrument => instrument.InsCode).Distinct().ToArray();
        var oldest = tradingDays[^1];
        var bars = await reader.GetBarsAsync(oldest, asOf, candidateIds, cancellationToken);
        var adjustments = lookback > 1
            ? await reader.GetAdjustmentsAsync(oldest, asOf, candidateIds, cancellationToken)
            : [];
        var factorsByCode = basis == PriceAdjustmentBasis.Adjusted
            ? (await reader.GetAdjustmentFactorsAsync(oldest, asOf, candidateCodes, cancellationToken))
                .GroupBy(mark => mark.InsCode)
                .ToDictionary(group => group.Key, group => group.ToDictionary(mark => mark.Date, mark => mark.Factor))
            : null;
        // Feature 199 F1: ta.* fields read stored snapshots of only the market days their lags point at.
        var readsTechnical = expressions.Any(item => item.ReadsTechnical);
        var technicalByCode = await TechnicalValueSeries.LoadAsync(reader, expressions, tradingDays, candidateCodes, cancellationToken);

        var barsByInstrument = bars.GroupBy(bar => bar.InstrumentId)
            .ToDictionary(group => group.Key, group => (IReadOnlyDictionary<DateOnly, DailyBar>)group.ToDictionary(bar => bar.Date));
        var adjustmentsByInstrument = adjustments.GroupBy(mark => mark.InstrumentId)
            .ToDictionary(group => group.Key, group => group.Select(mark => mark.EffectiveDate).ToArray());

        var results = new List<MarketExpressionResult>(candidates.Count);
        foreach (var instrument in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requireBarOnAsOf && !(barsByInstrument.TryGetValue(instrument.Id, out var asOfBars) && asOfBars.ContainsKey(asOf)))
                continue;

            if (!barsByInstrument.TryGetValue(instrument.Id, out var ownBars))
            {
                results.Add(Excluded(instrument, "no_trades_in_window"));
                continue;
            }

            var aligned = new AlignedBarSeries(tradingDays, ownBars);
            if (tradingDays.Count < expression.LookbackBars)
            {
                results.Add(Excluded(instrument, FilterUnknownReasons.InsufficientHistory));
                continue;
            }

            var hasAdjustment = adjustmentsByInstrument.TryGetValue(instrument.Id, out var adjustmentDates) &&
                adjustmentDates.Any(date => date > oldest && date <= asOf);
            IInstrumentBarSeries series = aligned;
            if (factorsByCode is not null)
            {
                var adjusted = factorsByCode.TryGetValue(instrument.InsCode, out var factors)
                    ? AdjustedBarSeries.Create(aligned, tradingDays.Select(day => factors.TryGetValue(day, out var factor) ? factor : (decimal?)null).ToArray())
                    : null;
                if (adjusted is null)
                {
                    results.Add(Excluded(instrument, FilterUnknownReasons.NoAdjustedBars));
                    continue;
                }

                series = adjusted;
            }
            else if (expression.PriceSpan is { } span && expression.ComparesPricesAcrossDays && adjustmentDates is not null &&
                AdjustmentInside(adjustmentDates, tradingDays, span))
            {
                results.Add(Excluded(instrument, FilterUnknownReasons.PriceAdjustmentInWindow));
                continue;
            }

            if (readsTechnical)
                series = new TechnicalValueSeries(series, tradingDays, technicalByCode.GetValueOrDefault(instrument.InsCode));

            var outcome = FilterEvaluator.Evaluate(expression, series);
            results.Add(new MarketExpressionResult(
                instrument,
                outcome.Match,
                outcome.Match == FilterMatch.Unknown ? outcome.UnknownReason ?? FilterUnknownReasons.MissingData : null,
                series,
                aligned,
                hasAdjustment));
        }

        return new MarketExpressionRun(tradingDays, results, readsTechnical);

        static MarketExpressionResult Excluded(MarketInstrument instrument, string reason) =>
            new(instrument, null, reason, null, null, false);
    }

    /// <summary>The non-literal comparison operands of a matched row with their values (explain-why), rounded to 4 places.</summary>
    public static IReadOnlyDictionary<string, double?> Explain(FilterExpression expression, IInstrumentBarSeries series)
    {
        var explain = new Dictionary<string, double?>(StringComparer.Ordinal);
        foreach (var operand in expression.Operands)
            explain[FilterPrinter.Print(operand)] = Round(FilterEvaluator.Value(operand, series));
        return explain;
    }

    /// <summary>True when an adjustment's first affected day lies between the oldest and newest compared price days.</summary>
    public static bool AdjustmentInside(IReadOnlyCollection<DateOnly> effectiveDates, IReadOnlyList<DateOnly> tradingDaysNewestFirst, (int Newest, int Oldest) span)
    {
        var newestDay = tradingDaysNewestFirst[Math.Min(span.Newest, tradingDaysNewestFirst.Count - 1)];
        var oldestDay = tradingDaysNewestFirst[Math.Min(span.Oldest, tradingDaysNewestFirst.Count - 1)];
        return effectiveDates.Any(date => date > oldestDay && date <= newestDay);
    }

    public static double? Round(double? value) => value is null ? null : Math.Round(value.Value, 4);
}
