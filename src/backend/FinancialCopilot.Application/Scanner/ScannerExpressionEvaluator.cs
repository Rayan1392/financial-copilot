using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.Application.Scanner;

/// <summary>
/// Explain-why of one expression condition on one matched instrument: the canonical expression, the day and price basis
/// it was evaluated on, and the value of each non-literal comparison operand (the same shape <c>screen_market</c> shows).
/// </summary>
public sealed record ScannerExpressionExplanation(
    string Expression,
    DateOnly AsOf,
    string PriceBasis,
    IReadOnlyDictionary<string, double?> Values);

/// <param name="Matched">Instrument id → one explanation per condition, for instruments that met every condition.</param>
/// <param name="Excluded">Instruments that could not be judged (unknown, missing data, no adjusted bars…), by reason.</param>
public sealed record ScannerExpressionEvaluation(
    IReadOnlyDictionary<Guid, IReadOnlyList<ScannerExpressionExplanation>> Matched,
    IReadOnlyDictionary<string, int> Excluded,
    int Evaluated)
{
    public static ScannerExpressionEvaluation Empty { get; } =
        new(new Dictionary<Guid, IReadOnlyList<ScannerExpressionExplanation>>(), new Dictionary<string, int>(), 0);
}

/// <summary>
/// Feature 204 phase 3 task 5 / Feature 199 F3: evaluates a plan's expression conditions over the scanner's own
/// instruments, ANDed. Each condition keeps its stored universe, as-of day and price basis. Evaluation is the same
/// <see cref="MarketExpressionRunner"/> <c>screen_market</c> uses, so both give the same matches (AC-2).
/// </summary>
public sealed class ScannerExpressionEvaluator(IMarketDataReader reader, MarketAsOfResolver asOfResolver, DataToolsOptions options)
{
    /// <summary>Reason when a stored condition no longer parses (another grammar version).</summary>
    public const string InvalidExpression = "invalid_expression";

    /// <summary>Reason when no stored trading day answers the condition's as-of day.</summary>
    public const string NoTradingDay = "no_trading_day";

    public async Task<ScannerExpressionEvaluation> EvaluateAsync(
        IReadOnlyCollection<ScannerExpressionCondition> conditions,
        IReadOnlyCollection<Guid> instrumentIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(instrumentIds);
        if (conditions.Count == 0 || instrumentIds.Count == 0)
            return ScannerExpressionEvaluation.Empty;

        var wanted = instrumentIds.ToHashSet();
        var instruments = (await reader.GetInstrumentsAsync(cancellationToken))
            .Where(instrument => wanted.Contains(instrument.Id))
            .OrderBy(instrument => instrument.InsCode)
            .ToList();
        var runner = new MarketExpressionRunner(reader);
        var excluded = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<Guid, List<ScannerExpressionExplanation>>? passing = null;
        var evaluated = 0;

        foreach (var condition in conditions)
        {
            var thisPass = new Dictionary<Guid, ScannerExpressionExplanation>();
            var parsed = FilterExpression.Parse(condition.Expression, options.Limits);
            if (!parsed.Succeeded || condition.LanguageVersion != FilterLanguage.Version ||
                !MarketUniversePolicy.TryParse(condition.Universe, out var universe, out _))
            {
                Count(excluded, InvalidExpression, instruments.Count);
                passing = [];
                continue;
            }

            var (asOf, _) = await asOfResolver.ResolveAsync(
                condition.AsOf?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), cancellationToken);
            if (asOf is null)
            {
                Count(excluded, NoTradingDay, instruments.Count);
                passing = [];
                continue;
            }

            var expression = parsed.Expression!;
            var candidates = instruments.Where(instrument => MarketUniversePolicy.Includes(universe, instrument, null)).ToList();
            var run = await runner.RunAsync(
                expression, condition.PriceBasis, asOf.TradingDate, candidates, readAllInstruments: false,
                requireBarOnAsOf: universe == MarketUniverse.AllTraded, cancellationToken);
            foreach (var result in run.Results)
            {
                if (result.Evaluated)
                    evaluated++;
                if (result.UnknownOrExcludedReason is { } reason)
                    Count(excluded, reason, 1);
                else if (result.Match == FilterMatch.Match)
                    thisPass[result.Instrument.Id] = new ScannerExpressionExplanation(
                        expression.Normalized,
                        asOf.TradingDate,
                        PriceAdjustmentBasisNames.NameOf(condition.PriceBasis),
                        MarketExpressionRunner.Explain(expression, result.Series!));
            }

            if (passing is null)
            {
                passing = thisPass.ToDictionary(pair => pair.Key, pair => new List<ScannerExpressionExplanation> { pair.Value });
            }
            else
            {
                foreach (var id in passing.Keys.ToList())
                {
                    if (thisPass.TryGetValue(id, out var explanation))
                        passing[id].Add(explanation);
                    else
                        passing.Remove(id);
                }
            }
        }

        return new ScannerExpressionEvaluation(
            (passing ?? []).ToDictionary(pair => pair.Key, pair => (IReadOnlyList<ScannerExpressionExplanation>)pair.Value),
            excluded,
            evaluated);
    }

    private static void Count(Dictionary<string, int> counts, string reason, int by)
    {
        if (by > 0)
            counts[reason] = counts.TryGetValue(reason, out var count) ? count + by : by;
    }
}
