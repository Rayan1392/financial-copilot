using FinancialCopilot.Application.AI.GroundedAnalysis;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;
using FinancialCopilot.Application.AI.SymbolGroundedFallback;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using static FinancialCopilot.UnitTests.ReportDiscussion162Tests;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 163 «technical-context»: the Feature 199 technical overview as a supporting section of the company data pack
/// (projection, loader, budget, prompt rules, grounding and offer text). No model is called.
/// </summary>
public sealed class CompanyDataPackTechnicalTests
{
    private const string Symbol = "فولاد";

    internal static TechnicalOverviewCard Card(string symbol = Symbol, bool eligible = true, bool weekly = true, IReadOnlyList<TechnicalOverviewNote>? notes = null)
    {
        TechnicalOverviewTimeframe Frame(string name, DateOnly date) => new(
            name, date,
            new TechnicalOverviewGauge(0.42, "Positive", true, 26, 26, 6, 4, 16),
            new TechnicalOverviewGauge(0.1, "Neutral", true, 11, 11, 3, 5, 3),
            new TechnicalOverviewGauge(0.73, "StrongPositive", true, 15, 15, 3, -1 + 1, 12),
            [
                new("RSI14", "Oscillator", "Neutral", 61.2345, "Ok"),
                new("MACD12-26-9", "Oscillator", "Buy", 12.5, "Ok"),
                new("ADX14", "Oscillator", null, 18.2, "WarmUp"),
                new("SMA200", "MovingAverage", "Buy", 5230.4, "Ok"),
                new("Hull9", "MovingAverage", "Buy", 5900, "Ok")
            ],
            [
                new("ATR_PERCENT", 3.12, "Ok"),
                new("RVOL", 1.84, "Ok"),
                new("SUPERTREND", 5600, "Ok", 1, new DateOnly(2026, 11, 20)),
                new("OBV_SLOPE20", 0.2, "Ok", 1)
            ],
            12.34);

        var frames = new List<TechnicalOverviewTimeframe> { Frame("Daily", new DateOnly(2026, 12, 15)) };
        if (weekly) frames.Add(Frame("Weekly", new DateOnly(2026, 12, 10)));
        return new TechnicalOverviewCard(
            symbol, "فولاد مبارکه", 46348559193224090, new DateOnly(2026, 12, 15), "Close", 5950m, 2.05m, frames,
            [
                new("Classic", "Monthly", new DateOnly(2026, 10, 23), new DateOnly(2026, 11, 21),
                    [new("S1", 5400.4), new("P", 5700.6), new("R1", 6100)]),
                new("Classic", "Daily", new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), [new("P", 5900)])
            ],
            [new("PRICE_X_SMA50", "Daily", "Up", new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), "Confirmed", 4.21)],
            notes ?? [],
            eligible, 0, "199.1.1", "v3", TechnicalOverviewQuery.Disclaimer);
    }

    private sealed class FakeTechnical(TechnicalOverviewCard? card, Exception? failure = null) : ITechnicalOverviewCardReader
    {
        public int Calls { get; private set; }

        public Task<TechnicalOverviewCard?> GetClosedSessionCardAsync(string symbol, CancellationToken cancellationToken)
        {
            Calls++;
            cancellationToken.ThrowIfCancellationRequested();
            return failure is not null ? Task.FromException<TechnicalOverviewCard?>(failure) : Task.FromResult(card);
        }
    }

    /// <summary>Only the income statement exists; every other statement and the monthly report are empty.</summary>
    private sealed class IncomeOnly : IFinancialStatementTableQueryUseCase, IMonthlyActivityTrendQueryUseCase
    {
        public Task<FinancialStatementTableResult?> ExecuteAsync(FinancialStatementTableQuery query, CancellationToken ct = default) =>
            Task.FromResult<FinancialStatementTableResult?>(null);

        public Task<MonthlyActivityTrendResponse?> ExecuteAsync(MonthlyActivityTrendQuery query, CancellationToken ct = default) =>
            Task.FromResult<MonthlyActivityTrendResponse?>(null);
    }

    private static GroundedAnalysisOptions Options(bool technical) => new()
    {
        Enabled = true,
        DataPack = new GroundedAnalysisDataPackOptions { Enabled = true, TechnicalEnabled = technical }
    };

    private static CompanyAnalysisDataPackLoader Loader(bool technical, ITechnicalOverviewCardReader? reader)
    {
        var sources = new IncomeOnly();
        return new CompanyAnalysisDataPackLoader(sources, sources, Options(technical), cashFlowEnabled: true, reader);
    }

    private static ReportDataSet Primary() => ReportDataSetBuilder.BuildQuarterly(Table(Quarterly()))!;

    // ── Projection (T3) ───────────────────────────────────────────────────────────────

    [Fact]
    public void Projection_CopiesTheCardAsFacts_DailyThenWeekly_WithPersianLabels()
    {
        var data = TechnicalDataSetBuilder.Build(Card())!;

        Assert.Equal(ReportFamily.TechnicalOverview, data.Family);
        Assert.Equal(2, data.PeriodsNewestFirst.Count);
        Assert.StartsWith("روزانه", data.PeriodsNewestFirst[0]);
        Assert.StartsWith("هفتگی", data.PeriodsNewestFirst[1]);
        Assert.Contains(data.Facts, fact => fact.Label == "جمع‌بندی تکنیکال: مثبت (مقیاس ۱− تا ۱)" && fact.Value == 0.42m && fact.PeriodRank == 0);
        Assert.Contains(data.Facts, fact => fact.Label.StartsWith("میانگین‌های متحرک: مثبت قوی") && fact.PeriodRank == 1);
        Assert.Contains(data.Facts, fact => fact.Label == "RSI(14) — سیگنال خنثی" && fact.Value == 61.2m);
        Assert.Contains(data.Facts, fact => fact.Label == "MACD(12,26,9) — سیگنال مثبت");
        Assert.Contains(data.Facts, fact => fact.Label == "میانگین متحرک ساده ۲۰۰ — سیگنال مثبت" && fact.Value == 5230m);
        Assert.Contains(data.Facts, fact => fact.Label.Contains("سطح مرجع P") && fact.Value == 5701m);
        Assert.Contains(data.Facts, fact => fact.Label.StartsWith("عبور قیمت از میانگین ساده ۵۰ رو به بالا") && fact.Value == 4.2m);
        Assert.Contains(data.Facts, fact => fact.Label.StartsWith("جهت سوپرترند") && fact.Value == 1m);
        // Warm-up votes, votes outside the key list, OBV and daily/weekly pivots are not sent.
        Assert.DoesNotContain(data.Facts, fact => fact.Label.StartsWith("ADX") || fact.Label.Contains("Hull") || fact.Label.Contains("OBV"));
        Assert.Single(data.Facts, fact => fact.Label.Contains("سطح مرجع P"));
        // No buy/sell wording reaches the model.
        Assert.DoesNotContain(data.Facts, fact => fact.Label.Contains("خرید") || fact.Label.Contains("فروش"));
        Assert.InRange(data.Facts.Count, 20, 45);
    }

    [Fact]
    public void Projection_IsNull_ForAnIneligibleSymbolOrNoCard()
    {
        Assert.Null(TechnicalDataSetBuilder.Build(null));
        Assert.Null(TechnicalDataSetBuilder.Build(Card(eligible: false)));
    }

    [Fact]
    public void Projection_PutsNotesInTheScopeLine()
    {
        var data = TechnicalDataSetBuilder.Build(Card(notes: [new("halt", "این نماد ۱۲ روز معامله نشده است.")]))!;
        Assert.Contains("۱۴۰۵/۰۹/۲۴", data.Scope);
        Assert.Contains("این نماد ۱۲ روز معامله نشده است.", data.Scope);
    }

    // ── Loader (T4) ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Loader_SwitchOff_NeitherReadsNorListsTheTechnicalSection()
    {
        var reader = new FakeTechnical(Card());
        var pack = await Loader(technical: false, reader).LoadAsync(Primary(), CancellationToken.None);

        Assert.Equal(0, reader.Calls);
        Assert.DoesNotContain(pack.Sections, section => section.Kind == CompanyDataSectionKind.Technical);
        Assert.DoesNotContain(pack.NotAvailable, gap => gap.Kind == CompanyDataSectionKind.Technical);
    }

    [Fact]
    public async Task Loader_SwitchOn_SendsTheTechnicalSectionLast()
    {
        var pack = await Loader(technical: true, new FakeTechnical(Card())).LoadAsync(Primary(), CancellationToken.None);

        Assert.Equal("Technical", pack.SectionNames[^1]);
        Assert.Contains(pack.Reads, read => read.Kind == CompanyDataSectionKind.Technical && read.Outcome == "sent");
    }

    [Theory]
    [InlineData(false, false, "no_data")]   // no snapshot or index
    [InlineData(true, false, "no_data")]    // ineligible
    [InlineData(true, true, "other_company")]
    public async Task Loader_LeavesOutAnUnusableTechnicalView(bool hasCard, bool otherCompany, string reason)
    {
        var card = !hasCard ? null : otherCompany ? Card(symbol: "شپنا") : Card(eligible: false);
        var pack = await Loader(technical: true, new FakeTechnical(card)).LoadAsync(Primary(), CancellationToken.None);

        Assert.Contains(pack.NotAvailable, gap => gap.Kind == CompanyDataSectionKind.Technical && gap.Reason == reason);
    }

    [Fact]
    public async Task Loader_AFailingTechnicalRead_NeverFailsTheAnalysis()
    {
        var pack = await Loader(technical: true, new FakeTechnical(null, new InvalidOperationException("db")))
            .LoadAsync(Primary(), CancellationToken.None);

        Assert.Equal("IncomeStatement", pack.SectionNames[0]);
        Assert.Contains(pack.NotAvailable, gap => gap.Kind == CompanyDataSectionKind.Technical && gap.Reason == "error");
    }

    // ── Budget, prompt and grounding (T5, T6) ────────────────────────────────────────

    [Fact]
    public async Task Prompt_WithTheSection_AddsTheTechnicalRules_BeforeTheScoreRules()
    {
        var pack = await Loader(technical: true, new FakeTechnical(Card())).LoadAsync(Primary(), CancellationToken.None);
        var builder = new SymbolGroundedFallbackPromptBuilder(new SymbolGroundedFallbackOptions(), new SymbolGroundedFallbackOffers(true));

        var prompt = builder.BuildAnalysis(pack, "فولاد را تحلیل کن", new AnalysisChoice(AnalysisDepth.Deep, false), 40000, 120000)!;

        Assert.Contains("<section kind=\"Technical\" title=\"نمای تکنیکال\">", prompt.UserContent);
        var rules = prompt.SystemPrompt.IndexOf("Technical section:", StringComparison.Ordinal);
        Assert.True(rules > 0);
        Assert.True(rules < prompt.SystemPrompt.IndexOf("reportScore:", StringComparison.Ordinal));
        Assert.Contains("Technical", prompt.DataFacts!.SectionsSent);
    }

    [Fact] // AC-3: with the switch off the prompt is the one before the change.
    public async Task Prompt_SwitchOff_IsUnchanged()
    {
        var builder = new SymbolGroundedFallbackPromptBuilder(new SymbolGroundedFallbackOptions(), new SymbolGroundedFallbackOffers(true));
        var choice = new AnalysisChoice(AnalysisDepth.Deep, true);
        var pack = await Loader(technical: false, new FakeTechnical(Card())).LoadAsync(Primary(), CancellationToken.None);

        var prompt = builder.BuildAnalysis(pack, "فولاد را تحلیل کن", choice, 40000, 120000)!;

        Assert.Equal(SymbolGroundedFallbackPromptBuilder.AnalysisSystemPromptFor(choice), prompt.SystemPrompt);
        Assert.DoesNotContain("Technical", prompt.UserContent);
    }

    [Fact] // NFR: the section stays small.
    public void Section_StaysUnderFifteenHundredTokens()
    {
        var block = CompanyDataPrompt.Render([new CompanyDataSection(CompanyDataSectionKind.Technical, TechnicalDataSetBuilder.Build(Card())!, false)], []);
        Assert.InRange(block.Length / 3.0, 1, 1500);
    }

    [Fact] // FR-4: over budget the technical view is dropped before the cash flow statement.
    public async Task Budget_DropsTheTechnicalSectionFirst()
    {
        var pack = await Loader(technical: true, new FakeTechnical(Card())).LoadAsync(Primary(), CancellationToken.None);
        var withCash = pack with
        {
            Sections = [.. pack.Sections, new CompanyDataSection(CompanyDataSectionKind.CashFlow,
                ReportDataSetBuilder.BuildCashFlow(CompanyDataPack162Tests.CashFlow())!, false)]
        };
        var full = CompanyDataPrompt.Fit(withCash, (block, _) => block, text => text.Length / 3, 0, int.MaxValue, int.MaxValue)!;
        var target = full.EstimatedTokens - 1;

        var fitted = CompanyDataPrompt.Fit(withCash, (block, _) => block, text => text.Length / 3, 0, target, int.MaxValue)!;

        // Step 2 keeps only the daily period of the technical view; step 4 then drops it before the cash flow.
        var dropped = CompanyDataPrompt.Fit(withCash, (block, _) => block, text => text.Length / 3, 0, 1, int.MaxValue);
        Assert.True(fitted.EstimatedTokens <= target);
        Assert.DoesNotContain("هفتگی، هفتهٔ منتهی", fitted.DataBlock);
        Assert.NotNull(dropped);
        Assert.Equal(CompanyDataSectionKind.Technical, dropped!.Facts.NotAvailable.First(gap => gap.Reason == "trimmed").Kind);
    }

    [Fact] // AC-2
    public async Task Grounding_AcceptsATechnicalFact_AndRejectsAnInventedIndicatorValue()
    {
        var pack = await Loader(technical: true, new FakeTechnical(Card())).LoadAsync(Primary(), CancellationToken.None);
        var builder = new SymbolGroundedFallbackPromptBuilder(new SymbolGroundedFallbackOptions(), new SymbolGroundedFallbackOffers(true));
        var prompt = builder.BuildAnalysis(pack, "فولاد را تحلیل کن", new AnalysisChoice(AnalysisDepth.Deep, false), 40000, 120000)!;

        Assert.True(NumericGroundingValidator.Validate("RSI(14) روزانه ۶۱٫۲ است و فاصله از میانگین ۲۰۰ برابر ۱۲٫۳٪.", prompt.Data, "فولاد را تحلیل کن").Passed);
        Assert.False(NumericGroundingValidator.Validate("RSI(14) روزانه ۷۳٫۸ است.", prompt.Data, "فولاد را تحلیل کن").Passed);
    }

    // ── Offer text (T7) ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Offer_NamesTheTechnicalView_OnlyWhenItWillBeSent()
    {
        var pricing = new GroundedAnalysisPricing(new GroundedAnalysisPricingOptions
        {
            Credits = new GroundedAnalysisCreditsOptions { SimpleNoWeb = 8, SimpleWeb = 12, DeepNoWeb = 16, DeepWeb = 25 }
        });
        var offer = new GroundedAnalysisOffer(Guid.NewGuid(), "IRO1FOLD0001", Symbol, "فصل ۲ سال مالی ۱۴۰۵", pricing.PricingVersion,
            DateTimeOffset.UtcNow.AddMinutes(30));
        var defaults = new AnalysisChoice(AnalysisDepth.Deep, true);

        var asOf = await Loader(technical: true, new FakeTechnical(Card())).TechnicalAsOfAsync(Symbol, CancellationToken.None);
        var off = await Loader(technical: false, new FakeTechnical(Card())).TechnicalAsOfAsync(Symbol, CancellationToken.None);
        var none = await Loader(technical: true, new FakeTechnical(null)).TechnicalAsOfAsync(Symbol, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 15), asOf);
        Assert.Null(off);
        Assert.Null(none);
        Assert.Contains("و نمای تکنیکال روزانه (تا ۱۴۰۵/۰۹/۲۴) پاسخ دهم",
            SymbolGroundedFallbackMessages.AnalysisOffer(offer with { TechnicalAsOf = asOf }, pricing, defaults));
        Assert.DoesNotContain("تکنیکال", SymbolGroundedFallbackMessages.AnalysisOffer(offer, pricing, defaults));
    }
}
