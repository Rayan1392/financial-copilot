using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 116 change named-month-top-growth (BUG-157): «بیشترین رشد فروش در آبان» is the market list for Aban, and a
/// named month is the list's target month instead of whatever month is newest.
/// </summary>
public sealed class SalesGrowthNamedMonthTests
{
    // 2026-12-15 19:40 UTC = 1405/09/24 23:10 Tehran.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-15T19:40:00Z");
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static string? Winner(string message) =>
        new DeterministicCapabilityInterpreter(
                Registry, null, Feature154RoutingScope.V2, new Feature161CashFlowRoutingScope(true, Feature154RoutingScope.V2))
            .Interpret(message).CapabilityCandidates.FirstOrDefault()?.CapabilityCode;

    [Theory] // AC 1
    [InlineData("بیشترین رشد فروش در آبان")]
    [InlineData("بیشترین رشد فروش آبان نسبت به ماه قبل")]
    [InlineData("بالاترین رشد فروش آبان ۱۴۰۵")]
    [InlineData("بیشترین رشد فروش آبان‌ماه")]
    [InlineData("بیشترین افزایش فروش ماهانه در مهر ماه")]
    [InlineData("سهم‌هایی که در آبان بیشترین رشد فروش را داشتند")]
    public void MarketWideSuperlative_RoutesToTheScanner(string message) =>
        Assert.Equal("stock_screening", Winner(message));

    [Theory] // AC 1: single-symbol and revenue-mix questions keep their routes.
    [InlineData("بیشترین رشد فروش فولاد")]
    [InlineData("رشد فروش کچاد چقدر است؟")]
    public void SymbolInTheQuestion_IsNotTheMarketList(string message)
    {
        Assert.False(SalesGrowthSymbolScannerIntentRules.LooksLikeMarketWideSuperlative(message));
        Assert.NotEqual("stock_screening", Winner(message));
    }

    [Fact]
    public void ProductRevenueMix_StaysTheRevenueMix() =>
        Assert.Equal("product_revenue_mix", Winner("ترکیب فروش محصولات فولاد"));

    [Theory] // AC 3
    [InlineData("بیشترین رشد فروش در آبان", 1405, 8)]
    [InlineData("بیشترین رشد فروش در دی", 1404, 10)]
    [InlineData("بیشترین رشد فروش آبان پارسال", 1404, 8)]
    [InlineData("بیشترین رشد فروش آبان ۱۴۰۴", 1404, 8)]
    [InlineData("بیشترین رشد فروش آبان 1404", 1404, 8)]
    [InlineData("بیشترین رشد فروش آبان ماه ۱۴۰۴", 1404, 8)]
    [InlineData("بیشترین رشد فروش آذر امسال", 1405, 9)]
    [InlineData("رشد فروش مهر ماه", 1405, 7)]
    [InlineData("لیست سهم‌های با رشد فروش ابان", 1405, 8)]
    public void NamedMonth_IsRead(string message, int year, int month)
    {
        var read = SalesGrowthRequestedMonth.Read(message, Now);
        Assert.NotNull(read);
        Assert.Equal(new SalesGrowthEvaluationPeriod(year, month), read.Period);
    }

    [Theory] // AC 3: «مهر», «تیر», «دی» without a cue are ordinary words.
    [InlineData("سهم‌هایی که فروششان رشد کرده و مهر تأیید دارند")]
    [InlineData("لیست سهم‌های با رشد فروش بالای ۳۰ درصد نسبت به سال قبل")]
    [InlineData("سهم‌های با رشد فروش نسبت به ماه قبل")]
    public void NoNamedMonth(string message) =>
        Assert.Null(SalesGrowthRequestedMonth.Read(message, Now));

    [Fact]
    public void BasisAfterTheMonth_IsTheBasisNotTheYear()
    {
        var read = SalesGrowthRequestedMonth.Read("بیشترین رشد فروش آبان نسبت به سال قبل", Now);
        Assert.Equal(new SalesGrowthEvaluationPeriod(1405, 8), read!.Period);
    }

    [Fact]
    public void Display_NamesTheMonth() =>
        Assert.Equal("آبان ۱۴۰۵", SalesGrowthRequestedMonth.Display(new SalesGrowthEvaluationPeriod(1405, 8)));

    [Theory] // AC 2, AC 5
    [InlineData("بیشترین رشد فروش در آبان", "1405-08-01", SalesGrowthComparisonBaseline.SameMonthPreviousYear, FilterOrigin.InferredDefault)]
    [InlineData("سهم‌هایی که در آبان بیشترین رشد فروش را داشتند", "1405-08-01", SalesGrowthComparisonBaseline.SameMonthPreviousYear, FilterOrigin.InferredDefault)]
    [InlineData("بیشترین رشد فروش آبان نسبت به ماه قبل", "1405-08-01", SalesGrowthComparisonBaseline.PreviousMonth, FilterOrigin.Explicit)]
    [InlineData("بیشترین رشد فروش آبان پارسال", "1404-08-01", SalesGrowthComparisonBaseline.SameMonthPreviousYear, FilterOrigin.InferredDefault)]
    [InlineData("سهم‌های با رشد فروش بالای 30 درصد نسبت به ماه قبل", null, SalesGrowthComparisonBaseline.PreviousMonth, FilterOrigin.Explicit)]
    public async Task Parser_SetsTargetMonthAndBasis(
        string message, string? target, SalesGrowthComparisonBaseline baseline, FilterOrigin baselineOrigin)
    {
        var parser = new LlmScannerQueryParser(
            new NoModel(), new MetricAliasResolver(new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, [])),
            new ScannerQueryPlanValidator(), new FixedClock(Now));

        var result = await parser.ParseAsync(
            new ScannerParseRequest(message, "fa", "corr", Guid.NewGuid(), new DateOnly(2026, 12, 15)), CancellationToken.None);

        Assert.True(result.Succeeded, result.FailureReason);
        var sales = result.Plan.SalesGrowth!;
        var expected = target is null ? (DateOnly?)null : DateOnly.ParseExact(target, "yyyy-MM-dd");
        Assert.Equal(expected, sales.TargetCommonPeriod);
        Assert.Equal(baseline, sales.Semantics.Baseline);
        Assert.Equal(baselineOrigin, sales.Semantics.BaselineOrigin);
        Assert.Equal(SalesGrowthSortKey.GrowthPercent, sales.EffectiveSort.Key);
        Assert.Equal(SalesGrowthSortDirection.Descending, sales.EffectiveSort.Direction);
    }

    [Theory] // AC 4: a named month keeps its own coverage; it is never swapped for the newest month.
    [InlineData(8, SalesGrowthCommonPeriodSelectionStatus.Available, 8)]
    [InlineData(5, SalesGrowthCommonPeriodSelectionStatus.Partial, 5)]
    [InlineData(0, SalesGrowthCommonPeriodSelectionStatus.Unavailable, 0)]
    public void Selector_AssessesTheNamedMonth(int reported, SalesGrowthCommonPeriodSelectionStatus status, int numerator)
    {
        var aban = new SalesGrowthEvaluationPeriod(1405, 8);
        var mehr = new SalesGrowthEvaluationPeriod(1405, 7);
        var observations = Enumerable.Range(1, 10)
            .Select(company => new SalesGrowthPeriodObservation(mehr, $"C{company}", true))
            .Concat(Enumerable.Range(1, reported).Select(company => new SalesGrowthPeriodObservation(aban, $"C{company}", true)))
            .ToArray();

        var assessed = new SalesGrowthCommonEvaluationPeriodSelector(new SalesGrowthScannerOptions()).Assess(observations, 10, aban);

        Assert.Equal(status, assessed.Status);
        Assert.Equal(aban, assessed.TargetPeriod);
        Assert.Equal(numerator, assessed.CoverageNumerator);
        Assert.Equal(10, assessed.CoverageDenominator);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NoModel : IAiModelExecutionService
    {
        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The sales-growth list must be parsed without the model.");

        public IAsyncEnumerable<AiStreamingChunk> StreamAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
