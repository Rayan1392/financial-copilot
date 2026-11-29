using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 169 task 3.1: pins Feature 168's theoretical price, implied volatility and historical
/// volatility as they were before the Black–Scholes code moved into the Domain pricing kernel
/// (Financial/Options/Pricing). The expected values were captured from the pre-kernel
/// <c>OptionComparisonPolicy</c> (Abramowitz–Stegun 7.1.26 normal CDF, bisection IV with a 1e-4 price
/// tolerance, HV over all supplied closes with at least 20 returns) on 2026-11-29.
/// <para>
/// The tolerance is the payload's own rounding: theoretical price to 2 decimals, IV and HV to 4
/// decimals, compared exactly. The kernel's double-precision normal CDF (error ~1e-15 instead of
/// ~1.5e-7) and its Newton solver with a 1e-6 price tolerance move the unrounded figures by about
/// 1e-6 or less, so every pinned value is reproduced except one: the 11-day 1500 put at 70 rials
/// sits on a rounding edge and its IV moves from 0.7024 to 0.7025 (see
/// <see cref="ShiftedByNormalCdfPrecision"/>). That row is pinned at the new value; nothing else
/// changed. HV is computed exactly as before (same returns, same sample variance), so it does not move.
/// </para>
/// </summary>
public sealed class OptionComparison168PinTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-28T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 11, 28);
    private const string Share = "IRO1MKBT0001";

    // series | HV | volatility | window (returns used)
    // series | view | contract | theoretical price | implied volatility (empty = no figure)
    private static readonly string[] Pinned =
    [
        "drift91|HV|0.3496|90",
        "drift91|Call|ض-1000-11|499.41|2.4288",
        "drift91|Call|ض-1400-11|108.58|1.1994",
        "drift91|Call|ض-1500-11|38.34|1.1058",
        "drift91|Call|ض-1600-11|7.58|0.9430",
        "drift91|Call|ض-1000-30|517.13|",
        "drift91|Call|ض-1500-30|75.79|0.7959",
        "drift91|Call|ض-1700-90|73.51|0.5084",
        "drift91|Call|ض-1489-200|304.85|0.3664",
        "drift91|Put|ط-1400-11|5.01|0.5788",
        "drift91|Put|ط-1500-11|33.73|0.7025", // was 0.7024: normal-CDF precision, see ShiftedByNormalCdfPrecision
        "drift91|Put|ط-1400-30|14.33|",
        "drift91|Put|ط-1300-90|11.08|0.5354",
        "drift91|CoveredCall|ض-1000-11|499.41|0.9874",
        "drift91|CoveredCall|ض-1400-11|108.58|1.1132",
        "drift91|CoveredCall|ض-1500-11|38.34|1.0472",
        "drift91|CoveredCall|ض-1600-11|7.58|0.8922",
        "drift91|CoveredCall|ض-1000-30|517.13|",
        "drift91|CoveredCall|ض-1500-30|75.79|0.7659",
        "drift91|CoveredCall|ض-1700-90|73.51|0.4914",
        "drift91|CoveredCall|ض-1489-200|304.85|0.3334",
        "drift40|HV|0.3449|39",
        "drift40|Call|ض-1000-11|499.41|2.4288",
        "drift40|Call|ض-1400-11|108.35|1.1994",
        "drift40|Call|ض-1500-11|37.86|1.1058",
        "drift40|Call|ض-1600-11|7.28|0.9430",
        "drift40|Call|ض-1000-30|517.13|",
        "drift40|Call|ض-1500-30|75.02|0.7959",
        "drift40|Call|ض-1700-90|72.15|0.5084",
        "drift40|Call|ض-1489-200|303.43|0.3664",
        "drift40|Put|ط-1400-11|4.78|0.5788",
        "drift40|Put|ط-1500-11|33.25|0.7025", // was 0.7024: normal-CDF precision, see ShiftedByNormalCdfPrecision
        "drift40|Put|ط-1400-30|13.82|",
        "drift40|Put|ط-1300-90|10.54|0.5354",
        "drift40|CoveredCall|ض-1000-11|499.41|0.9874",
        "drift40|CoveredCall|ض-1400-11|108.35|1.1132",
        "drift40|CoveredCall|ض-1500-11|37.86|1.0472",
        "drift40|CoveredCall|ض-1600-11|7.28|0.8922",
        "drift40|CoveredCall|ض-1000-30|517.13|",
        "drift40|CoveredCall|ض-1500-30|75.02|0.7659",
        "drift40|CoveredCall|ض-1700-90|72.15|0.4914",
        "drift40|CoveredCall|ض-1489-200|303.43|0.3334",
        "alternating91|HV|0.3085|90",
        "alternating91|Call|ض-1000-11|499.41|2.4288",
        "alternating91|Call|ض-1400-11|106.74|1.1994",
        "alternating91|Call|ض-1500-11|34.12|1.1058",
        "alternating91|Call|ض-1600-11|5.13|0.9430",
        "alternating91|Call|ض-1000-30|517.13|",
        "alternating91|Call|ض-1500-30|69.05|0.7959",
        "alternating91|Call|ض-1700-90|61.65|0.5084",
        "alternating91|Call|ض-1489-200|292.84|0.3664",
        "alternating91|Put|ط-1400-11|3.17|0.5788",
        "alternating91|Put|ط-1500-11|29.51|0.7025", // was 0.7024: normal-CDF precision, see ShiftedByNormalCdfPrecision
        "alternating91|Put|ط-1400-30|10.10|",
        "alternating91|Put|ط-1300-90|6.76|0.5354",
        "alternating91|CoveredCall|ض-1000-11|499.41|0.9874",
        "alternating91|CoveredCall|ض-1400-11|106.74|1.1132",
        "alternating91|CoveredCall|ض-1500-11|34.12|1.0472",
        "alternating91|CoveredCall|ض-1600-11|5.13|0.8922",
        "alternating91|CoveredCall|ض-1000-30|517.13|",
        "alternating91|CoveredCall|ض-1500-30|69.05|0.7659",
        "alternating91|CoveredCall|ض-1700-90|61.65|0.4914",
        "alternating91|CoveredCall|ض-1489-200|292.84|0.3334",
    ];

    [Fact]
    public async Task TheoreticalPriceImpliedVolatilityAndHistoricalVolatility_AreUnchangedByTheKernelMove()
    {
        var actual = new List<string>();
        foreach (var (name, closes) in Series())
        {
            var outcome = await Run(closes);
            var inputs = outcome.Comparison!.TheoreticalInputs!;
            actual.Add(Line(name, "HV", Format(inputs.HistoricalVolatility), inputs.VolatilityWindowDays.ToString(CultureInfo.InvariantCulture)));
            foreach (var view in outcome.Comparison.Views)
            foreach (var row in view.Expiries.SelectMany(expiry => expiry.Rows))
                actual.Add(Line(name, view.View.ToString(), row.Symbol, Format(row.TheoreticalPrice), Format(row.ImpliedVolatility)));
        }

        Assert.Equal(Pinned, actual);
    }

    /// <summary>
    /// The one documented difference. Put S=1489, K=1500, 11 days, r=ln(1.415), price 70: the IV with
    /// an exact normal CDF is 0.7024516 (checked independently with a library erfc), so it rounds to
    /// 0.7025. Feature 168's Abramowitz–Stegun CDF gave 0.7024498, which rounded to 0.7024. The
    /// difference, 1.8e-6 in volatility, is the CDF's approximation error, not a solver change.
    /// </summary>
    [Fact]
    public void ShiftedByNormalCdfPrecision()
    {
        var solved = ImpliedVolatilitySolver.Solve(
            OptionRight.Put, 70, 1489, 1500, 11 / 365d, Math.Log(1.415));

        Assert.Equal(0.7024516, solved.Volatility!.Value, 1e-7);
        Assert.Equal(0.7025m, Math.Round((decimal)solved.Volatility.Value, 4));
    }

    [Fact]
    public async Task RiskFreeRateAndWindow_AreReportedWithTheTheoreticalColumns()
    {
        var outcome = await Run(DriftSeries(91));

        Assert.Equal(new OptionTheoreticalInputs(0.415m, 0.3496m, 90), outcome.Comparison!.TheoreticalInputs);
    }

    private static string Line(params string[] parts) => string.Join('|', parts);

    private static string Format(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static IEnumerable<(string Name, decimal[] Closes)> Series()
    {
        yield return ("drift91", DriftSeries(91));
        // Fewer closes than the 90-day window: Feature 168 still reports HV once 20 returns exist.
        yield return ("drift40", DriftSeries(40));
        yield return ("alternating91", Enumerable.Range(0, 91).Select(index => 1000m * (index % 2 == 0 ? 1.00m : 1.02m)).ToArray());
    }

    // Deterministic daily closes in whole rials, oldest first.
    private static decimal[] DriftSeries(int count) =>
        Enumerable.Range(0, count)
            .Select(index => Math.Round((decimal)(1300 * Math.Exp(0.0015 * index + 0.03 * Math.Sin(index * 0.7) + 0.015 * Math.Cos(index * 1.9))), 0))
            .ToArray();
    private static Task<OptionComparisonOutcome> Run(decimal[] closes) =>
        new OptionComparisonUseCase(new FakeReader(Snapshot(), closes), new OptionAnswersOptions { RiskFreeAnnualRate = 0.415m })
            .ExecuteAsync(new OptionComparisonQuery("اخابر", OptionComparisonView.Call), default);

    private static OptionMarketSnapshot Snapshot()
    {
        OptionMarketContract[] contracts =
        [
            Contract("ض-1000-11", OptionSide.Call, 1000, 11, Levels((500, 10, 544, 10))),
            Contract("ض-1400-11", OptionSide.Call, 1400, 11, Levels((170, 10, 178, 10))),
            Contract("ض-1500-11", OptionSide.Call, 1500, 11, Levels((110, 10, 116, 10))),
            Contract("ض-1600-11", OptionSide.Call, 1600, 11, Levels((55, 10, 60, 10))),
            Contract("ض-1500-30", OptionSide.Call, 1500, 30, Levels((145, 10, 150, 10))),
            Contract("ض-1000-30", OptionSide.Call, 1000, 30, Levels((450, 10, 470, 10))),
            Contract("ض-1700-90", OptionSide.Call, 1700, 90, Levels((115, 10, 120, 10))),
            Contract("ض-1489-200", OptionSide.Call, 1489, 200, Levels((300, 10, 310, 10))),
            Contract("ط-1400-11", OptionSide.Put, 1400, 11, Levels((18, 10, 20, 10))),
            Contract("ط-1500-11", OptionSide.Put, 1500, 11, Levels((65, 10, 70, 10))),
            Contract("ط-1300-90", OptionSide.Put, 1300, 90, Levels((35, 10, 40, 10))),
            Contract("ط-1400-30", OptionSide.Put, 1400, 30, Levels((1450, 10, 1500, 10)))
        ];
        return new OptionMarketSnapshot("اخابر", Share, new OptionUnderlyingQuote(1489, Today, Now),
            contracts.Select(contract => contract.ExpiryDate).Distinct().Order().ToArray(), contracts, Now, Now);
    }

    private static OptionMarketContract Contract(string symbol, OptionSide side, decimal strike, int days, IReadOnlyList<OptionOrderBookLevel> levels) =>
        new(symbol, side, strike, Today.AddDays(days), 1000, 7, null, levels);

    private static OptionOrderBookLevel[] Levels(params (decimal Bid, long BidVolume, decimal Ask, long AskVolume)[] levels) =>
        levels.Select((level, index) =>
        {
            Assert.True(OptionOrderBookLevel.TryCreate(index + 1, level.Bid, level.BidVolume, 1, level.Ask, level.AskVolume, 1, out var created));
            return created!;
        }).ToArray();

    private sealed class FakeReader(OptionMarketSnapshot snapshot, IReadOnlyList<decimal> closes) : IOptionMarketSnapshotReader
    {
        public Task<OptionMarketSnapshot?> GetAsync(string underlyingSymbol, DateOnly? expiryDate, int maxExpiries, CancellationToken cancellationToken) =>
            Task.FromResult<OptionMarketSnapshot?>(snapshot);

        public Task<OptionContractReference?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<OptionContractReference?>(null);

        public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyList<decimal>> GetUnderlyingDailyClosesAsync(string underlyingSymbol, int days, CancellationToken cancellationToken) =>
            Task.FromResult(closes);
    }
}
