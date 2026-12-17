using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.AI.Orchestration.AnswerPictures;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Adapters;
using FinancialCopilot.Infrastructure.Authentication;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace FinancialCopilot.UnitTests;

public sealed class SymbolSnapshot156Tests
{
    private const string Symbol = "اخابر";

    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());
    private static readonly Guid CompanyId = Guid.Parse("9aa9dc55-c011-4630-a060-7f8127672984");
    private static readonly EligibleSymbol Eligible = new(Symbol, "مخابرات ایران", "بورس", "مخابرات", CompanyId);

    // ---- Detection (AC-01, AC-02, AC-03) ----

    [Theory]
    [InlineData("اخابر", "اخابر")]
    [InlineData("نماد اخابر", "اخابر")]
    [InlineData("سهم اخابر", "اخابر")]
    [InlineData("سهام اخابر", "اخابر")]
    [InlineData("اخابر؟", "اخابر")]
    [InlineData("  اخابر!  ", "اخابر")]
    [InlineData("كگل", "کگل")]
    [InlineData("وب‌ملت", "وبملت")]
    [InlineData("وب ملت", "وبملت")]
    [InlineData("نماد", "نماد")]
    public void ExtractCompactKey_ReturnsTheTickerKey(string message, string expected) =>
        Assert.Equal(expected, SymbolSnapshotIntentRules.ExtractCompactKey(message));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("؟؟")]
    public void ExtractCompactKey_RejectsEmptyMessages(string? message) =>
        Assert.Null(SymbolSnapshotIntentRules.ExtractCompactKey(message));

    [Fact]
    public void ExtractCompactKey_RejectsLongMessages() =>
        Assert.Null(SymbolSnapshotIntentRules.ExtractCompactKey(new string('ا', SymbolSnapshotIntentRules.MaxMessageLength + 1)));

    [Theory]
    [InlineData("اخابر")]
    [InlineData("نماد اخابر")]
    [InlineData("اخابر؟")]
    public async Task Gate_RoutesABareTickerToTheSnapshot(string message)
    {
        var (result, _, _) = await PrepareAsync(message);

        Assert.Equal(SymbolSnapshotCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal("SemanticPrimary", result.Request.SemanticRoutingDisposition);
        Assert.Equal(Symbol, result.Request.SemanticFrame!.Value(QuerySlotType.CompanyOrSymbol));
    }

    [Fact]
    public async Task Gate_LeavesTheCompanyInTheConversationState()
    {
        var (result, _, _) = await PrepareAsync(Symbol);

        Assert.Equal(SymbolSnapshotCapability.Code, result.Transition?.Current?.ActiveCapability);
        Assert.Contains(result.Slots, slot => slot.Type == QuerySlotType.CompanyOrSymbol && slot.Value == Symbol);
    }

    [Theory]
    [InlineData("سلام")]
    [InlineData("اخابر سود")]
    [InlineData("اخابر کگل")]
    [InlineData("فولاد")]
    public async Task Gate_LeavesOtherMessagesOnTheirRoute(string message)
    {
        var (result, _, _) = await PrepareAsync(message);

        Assert.NotEqual(SymbolSnapshotCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
    }

    // ---- Guards (AC-04, AC-05, AC-06) ----

    [Fact]
    public async Task Gate_DoesNotInterceptATickerThatAnswersAPendingQuestion()
    {
        var (result, _, _) = await PrepareAsync(Symbol, pendingCapability: "monthly_activity_trend");

        Assert.Equal("monthly_activity_trend", result.Request.SemanticFrame?.CapabilityCode);
    }

    [Fact]
    public async Task Gate_WithTheFlagOff_LeavesABareTickerOnItsRoute()
    {
        var (result, _, calls) = await PrepareAsync(Symbol, enabled: false);

        Assert.NotEqual(SymbolSnapshotCapability.Code, result.Request.SemanticFrame?.CapabilityCode);
        Assert.Equal(1, calls.Calls);
    }

    [Fact]
    public async Task Gate_DoesNotCallTheModelForADetectedTicker()
    {
        var (_, _, calls) = await PrepareAsync(Symbol);

        Assert.Equal(0, calls.Calls);
    }

    [Fact]
    public void Registry_HidesTheCapabilityFromInterpretersAndGuidance()
    {
        Assert.DoesNotContain(Registry.GetEnabled(), definition => definition.Code == SymbolSnapshotCapability.Code);
        Assert.NotNull(Registry.Find(SymbolSnapshotCapability.Code));
    }

    [Fact]
    public void DetectedIntent_KeepsThePersistedOrdinals()
    {
        Assert.Equal(15, (int)DetectedIntent.Unknown);
        Assert.Equal(16, (int)DetectedIntent.SymbolSnapshot);
    }

    // ---- Change «market-value»: last price × the main instrument's share count ----

    [Fact]
    public async Task MarketValue_IsTheLastPriceTimesTheShareCount()
    {
        var shares = new FakeShareCounts(26_000_000_000m);
        var result = await RunWithSharesAsync(shares);

        Assert.Equal(3450m * 26_000_000_000m, result.Price.MarketValueRials);
        Assert.Equal(8970m, result.Price.MarketValueBillionToman);
        Assert.Equal(CompanyId, shares.AskedFor);
        Assert.Contains("ارزش بازار: ۸٬۹۷۰ میلیارد تومان", SymbolSnapshotTextComposer.Compose(result), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarketValue_WithoutACountOrOnAFailedRead_LeavesThePriceAlone(bool fail)
    {
        var result = await RunWithSharesAsync(new FakeShareCounts(null, fail));

        Assert.Equal(SymbolSnapshotSectionStatus.Available, result.Price.Status);
        Assert.Equal(3450m, result.Price.LatestPrice);
        Assert.Null(result.Price.MarketValueRials);
        Assert.DoesNotContain("ارزش بازار", SymbolSnapshotTextComposer.Compose(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MarketValue_IsNotReadWithoutAPrice()
    {
        var shares = new FakeShareCounts(26_000_000_000m);
        var result = await RunWithSharesAsync(shares, failing: "price");

        Assert.NotEqual(SymbolSnapshotSectionStatus.Available, result.Price.Status);
        Assert.Null(result.Price.MarketValueRials);
        Assert.Null(shares.AskedFor);
    }

    private static async Task<SymbolSnapshotResult> RunWithSharesAsync(FakeShareCounts shares, string? failing = null)
    {
        var sources = new FakeSources { Failing = failing };
        return (await new SymbolSnapshotUseCase(
                new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions(), new OpenAvailability(),
                shareCounts: shares)
            .ExecuteAsync(Symbol, "correlation", CancellationToken.None))!;
    }

    private sealed class FakeShareCounts(decimal? count, bool fail = false) : ISymbolShareCountReader
    {
        public Guid? AskedFor { get; private set; }

        public Task<decimal?> FindAsync(Guid companyId, CancellationToken cancellationToken)
        {
            AskedFor = companyId;
            return fail ? throw new InvalidOperationException("share count read failed") : Task.FromResult(count);
        }
    }

    // ---- Use case (AC-07 to AC-11) ----

    [Fact]
    public async Task UseCase_ReturnsTheSourceValues()
    {
        var result = await RunUseCaseAsync();

        Assert.True(result.IsComplete());
        Assert.Equal(3450m, result.Price.LatestPrice);
        Assert.Equal(2.1m, result.Price.DailyChangePercent);
        Assert.Equal("1405/08/18", result.Price.TradingDateJalali);
        Assert.Equal("مهر 1405", result.MonthlySales.PeriodLabelFa);
        Assert.Equal(1234m, result.MonthlySales.SalesAmount);
        Assert.Equal(4m, result.MonthlySales.MonthOverMonthPercent);
        Assert.Equal(31m, result.MonthlySales.YearOverYearPercent);
        Assert.Equal("فصل دوم 1405", result.QuarterlyReport.PeriodLabelFa);
        Assert.False(result.QuarterlyReport.IsAudited);
        // Change «card-v2»: amounts in billion toman (million rials ÷ 10,000), EPS stays in rials.
        Assert.Equal([0.02m, 0.14m, 0.14m, 160m * 10], result.QuarterlyReport.Rows!.Select(row => row.Value!.Value));
        Assert.Equal(["میلیارد تومان", "میلیارد تومان", "میلیارد تومان", "ریال"], result.QuarterlyReport.Rows!.Select(row => row.UnitLabelFa));
    }

    [Fact]
    public async Task UseCase_ComputesYearOverYearAgainstTheSameFiscalQuarter()
    {
        var result = await RunUseCaseAsync();

        Assert.Equal(100m, result.QuarterlyReport.Rows![0].YearOverYearPercent);
    }

    [Fact]
    public async Task UseCase_ShowsNoPercentWhenTheSignChangedOrTheBaseIsNotPositive()
    {
        var signChanged = await RunUseCaseAsync(quarterly: Quarterly(baseValue: -5m));
        var zeroBase = await RunUseCaseAsync(quarterly: Quarterly(baseValue: 0m));

        Assert.Null(signChanged.QuarterlyReport.Rows![0].YearOverYearPercent);
        Assert.Null(zeroBase.QuarterlyReport.Rows![0].YearOverYearPercent);
    }

    [Fact]
    public async Task UseCase_UsesTheBankingRowsForABank()
    {
        var result = await RunUseCaseAsync(quarterly: Quarterly(banking: true));

        Assert.Equal(["ردیف 306", "ردیف 307", "ردیف 143", "ردیف 160"], result.QuarterlyReport.Rows!.Select(row => row.LabelFa));
    }

    [Theory]
    [InlineData("price")]
    [InlineData("monthly")]
    [InlineData("quarterly")]
    public async Task UseCase_KeepsTheOtherSectionsWhenOneFails(string failing)
    {
        var result = await RunUseCaseAsync(failing: failing);

        Assert.Equal(failing == "price" ? SymbolSnapshotSectionStatus.Unavailable : SymbolSnapshotSectionStatus.Available, result.Price.Status);
        Assert.Equal(failing == "monthly" ? SymbolSnapshotSectionStatus.Unavailable : SymbolSnapshotSectionStatus.Available, result.MonthlySales.Status);
        Assert.Equal(failing == "quarterly" ? SymbolSnapshotSectionStatus.Unavailable : SymbolSnapshotSectionStatus.Available, result.QuarterlyReport.Status);
        Assert.True(result.HasData());
        Assert.False(result.IsComplete());
    }

    [Fact]
    public async Task UseCase_MarksATimedOutSectionUnavailable()
    {
        var result = await RunUseCaseAsync(hanging: "monthly", options: new SymbolSnapshotOptions
        {
            SectionTimeoutMilliseconds = 20,
            TurnBudgetMilliseconds = 2000
        });

        Assert.Equal(SymbolSnapshotSectionStatus.Unavailable, result.MonthlySales.Status);
        Assert.Equal(SymbolSnapshotSectionStatus.Available, result.QuarterlyReport.Status);
    }

    [Fact]
    public async Task UseCase_StopsWhenTheCallerCancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BuildUseCase(hanging: "price")
            .ExecuteAsync(Symbol, "correlation", cancelled.Token));
    }

    [Fact]
    public async Task Executor_ReturnsNoDataWithTheResultWhenAllSectionsAreEmpty()
    {
        var execution = await ExecuteAsync(new FakeSources { Empty = true });

        Assert.Equal(CapabilityExecutionStatus.NoData, execution.Status);
        Assert.Equal("NoData", SemanticBillingCompletionStatus.For(execution.Status));
        Assert.IsType<SymbolSnapshotResult>(execution.Payload);
    }

    [Fact]
    public async Task Executor_ChargesForAPartialCard()
    {
        var execution = await ExecuteAsync(new FakeSources { Failing = "monthly" });

        Assert.Equal(CapabilityExecutionStatus.Partial, execution.Status);
        Assert.Equal("Completed", SemanticBillingCompletionStatus.For(execution.Status));
    }

    // ---- Provider mode (AC-14) ----

    [Fact]
    public async Task UseCase_InCyclicalWavesMode_MarksMonthlyUnavailableAndStaysComplete()
    {
        var availability = new ChatCapabilityAvailability(FinancialDataChatProvider.CyclicalWaves);
        var sources = new FakeSources();
        var result = await new SymbolSnapshotUseCase(new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions(), availability)
            .ExecuteAsync(Symbol, "correlation", CancellationToken.None);

        Assert.Equal(SymbolSnapshotSectionStatus.UnavailableForProvider, result!.MonthlySales.Status);
        Assert.True(result.IsComplete());
        Assert.DoesNotContain(
            await new SymbolSnapshotFollowUpSuggestionService(Registry, new DeterministicCapabilityInterpreter(Registry), availability)
                .BuildAsync(result, CancellationToken.None),
            action => action.CapabilityCode == "monthly_activity_trend");
    }

    // ---- Buttons (AC-13) ----

    [Fact]
    public async Task Suggestions_AreOrderedLimitedAndRouteToTheirCapabilities()
    {
        var actions = BuildSuggestions(await RunUseCaseAsync());

        Assert.Equal(["روند فروش ماهانه", "گزارش فصلی کامل", "ترازنامه", "ترکیب فروش محصولات"], actions.Select(action => action.LocalizedLabel));
    }

    [Fact]
    public async Task Suggestions_DropButtonsOfMissingSections()
    {
        var actions = BuildSuggestions(await RunUseCaseAsync(failing: "monthly"));

        Assert.Equal(["گزارش فصلی کامل", "ترازنامه"], actions.Select(action => action.LocalizedLabel));
    }

    // ---- Telegram (AC-15) ----

    [Fact]
    public async Task Telegram_ShowsTheThreeSectionsAndSuggestions()
    {
        var result = await RunUseCaseAsync();
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.SymbolSnapshot,
            null, null, null, null, null, SymbolSnapshotTextComposer.Compose(result), false, null, null,
            SuggestedActions: BuildSuggestions(result), SymbolSnapshotResult: result);

        var messages = new TelegramAssistantResponseRenderer(new UnusedChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance)
            .Render(response, "fa-IR");
        var text = string.Join("\n", messages.Select(message => message.Text));

        Assert.Contains("آخرین قیمت", text);
        Assert.Contains("فروش ماهانه", text);
        // Change «messenger-suggestion-buttons»: the suggestions are buttons on the last part.
        var buttons = messages[^1].Actions!.Select(action => action.Text).ToArray();
        Assert.Contains(buttons, label => label.Contains("گزارش فصلی"));
        Assert.Contains(buttons, label => label.Contains("روند فروش ماهانه"));
    }

    [Fact]
    public async Task TextComposer_ShowsOnlyTheIntroWhenThereIsNoData()
    {
        var result = await RunUseCaseAsync(new FakeSources { Empty = true });

        Assert.Equal(result.IntroFa, SymbolSnapshotTextComposer.Compose(result));
    }

    // ---- Eligible symbols ----

    [Fact]
    public async Task Resolver_MatchesATickerAndReadsItsMarketAndGroup()
    {
        await using var db = NewDb();
        var market = new NormalizedMarketRow { Id = Guid.NewGuid(), ProviderName = "NoavaranCurrentApi", ExternalId = "m", Name = "بورس" };
        var group = new NormalizedIndustryGroupRow { Id = Guid.NewGuid(), ProviderName = "NoavaranCurrentApi", ExternalId = "g", Name = "مخابرات" };
        db.Markets.Add(market);
        db.IndustryGroups.Add(group);
        var company = Company(Symbol, "مخابرات ایران", market.Id, group.Id);
        db.NoavaranEligibleCompanies.Add(company);
        await db.SaveChangesAsync();

        var result = await NewResolver(db).ResolveAsync(Symbol, CancellationToken.None);

        // Change «market-value»: the company id travels with the symbol, for the share count read.
        Assert.Equal(new EligibleSymbol(Symbol, "مخابرات ایران", "بورس", "مخابرات", company.Id), result);
    }

    [Fact]
    public async Task Resolver_NormalizesStoredSymbols()
    {
        await using var db = NewDb();
        db.NoavaranEligibleCompanies.Add(Company("كگل", "گل گهر"));
        await db.SaveChangesAsync();

        Assert.NotNull(await NewResolver(db).ResolveAsync("کگل", CancellationToken.None));
    }

    [Fact]
    public async Task Resolver_NeverMatchesAKeySharedByTwoCompanies()
    {
        await using var db = NewDb();
        db.NoavaranEligibleCompanies.AddRange(Company("تست", "الف"), Company("تست", "ب"));
        await db.SaveChangesAsync();

        Assert.Null(await NewResolver(db).ResolveAsync("تست", CancellationToken.None));
    }

    [Fact]
    public async Task Resolver_ReturnsNullWhenTheLookupFails()
    {
        var db = NewDb();
        await db.DisposeAsync();

        Assert.Null(await NewResolver(db).ResolveAsync(Symbol, CancellationToken.None));
    }

    // ---- Conversation history (AC-16) ----

    [Fact]
    public async Task AssistantPayload_KeepsTheCardWhenStoredAndWritesStatusesByName()
    {
        var result = await RunUseCaseAsync();
        var payload = new AssistantMessagePayload(2, DetectedIntent.SymbolSnapshot, false, null, "متن", null, null, null, null, null, null, null, SymbolSnapshotResult: result);

        var json = JsonSerializer.Serialize(payload);
        var restored = JsonSerializer.Deserialize<AssistantMessagePayload>(json)!.SymbolSnapshotResult!;

        Assert.Contains("\"Status\":\"Available\"", json);
        Assert.Equal(result.Price, restored.Price);
        Assert.Equal(result.MonthlySales, restored.MonthlySales);
        Assert.Equal(result.QuarterlyReport.Rows, restored.QuarterlyReport.Rows);
    }

    // ---- Helpers ----

    // ---- Change «symbol-card-enrich» (owner 2026-12-16) ----

    [Fact]
    public async Task Enrich_UseCase_AddsTheDailyGaugesWhenTheOverviewIsOn()
    {
        var result = await RunEnrichedAsync(new FakeGauges(Daily()));

        Assert.Equal(SymbolSnapshotSectionStatus.Available, result.Technical!.Status);
        Assert.Equal("1405/09/25", result.Technical.TradingDateJalali);
        Assert.Equal("Positive", result.Technical.Summary!.Label);
        Assert.NotNull(result.Technical.Oscillators);
        Assert.NotNull(result.Technical.MovingAverages);
    }

    [Fact]
    public async Task Enrich_UseCase_ReportsNoDataForASymbolWithoutASnapshot()
    {
        var result = await RunEnrichedAsync(new FakeGauges(null));

        Assert.Equal(SymbolSnapshotSectionStatus.NoData, result.Technical!.Status);
        Assert.True(result.HasData());
    }

    [Fact]
    public async Task Enrich_UseCase_LeavesTheSectionOutWhenTheOverviewIsOff()
    {
        var gauges = new FakeGauges(Daily());
        var result = await RunEnrichedAsync(gauges, new OpenAvailability(CapabilityExecutionRoutes.TechnicalOverview));

        Assert.Null(result.Technical);
        Assert.Equal(0, gauges.Calls);
    }

    [Fact]
    public async Task Enrich_UseCase_KeepsTheCardWhenTheGaugesFail()
    {
        var result = await RunEnrichedAsync(new FakeGauges(Daily(), fail: true));

        Assert.NotEqual(SymbolSnapshotSectionStatus.Available, result.Technical!.Status);
        Assert.Equal(SymbolSnapshotSectionStatus.Available, result.Price.Status);
        Assert.True(result.IsComplete() || result.HasData());
    }

    [Fact]
    public async Task Enrich_Suggestions_OfferTheWholeSymbolMenuInItsOrder()
    {
        var result = await RunEnrichedAsync(new FakeGauges(Daily()));
        var service = new SymbolSnapshotFollowUpSuggestionService(
            Registry, new DeterministicCapabilityInterpreter(Registry), new OpenAvailability(),
            new FixedScope(Symbol), new FixedOptions(new OptionUnderlyingFacts(
                Symbol, "IRO1MKBT0001", null, 3, 2, new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1), 100, 1)));

        var actions = await service.BuildAsync(result, CancellationToken.None);
        var messages = actions.Select(action => action.Message).ToArray();

        Assert.True(actions.Count <= SymbolSnapshotFollowUpSuggestionService.MaxActions);
        Assert.Contains($"تحلیل تکنیکال {Symbol}", messages);
        Assert.Contains($"گیج‌های ارزش‌گذاری {Symbol}", messages);
        Assert.Contains($"اختیار فروش {Symbol}", messages);
        Assert.Contains($"سهامداران عمده {Symbol}", messages);
        Assert.Equal(
            Array.IndexOf(messages, $"گیج‌های ارزش‌گذاری {Symbol}") + 1,
            Array.IndexOf(messages, $"تحلیل تکنیکال {Symbol}"));
        Assert.Equal($"روند فروش ماهانه {Symbol} را نشان بده", messages[0]);
    }

    [Fact]
    public async Task Enrich_Suggestions_HideTechnicalAndOptionsWithoutTheirFacts()
    {
        var result = await RunEnrichedAsync(new FakeGauges(null));
        var service = new SymbolSnapshotFollowUpSuggestionService(
            Registry, new DeterministicCapabilityInterpreter(Registry), new OpenAvailability(),
            new FixedScope(), new FixedOptions());

        var messages = (await service.BuildAsync(result, CancellationToken.None)).Select(action => action.Message).ToArray();

        Assert.DoesNotContain($"تحلیل تکنیکال {Symbol}", messages);
        Assert.DoesNotContain($"اختیار خرید {Symbol}", messages);
        Assert.DoesNotContain($"{Symbol} را با صنعت خودش مقایسه کن", messages);
    }

    [Fact]
    public async Task Enrich_TextAnswer_HasOneTechnicalLine()
    {
        var text = SymbolSnapshotTextComposer.Compose(await RunEnrichedAsync(new FakeGauges(Daily())));

        Assert.Single(text.Split('\n'), line => line.StartsWith("تحلیل تکنیکال (روزانه)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Enrich_Billing_ACardWithDataCostsFiveCreditsAndAnEmptyOneIsFree()
    {
        var partial = await ExecuteAsync(new FakeSources { Failing = "monthly" });
        var empty = await ExecuteAsync(new FakeSources { Empty = true });

        Assert.Equal(SymbolSnapshotBillingPolicy.AnsweredStatus, SemanticBillingCompletionStatus.For(partial));
        Assert.Equal(5m, SymbolSnapshotBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(partial)));
        Assert.Null(SymbolSnapshotBillingPolicy.FixedCredits(SemanticBillingCompletionStatus.For(empty)));
    }

    [Fact]
    public async Task Enrich_TelegramPicture_IsTheSymbolCard()
    {
        var picture = AnswerPicture.Select(new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.SymbolLookup,
            null, null, null, null, null, "text", false, null, null, SymbolSnapshotResult: await RunUseCaseAsync()));

        Assert.Equal(AnswerPictureKind.SymbolSnapshot, picture!.Kind);
        Assert.Contains(Symbol, TelegramAnswerPictureCaption.Compose(picture));
    }

    [Fact]
    public void Enrich_PictureCharge_KeysAreValidatedAndTapsAreSeparate()
    {
        var actor = Guid.NewGuid();

        Assert.False(AnswerPictureBillingPolicy.IsValidKey(""));
        Assert.False(AnswerPictureBillingPolicy.IsValidKey(new string('a', 201)));
        Assert.False(AnswerPictureBillingPolicy.IsValidKey("a\nb"));
        Assert.True(AnswerPictureBillingPolicy.IsValidKey("answer:m1:tap1"));
        Assert.Equal(AnswerPictureBillingPolicy.OperationId(actor, "answer:m1:tap1"), AnswerPictureBillingPolicy.OperationId(actor, "answer:m1:tap1"));
        Assert.NotEqual(AnswerPictureBillingPolicy.OperationId(actor, "answer:m1:tap1"), AnswerPictureBillingPolicy.OperationId(actor, "answer:m1:tap2"));
        Assert.NotEqual(AnswerPictureBillingPolicy.OperationId(actor, "answer:m1:tap1"), AnswerPictureBillingPolicy.OperationId(Guid.NewGuid(), "answer:m1:tap1"));
        Assert.Equal(1m, AnswerPictureBillingPolicy.FixedCredits(AnswerPictureBillingPolicy.ChargedStatus));
    }

    [Fact]
    public async Task Enrich_PictureCharge_HoldsOneCreditAndFinalizes()
    {
        var billing = new PictureBilling();
        var caller = new AnswerPictureCaller(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "correlation");

        await new AnswerPictureCharging(billing).ChargeAsync(caller, "answer:m1:tap1", null, CancellationToken.None);

        Assert.Equal(1m, billing.EnsuredCredits);
        Assert.Equal(AnswerPictureBillingPolicy.ChargedStatus, billing.LastStatus);
        Assert.Equal(AnswerPictureBillingPolicy.OperationId(caller.ActorId, "answer:m1:tap1"), billing.OperationId);
    }

    [Fact]
    public async Task Enrich_PictureCharge_ReleasesTheHoldWhenTheCreditIsShort()
    {
        var billing = new PictureBilling { Short = true };
        var caller = new AnswerPictureCaller(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "correlation");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AnswerPictureCharging(billing).ChargeAsync(caller, "answer:m1:tap1", null, CancellationToken.None));
        Assert.Equal(1, billing.Released);
        Assert.Null(billing.LastStatus);
    }

    // ---- Change «card-v2»: valuation section, billion toman, picture per symbol ----

    [Theory]
    [InlineData(1_430_000, 143)]
    [InlineData(35_000, 3.5)]
    [InlineData(1_234, 0.12)]
    [InlineData(-52_000, -5.2)]
    public void CardV2_QuarterlyAmountsAreBillionToman(decimal millionRials, decimal billionToman) =>
        Assert.Equal(billionToman, SymbolSnapshotUseCase.ToBillionToman(millionRials));

    [Fact]
    public async Task CardV2_ReadsPePsAndEquilibriumInOneGaugeRead()
    {
        var gauges = new FakeValuation();
        var result = await RunValuationAsync(gauges);

        Assert.Equal(1, gauges.Calls);
        Assert.Equal([ValuationGaugeKind.Pe, ValuationGaugeKind.Ps, ValuationGaugeKind.Equilibrium], gauges.Kinds);
        Assert.Equal(SymbolSnapshotSectionStatus.Available, result.Valuation!.Status);
        Assert.Equal("5.9", result.Valuation.Pe!.Current);
        Assert.Equal("-18.0", result.Valuation.Pe.DistanceToAveragePercent);
        Assert.Equal("1.3", result.Valuation.Ps!.Current);
        Assert.Equal(("3200", "3550", "3900"), (result.Valuation.Equilibrium!.Lower, result.Valuation.Equilibrium.Midpoint, result.Valuation.Equilibrium.Upper));
        Assert.Equal(ValuationEquilibriumPosition.UpperHalf, result.Valuation.Equilibrium.Position);
        Assert.True(result.IsComplete());
    }

    [Fact]
    public async Task CardV2_AFailedValuationReadHidesOnlyItsLines()
    {
        var result = await RunValuationAsync(new FakeValuation(fail: true));

        Assert.Equal(SymbolSnapshotSectionStatus.Unavailable, result.Valuation!.Status);
        Assert.True(result.IsComplete());
        Assert.DoesNotContain("ارزش‌گذاری", SymbolSnapshotTextComposer.Compose(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CardV2_NoValuationWhenGaugesAreOff()
    {
        var result = await RunValuationAsync(new FakeValuation(), new OpenAvailability(CapabilityExecutionRoutes.ValuationGauges));

        Assert.Null(result.Valuation);
    }

    [Fact]
    public async Task CardV2_TextHasEquilibriumUnderPriceAndPsUnderPe()
    {
        var lines = SymbolSnapshotTextComposer.Compose(await RunValuationAsync(new FakeValuation())).Split('\n');

        var price = Array.FindIndex(lines, line => line.EndsWith("ریال (+۲٫۱۰٪)", StringComparison.Ordinal));
        Assert.Equal("قیمت تعادلی: ۳٬۲۰۰ تا ۳٬۹۰۰ ریال (میانه ۳٬۵۵۰) — در نیمهٔ بالای بازه", lines[price + 1]);
        var pe = Array.IndexOf(lines, "P/E: ۵٫۹ (۱۸٪ زیر میانگین)");
        Assert.True(pe > price);
        Assert.Equal("ارزش‌گذاری", lines[pe - 1]);
        Assert.Equal("P/S: ۱٫۳", lines[pe + 1]);
    }

    [Theory]
    [InlineData(null, 1, "AnswerPictureCreated")]
    [InlineData(1, 1, "AnswerPictureCreated")]
    [InlineData(2, 2, "AnswerPictureCreated.2")]
    [InlineData(3, 3, "AnswerPictureCreated.3")]
    public async Task CardV2_PictureCostsOneCreditPerComparedSymbol(int? symbols, int credits, string status)
    {
        var billing = new PictureBilling();
        var caller = new AnswerPictureCaller(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "correlation");
        var sources = new FakePictureSources(symbols);
        var messageId = Guid.NewGuid();

        var charged = await new AnswerPictureCharging(billing, sources).ChargeAsync(caller, "answer:m1:tap1", messageId, CancellationToken.None);

        Assert.Equal(credits, charged);
        Assert.Equal(credits, billing.EnsuredCredits);
        Assert.Equal(status, billing.LastStatus);
        Assert.Equal(credits, AnswerPictureBillingPolicy.FixedCredits(status));
        Assert.Equal((caller.TenantId, caller.ActorId, messageId), sources.Asked);
    }

    [Fact]
    public void CardV2_PictureStatusOutsideTwoToThreeIsNotPriced()
    {
        Assert.Null(AnswerPictureBillingPolicy.FixedCredits("AnswerPictureCreated.4"));
        Assert.Null(AnswerPictureBillingPolicy.FixedCredits("AnswerPictureCreated.1"));
        Assert.Null(AnswerPictureBillingPolicy.FixedCredits("AnswerPictureCreated.x"));
    }

    private static async Task<SymbolSnapshotResult> RunValuationAsync(FakeValuation gauges, IChatCapabilityAvailability? availability = null)
    {
        var sources = new FakeSources();
        return (await new SymbolSnapshotUseCase(
                new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions(), availability ?? new OpenAvailability(),
                gauges: gauges)
            .ExecuteAsync(Symbol, "correlation", CancellationToken.None))!;
    }

    private sealed class FakePictureSources(int? symbols) : IAnswerPictureSourceReader
    {
        public (Guid, Guid, Guid)? Asked { get; private set; }

        public Task<int?> CountComparisonSymbolsAsync(Guid tenantId, Guid actorId, Guid messageId, CancellationToken cancellationToken)
        {
            Asked = (tenantId, actorId, messageId);
            return Task.FromResult(symbols);
        }
    }

    private sealed class FakeValuation(bool fail = false) : IValuationGaugeCardsUseCase
    {
        public int Calls { get; private set; }
        public IReadOnlyList<ValuationGaugeKind> Kinds { get; private set; } = [];

        public Task<ValuationGaugeCardsResult> ExecuteAsync(ValuationGaugeCardsQuery query, CancellationToken cancellationToken)
        {
            Calls++;
            Kinds = query.Kinds;
            if (fail) throw new InvalidOperationException("gauge store down");
            ValuationGaugeCard[] cards =
            [
                RatioCard(ValuationGaugeKind.Pe, "5.9", "-18.0"),
                RatioCard(ValuationGaugeKind.Ps, "1.3", null),
                new(ValuationGaugeKind.Equilibrium, ValuationGaugeCardState.Available, "ok", "test", DateTimeOffset.UtcNow,
                    Equilibrium: new ValuationEquilibriumFacts("3200", "3550", "3900", ValuationGaugeQuoteState.Available, null,
                        ValuationEquilibriumPosition.UpperHalf))
            ];
            return Task.FromResult(new ValuationGaugeCardsResult(1, query.Security.DisplaySymbol, null, null, query.Kinds, cards, DateTimeOffset.UtcNow, 48));
        }

        private static ValuationGaugeCard RatioCard(ValuationGaugeKind kind, string current, string? distance) =>
            new(kind, ValuationGaugeCardState.Available, "ok", "test", DateTimeOffset.UtcNow,
                Ratio: new ValuationRatioGaugeFacts(current, "0", "3", "7.2", "12", "15", [1, 2, 3, 4, 5, 6], null, null,
                    ValuationRatioPosition.MinToAverage, ValuationGaugeNeedleSide.Inside),
                Insights: distance is null ? null : new ValuationGaugeInsights(DistanceToAveragePercent: distance));
    }

    private static TechnicalOverviewGauge Gauge(double value, string label) => new(value, label, true, 10, 10, 2, 3, 5);

    private static TechnicalOverviewTimeframe Daily() => new(
        "daily", new DateOnly(2026, 12, 16), Gauge(0.3, "Positive"), Gauge(0, "Neutral"), Gauge(-0.8, "StrongNegative"), [], [], null);

    private static async Task<SymbolSnapshotResult> RunEnrichedAsync(FakeGauges gauges, IChatCapabilityAvailability? availability = null)
    {
        var sources = new FakeSources();
        return (await new SymbolSnapshotUseCase(
                new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions(), availability ?? new OpenAvailability(), null, gauges)
            .ExecuteAsync(Symbol, "correlation", CancellationToken.None))!;
    }

    private sealed class FakeGauges(TechnicalOverviewTimeframe? daily, bool fail = false) : ITechnicalDailyGaugesReader
    {
        public int Calls { get; private set; }

        public Task<TechnicalOverviewTimeframe?> GetDailyAsync(string symbol, CancellationToken cancellationToken)
        {
            Calls++;
            return fail ? throw new InvalidOperationException("snapshot read failed") : Task.FromResult(daily);
        }
    }

    /// <summary>Every route available except <paramref name="off"/>.</summary>
    private sealed class OpenAvailability(params string[] off) : IChatCapabilityAvailability
    {
        public FinancialDataChatProvider Provider => FinancialDataChatProvider.NoavaranAmin;

        public FinancialDataChatProvider SourceFor(string executionRoute) => Provider;

        public ChatCapabilityAvailabilityOutcome Evaluate(string executionRoute) => off.Contains(executionRoute)
            ? new ChatCapabilityAvailabilityOutcome(ChatCapabilityAvailabilityStatus.UnavailableForProvider, "off", null, null)
            : new ChatCapabilityAvailabilityOutcome(ChatCapabilityAvailabilityStatus.Available, null, null, null);
    }

    private sealed class FixedScope(params string[] comparable) : IGetSymbolAnswerScopeUseCase
    {
        public Task<SymbolAnswerScope> ExecuteAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new SymbolAnswerScope([], comparable, DateTimeOffset.UtcNow));
    }

    private sealed class FixedOptions(params OptionUnderlyingFacts[] facts) : IOptionUnderlyingFactsReader
    {
        public Task<OptionUnderlyingFactsList> ListUnderlyingFactsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new OptionUnderlyingFactsList(facts, null));
    }

    private sealed class PictureBilling : IBillingFacadeHook
    {
        public bool Short { get; init; }
        public decimal EnsuredCredits { get; private set; }
        public string? LastStatus { get; private set; }
        public Guid? OperationId { get; private set; }
        public int Released { get; private set; }

        public Task<BillingReservationHandle?> TryReserveAsync(BillingReservationRequest request, CancellationToken cancellationToken)
        {
            OperationId = request.BillingOperationId;
            return Task.FromResult<BillingReservationHandle?>(new BillingReservationHandle(
                "r", request.CorrelationId, Guid.NewGuid(), request.TenantId, request.ActorId, request.ApiClientId, null,
                request.OperationCode, BillingOperationId: request.BillingOperationId));
        }

        public Task<BillingReservationHandle> EnsureReservedCapacityAsync(
            BillingReservationHandle handle, decimal requiredCredits, CancellationToken cancellationToken)
        {
            if (Short) throw new InvalidOperationException("insufficient credit");
            EnsuredCredits = requiredCredits;
            return Task.FromResult(handle with { ReservedCredits = requiredCredits });
        }

        public Task<UsageAccountingResult?> FinalizeAsync(BillingReservationHandle handle, BillingFinalizationRequest request, CancellationToken cancellationToken)
        {
            LastStatus = request.CompletionStatus;
            return Task.FromResult<UsageAccountingResult?>(null);
        }

        public Task ReleaseAsync(BillingReservationHandle handle, CancellationToken cancellationToken)
        {
            Released++;
            return Task.CompletedTask;
        }
    }

    private static FinancialIngestionDbContext NewDb() => new(
        new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static NoavaranEligibleSymbolResolver NewResolver(FinancialIngestionDbContext db) =>
        new(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<NoavaranEligibleSymbolResolver>.Instance);

    private static NoavaranEligibleCompanyRow Company(string symbol, string name, Guid? marketId = null, Guid? groupId = null) => new()
    {
        Id = Guid.NewGuid(),
        ProviderName = "NoavaranCurrentApi",
        ExternalCompanyId = Guid.NewGuid().ToString("N"),
        Name = name,
        CompanySymbol = symbol,
        TseSymbol = symbol,
        MarketId = marketId,
        GroupId = groupId
    };

    private static IReadOnlyCollection<SuggestedAction> BuildSuggestions(SymbolSnapshotResult result) =>
        new SymbolSnapshotFollowUpSuggestionService(Registry, new DeterministicCapabilityInterpreter(Registry))
            .BuildAsync(result, CancellationToken.None).GetAwaiter().GetResult();

    private static Task<SymbolSnapshotResult> RunUseCaseAsync(
        string? failing = null,
        string? hanging = null,
        SymbolSnapshotOptions? options = null,
        QuarterlyFinancialReportTableResult? quarterly = null) =>
        RunUseCaseAsync(new FakeSources { Failing = failing, Hanging = hanging, QuarterlyOverride = quarterly }, options);

    private static async Task<SymbolSnapshotResult> RunUseCaseAsync(FakeSources sources, SymbolSnapshotOptions? options = null) =>
        (await new SymbolSnapshotUseCase(new FakeEligible(), sources, sources, sources, options ?? new SymbolSnapshotOptions())
            .ExecuteAsync(Symbol, "correlation", CancellationToken.None))!;

    private static SymbolSnapshotUseCase BuildUseCase(string? hanging)
    {
        var sources = new FakeSources { Hanging = hanging };
        return new SymbolSnapshotUseCase(new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions());
    }

    private static Task<CapabilityExecutionResult> ExecuteAsync(FakeSources sources)
    {
        var frame = new ValidatedQueryFrame(
            SymbolSnapshotCapability.Code,
            Registry.Version,
            [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, Symbol, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, SymbolSnapshotCapability.Code)],
            SymbolSnapshotIntentRules.BuildInterpretation(Symbol, Symbol, Registry.Version));
        var executor = new SymbolSnapshotCapabilityExecutor(
            new SymbolSnapshotUseCase(new FakeEligible(), sources, sources, sources, new SymbolSnapshotOptions()));
        return executor.ExecuteAsync(frame, new QueryExecutionContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "correlation", "fa"), CancellationToken.None);
    }

    private static async Task<(ConversationDialogueGateResult Result, ConversationDialogueGate Gate, CountingProposalProvider Calls)> PrepareAsync(
        string message,
        bool enabled = true,
        string? pendingCapability = null)
    {
        var repository = new InMemoryTaskStates();
        var state = new ConversationTaskStateService(repository, TimeProvider.System, new ConversationTaskStateOptions());
        var conversationId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        if (pendingCapability is not null)
        {
            await state.RecordPendingAsync(
                new ConversationTaskStateScope(conversationId, tenantId, actorId),
                pendingCapability,
                [],
                new PendingDialogueAction(PendingDialogueActionKind.Clarification, QuerySlotType.CompanyOrSymbol, [], "required_input_missing", Guid.NewGuid(), 0),
                "correlation",
                CancellationToken.None);
        }

        var calls = new CountingProposalProvider();
        var interpreter = new DeterministicCapabilityInterpreter(Registry);
        var gate = new ConversationDialogueGate(
            state,
            interpreter,
            new FixedEntityResolver(),
            new CapabilitySlotValidator(Registry),
            new NoDirectMetrics(),
            new SemanticRoutingRolloutCoordinator(new SemanticRoutingOptions(DefaultMode: SemanticRoutingMode.SemanticPrimary), new NullSemanticRoutingTelemetrySink()),
            new NoMessages(),
            TimeProvider.System,
            hybridInterpreter: new HybridCapabilityInterpreter(interpreter, Registry, new QueryInterpretationValidator(Registry), calls),
            eligibleSymbolResolver: new FakeEligible(),
            symbolSnapshotOptions: new SymbolSnapshotOptions { Enabled = enabled },
            capabilityRegistry: Registry);
        var request = new AiQueryRequest(message, tenantId, actorId, Guid.NewGuid().ToString("N"));
        return (await gate.PrepareAsync(request, conversationId, CancellationToken.None), gate, calls);
    }

    private static QuarterlyFinancialReportTableResult Quarterly(bool banking = false, decimal? baseValue = null)
    {
        var periods = new[]
        {
            new QuarterlyFiscalPeriod(1405, 2, new DateOnly(2026, 6, 22), new DateOnly(2026, 9, 22)),
            new QuarterlyFiscalPeriod(1405, 1, new DateOnly(2026, 3, 21), new DateOnly(2026, 6, 21)),
            new QuarterlyFiscalPeriod(1404, 4, new DateOnly(2025, 12, 22), new DateOnly(2026, 3, 20)),
            new QuarterlyFiscalPeriod(1404, 3, new DateOnly(2025, 9, 23), new DateOnly(2025, 12, 21)),
            new QuarterlyFiscalPeriod(1404, 2, new DateOnly(2025, 6, 22), new DateOnly(2025, 9, 22))
        };
        var rows = (banking ? new[] { 306, 307, 143, 160 } : new[] { 15, 139, 143, 160 })
            .Select((item, index) => new QuarterlyFinancialRow(
                $"source_{item}",
                index,
                $"ردیف {item}",
                item,
                null,
                QuarterlyRowPolicy.CumulativeFlow,
                item == 160 ? "rial_per_share" : "million_rial",
                periods.ToDictionary(
                    period => period.Label,
                    period => Cell(period.FiscalYear == 1404 && period.Quarter == 2 ? baseValue ?? item * 5m : item * 10m))))
            .ToArray();
        return new QuarterlyFinancialReportTableResult(
            Symbol, "مخابرات ایران", "464", "NoavaranCurrentApi", "IncomeStatement", false, 5, periods, rows, [], null, "Available", null, DateTimeOffset.UtcNow,
            [new QuarterlySelectedReportReference(Guid.NewGuid(), "r", "NoavaranCurrentApi", "IncomeStatement", periods[0].Start, periods[0].End, 6, false, false, false, "c", DateTimeOffset.UtcNow, null, null)],
            TemplateId: banking ? "BankingIncomeStatement" : "GeneralIncomeStatement");
    }

    private static QuarterlyFinancialCell Cell(decimal value) =>
        new(value, QuarterlyCellState.Available, null, "million_rial", false, [], [], "test", []);

    private sealed class FakeSources : IMarketQuoteResolver, IMonthlyActivityTrendQueryUseCase, IQuarterlyFinancialReportsQueryUseCase
    {
        public string? Failing { get; init; }
        public string? Hanging { get; init; }
        public bool Empty { get; init; }
        public QuarterlyFinancialReportTableResult? QuarterlyOverride { get; init; }

        public async Task<BatchMarketQuoteResult> ResolveAsync(IReadOnlyCollection<SymbolCode> symbols, CancellationToken cancellationToken)
        {
            await Gate("price", cancellationToken);
            return Empty
                ? new BatchMarketQuoteResult([], symbols)
                : new BatchMarketQuoteResult(
                    [new MarketQuoteObservation(symbols.Single(), 3450m, 2.1m, DateTimeOffset.UtcNow, MarketQuoteSource.LiveQuote, null!, new DateOnly(2026, 11, 9))],
                    []);
        }

        public async Task<MonthlyActivityTrendResponse?> ExecuteAsync(MonthlyActivityTrendQuery query, CancellationToken ct = default)
        {
            await Gate("monthly", ct);
            Assert.False(query.IncludeChartPayload);
            return Empty
                ? null
                : new MonthlyActivityTrendResponse(Symbol, "مخابرات ایران", 1405, 7, "میلیارد ریال", 1234m, null, null, 31m, null, null, null, [], [], [], "test", DateTimeOffset.UtcNow)
                {
                    SalesAmountMomGrowthPercent = 4m
                };
        }

        public async Task<QuarterlyFinancialReportTableResult> ExecuteAsync(QuarterlyFinancialReportTableQuery query, CancellationToken cancellationToken = default)
        {
            await Gate("quarterly", cancellationToken);
            Assert.Equal(5, query.QuarterCount);
            return Empty
                ? Quarterly() with { PeriodsNewestFirst = [], Outcome = QuarterlyFinancialReportOutcome.CompanyFoundNoPersistedReports }
                : QuarterlyOverride ?? Quarterly();
        }

        private async Task Gate(string section, CancellationToken cancellationToken)
        {
            if (Failing == section)
                throw new InvalidOperationException("source failed");
            if (Hanging == section)
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }

    private sealed class FakeEligible : IEligibleSymbolResolver
    {
        public Task<EligibleSymbol?> ResolveAsync(string compactKey, CancellationToken cancellationToken) =>
            Task.FromResult(compactKey == Symbol ? Eligible : null);
    }

    private sealed class FixedEntityResolver : ICanonicalQueryEntityResolver
    {
        private static EntityResolutionResult Resolved() => new EntityResolutionResult.Resolved(
            new CanonicalQueryEntity(Guid.NewGuid(), Symbol, "مخابرات ایران", "company", "exact_ticker", "464"),
            new EntityResolutionEvidence("exact_ticker", 1m));

        public Task<EntityResolutionResult> ResolveMentionAsync(string? mention, CancellationToken cancellationToken = default) => Task.FromResult(Resolved());
        public Task<EntityResolutionResult> ResolveExactTickerFromTextAsync(string? text, CancellationToken cancellationToken = default) => Task.FromResult(Resolved());
        public Task<EntityResolutionResult> ResolveFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) => Task.FromResult(Resolved());
        public Task<IReadOnlyList<EntityResolutionResult.Resolved>> ResolveAllFromInterpretationAsync(QueryInterpretation interpretation, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EntityResolutionResult.Resolved>>([(EntityResolutionResult.Resolved)Resolved()]);
    }

    private sealed class CountingProposalProvider : IQueryInterpretationProposalProvider
    {
        public int Calls { get; private set; }

        public Task<QueryInterpretationProposal?> ProposeAsync(string originalText, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<QueryInterpretationProposal?>(null);
        }
    }

    private sealed class InMemoryTaskStates : IConversationTaskStateRepository
    {
        private readonly Dictionary<ConversationTaskStateScope, ConversationTaskState> states = [];

        public Task<ConversationTaskState?> FindAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken) =>
            Task.FromResult(states.GetValueOrDefault(scope));

        public Task<ConversationTaskStateWriteResult> TryWriteAsync(ConversationTaskState state, long? expectedVersion, CancellationToken cancellationToken)
        {
            states[new(state.ConversationId, state.TenantId, state.ActorId)] = state;
            return Task.FromResult(new ConversationTaskStateWriteResult(true, state));
        }

        public Task DeleteAsync(ConversationTaskStateScope scope, CancellationToken cancellationToken)
        {
            states.Remove(scope);
            return Task.CompletedTask;
        }
    }

    private sealed class NoMessages : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            Task.FromResult(Guid.NewGuid());

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>([]);
    }

    private sealed class NoDirectMetrics : IDirectMetricRoutingRegistry
    {
        public DirectMetricRoutingMatch? TryResolve(string userMessage, DateOnly asOf) => null;
        public IReadOnlyList<DirectMetricRoutingMatch> ResolveAll(string userMessage, DateOnly asOf) => [];
        public bool ContainsDirectMetricTerm(string userMessage, DateOnly asOf) => false;
        public SymbolLookupPeriodSelector? ResolvePeriodSelector(string userMessage, MetricCode metricCode) => null;
        public string ResolveDisplayLabel(MetricCode metricCode, SymbolLookupPeriodSelector? selector) => metricCode.Value;
        public string StripResolvedPhrase(string userMessage, DirectMetricRoutingMatch match) => userMessage;
    }

    private sealed class UnusedChartRenderer : ITelegramMonthlyTrendChartRenderer
    {
        public TelegramAssistantMediaAttachment Render(MonthlyActivityTrendResponse trend) =>
            throw new InvalidOperationException("must not be called");
    }
}
