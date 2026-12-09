using System.Text.Json;
using FinancialCopilot.Application.AI.OptionAnswerRefresh;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change 168 «option-answer-refresh», steps 1 to 3: the question of a saved comparison, contract analysis, volatility,
/// screen or scenario answer is rebuilt on the server and answered again from stored data, for the owner of the message only and
/// without any write.
/// </summary>
public sealed class OptionAnswerRefreshTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-02T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly DateOnly Near = Today.AddDays(7);
    private static readonly DateOnly Far = Today.AddDays(42);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Conversation = Guid.NewGuid();
    private static readonly Guid Message = Guid.NewGuid();

    // ── Rebuild rules (AC-04) ────────────────────────────────────────────────

    [Fact]
    public void Rebuild_KeepsUnderlyingViewAndQuantity_AndAsksForTheNearestExpiriesByDefault()
    {
        var saved = Saved(view: OptionComparisonView.CoveredCall, quantity: 15, expiries: [Near, Far]);

        var query = OptionAnswerRefreshRequest.ComparisonQueryOf(saved);

        Assert.Equal(new OptionComparisonQuery("اخابر", OptionComparisonView.CoveredCall, 15), query);
    }

    [Fact]
    public void Rebuild_UsesTheSavedRequestedExpiry()
    {
        var saved = Saved(expiries: [Far]) with { RequestedExpiryDate = Far };

        Assert.Equal(Far, OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ExpiryDate);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Rebuild_OfAnOlderAnswer_TakesOneShownExpiryAmongSeveralListed_AsTheAskedOne(int version)
    {
        var asked = Saved(expiries: [Far], listed: [Near, Far]) with { Version = version };
        var nearest = Saved(expiries: [Near, Far], listed: [Near, Far]) with { Version = version };
        var onlyOneListed = Saved(expiries: [Near], listed: [Near]) with { Version = version };

        Assert.Equal(Far, OptionAnswerRefreshRequest.ComparisonQueryOf(asked)!.ExpiryDate);
        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(nearest)!.ExpiryDate);
        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(onlyOneListed)!.ExpiryDate);
    }

    [Fact]
    public void Rebuild_OfACurrentAnswerWithoutAnAskedExpiry_DoesNotGuessOne()
    {
        var saved = Saved(expiries: [Far], listed: [Near, Far]);

        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ExpiryDate);
    }

    [Fact]
    public void Rebuild_KeepsTheMarkedContract()
    {
        var saved = Saved(expiries: [Near], requested: "ضمخا9021");

        Assert.Equal("ضمخا9021", OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!.ContractSymbol);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("اخابر", 0)]
    [InlineData("اخابر", OptionComparisonUseCase.MaxQuantity + 1)]
    public void Rebuild_RefusesAnAnswerItCannotAskAgain(string underlying, int quantity)
    {
        var saved = Saved(expiries: [Near]) with { UnderlyingSymbol = underlying, QuantityInContracts = quantity };

        Assert.Null(OptionAnswerRefreshRequest.ComparisonQueryOf(saved));
    }

    [Fact]
    public void ASavedVersion2Answer_IsReadWithoutARequestedExpiry()
    {
        var json = JsonSerializer.Serialize(Saved(expiries: [Near]) with { Version = 2 });
        var withoutMember = json.Replace(",\"RequestedExpiryDate\":null", string.Empty);

        var read = JsonSerializer.Deserialize<OptionComparison>(withoutMember)!;

        Assert.NotEqual(json, withoutMember);
        Assert.Equal(2, read.Version);
        Assert.Null(read.RequestedExpiryDate);
    }

    // ── Use case ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Refresh_AnswersTheRebuiltQuestion_FromTheUseCase()
    {
        var fresh = Saved(expiries: [Near]) with { UnderlyingPrice = 1700 };
        var comparison = new RecordingComparison(new OptionComparisonOutcome(fresh, OptionComparisonFailure.None, [Near]));
        var saved = Saved(quantity: 5, expiries: [Far], requested: "ضمخا9021") with { RequestedExpiryDate = Far };

        var result = await UseCase(comparison, Payload(saved)).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Same(fresh, result.OptionComparison);
        Assert.Equal(new OptionComparisonQuery("اخابر", OptionComparisonView.Call, 5, Far, "ضمخا9021"), Assert.Single(comparison.Queries));
    }

    [Theory]
    [InlineData(OptionComparisonFailure.NoOptionContracts, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionComparisonFailure.ExpiryNotListed, OptionAnswerRefreshFailure.ExpiryNotListed)]
    [InlineData(OptionComparisonFailure.NoUnderlyingPrice, OptionAnswerRefreshFailure.NoUnderlyingPrice)]
    public async Task Refresh_NamesWhyThereIsNoAnswer(OptionComparisonFailure failure, OptionAnswerRefreshFailure expected)
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, failure, []));

        var result = await UseCase(comparison, Payload(Saved(expiries: [Near]))).ExecuteAsync(Query(), default);

        Assert.Equal(expected, result.Failure);
        Assert.Null(result.OptionComparison);
    }

    [Fact]
    public async Task Refresh_WithoutRows_SaysTheSymbolHasNoContracts()
    {
        var empty = Saved(expiries: []);
        var comparison = new RecordingComparison(new OptionComparisonOutcome(empty, OptionComparisonFailure.None, []));

        var result = await UseCase(comparison, Payload(Saved(expiries: [Near]))).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionContracts, result.Failure);
    }

    [Fact]
    public async Task Refresh_IsForTheOwnerOfTheConversationOnly()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var useCase = UseCase(comparison, Payload(Saved(expiries: [Near])));

        var otherActor = await useCase.ExecuteAsync(Query() with { ActorId = Guid.NewGuid() }, default);
        var otherTenant = await useCase.ExecuteAsync(Query() with { TenantId = Guid.NewGuid() }, default);
        var otherConversation = await useCase.ExecuteAsync(Query() with { ConversationId = Guid.NewGuid() }, default);
        var unknownMessage = await useCase.ExecuteAsync(Query() with { MessageId = Guid.NewGuid() }, default);

        Assert.All(
            new[] { otherActor, otherTenant, otherConversation, unknownMessage },
            result => Assert.Equal(OptionAnswerRefreshFailure.NotFound, result.Failure));
        Assert.Empty(comparison.Queries);
    }

    [Fact]
    public async Task Refresh_OfAUserMessage_IsNotFound()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var messages = new OneMessage(new MessageRecord(Message, Conversation, MessageRole.User, "اختیار خرید اخابر", null, Now));

        var result = await new OptionAnswerRefreshUseCase(
                new OneConversation(), messages, comparison, Analytics.None, Analytics.None, Analytics.None, Analytics.None,
                new OptionAnswersOptions { Enabled = true }, AllAnalyticsOn)
            .ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NotFound, result.Failure);
    }

    [Fact]
    public async Task Refresh_OfAnAnswerWithoutAnOptionPayload_IsRefused()
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));

        var withoutOption = await UseCase(comparison, Payload(null)).ExecuteAsync(Query(), default);
        var notRebuildable = await UseCase(comparison, Payload(Saved(expiries: [Near]) with { QuantityInContracts = 0 }))
            .ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, withoutOption.Failure);
        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, notRebuildable.Failure);
        Assert.Empty(comparison.Queries);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Refresh_IsOffWithItsSwitchOrWithTheCapability(bool capabilityEnabled, bool refreshEnabled)
    {
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        var options = new OptionAnswersOptions { Enabled = capabilityEnabled, RefreshEnabled = refreshEnabled };
        var useCase = new OptionAnswerRefreshUseCase(
            new OneConversation(), new OneMessage(Assistant(Payload(Saved(expiries: [Near])))), comparison,
            Analytics.None, Analytics.None, Analytics.None, Analytics.None, options, AllAnalyticsOn);

        var result = await useCase.ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.SwitchedOff, result.Failure);
        Assert.Empty(comparison.Queries);
    }

    // AC-01 and AC-11: the use case can only read; it has no port that writes, charges, or reaches a model or provider.
    // The answer use cases it calls read stored data only (Features 167, 170, 172).
    [Fact]
    public void TheUseCase_DependsOnlyOnTheTwoReadsTheAnswerUseCasesAndTheirSettings()
    {
        var parameters = typeof(OptionAnswerRefreshUseCase).GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.ParameterType)
            .ToArray();

        Assert.Equal(
            [
                typeof(IConversationRepository), typeof(IMessageRepository), typeof(IOptionComparisonUseCase),
                typeof(IOptionContractAnalyticsUseCase), typeof(IUnderlyingVolatilityUseCase), typeof(IOptionScreenerUseCase),
                typeof(IOptionScenarioUseCase), typeof(OptionAnswersOptions), typeof(OptionAnalyticsOptions)
            ],
            parameters);
    }

    // ── Step 2: contract analysis, volatility and screen (AC-12) ──────────────

    [Fact]
    public void Rebuild_OfAContractAnalysis_KeepsTheContractAndTheQuantity()
    {
        Assert.Equal(
            new OptionContractAnalysisQuery("ضمخا9021", 3),
            OptionAnswerRefreshRequest.ContractQueryOf(Contract(" ضمخا9021 ", 3)));
        Assert.Null(OptionAnswerRefreshRequest.ContractQueryOf(Contract("", 1)));
        Assert.Null(OptionAnswerRefreshRequest.ContractQueryOf(Contract("ضمخا9021", 0)));
        Assert.Null(OptionAnswerRefreshRequest.ContractQueryOf(Contract("ضمخا9021", OptionComparisonUseCase.MaxQuantity + 1)));
    }

    [Fact]
    public void Rebuild_OfAVolatilityAnswer_KeepsTheUnderlying()
    {
        Assert.Equal("اخابر", OptionAnswerRefreshRequest.VolatilityUnderlyingOf(Volatility(" اخابر ")));
        Assert.Null(OptionAnswerRefreshRequest.VolatilityUnderlyingOf(Volatility(" ")));
    }

    public static TheoryData<OptionScreenSortKey?, OptionScreenSortDirection?> EveryOrder()
    {
        var data = new TheoryData<OptionScreenSortKey?, OptionScreenSortDirection?> { { null, null } };
        foreach (var direction in Enum.GetValues<OptionScreenSortDirection>())
        {
            data.Add(null, direction);
            foreach (var key in Enum.GetValues<OptionScreenSortKey>())
                data.Add(key, direction);
        }

        return data;
    }

    // AC-12: every filter field, every sort key and both directions come back exactly as the screener applied them.
    [Theory]
    [MemberData(nameof(EveryOrder))]
    public void Rebuild_OfAScreen_GivesBackEveryFilterAndTheOrder(OptionScreenSortKey? key, OptionScreenSortDirection? direction)
    {
        foreach (var right in Enum.GetValues<OptionRight>())
        {
            var applied = Criteria(EveryFilter(right) with { SortKey = key, SortDirection = direction, Limit = 7 });

            var question = OptionAnswerRefreshRequest.ScreenQueryOf(Screen(applied, "اخابر"));

            Assert.NotNull(question);
            Assert.Equal("اخابر", question.UnderlyingSymbol);
            Assert.Equal(Shape(applied), Shape(question.Criteria));
        }
    }

    [Fact]
    public void Rebuild_OfAScreen_IsCheckedWithEveryFilterField()
    {
        var filters = OptionScreenerUseCase.Filters(Criteria(EveryFilter(OptionRight.Call)));

        var notFilters = new[] { OptionScreenField.Sort, OptionScreenField.Limit };
        Assert.Equal(
            Enum.GetValues<OptionScreenField>().Except(notFilters).Select(field => OptionAnalyticsCodes.Of(field)),
            filters.Select(filter => filter.Field));
    }

    [Fact]
    public void Rebuild_OfAScreenWithoutFilters_AsksTheWholeMarketAgain()
    {
        var applied = Criteria(new OptionScreenRequestValues());

        var question = OptionAnswerRefreshRequest.ScreenQueryOf(Screen(applied, null));

        Assert.NotNull(question);
        Assert.Null(question.UnderlyingSymbol);
        Assert.Equal(Shape(applied), Shape(question.Criteria));
    }

    [Theory]
    [InlineData("unknown_field", null, null, null)]
    [InlineData("sort", null, null, null)]
    [InlineData("relative_spread", null, "3", null)]
    [InlineData("relative_spread", "0.1", null, null)]
    [InlineData("days_to_expiry", "1.5", null, null)]
    [InlineData("days_to_expiry", "-1", null, null)]
    [InlineData("open_interest", "1", "5", null)]
    [InlineData("side", null, null, "1")]
    [InlineData("side", null, null, "call,put")]
    [InlineData("moneyness", null, null, "")]
    [InlineData("moneyness", null, null, "deep")]
    [InlineData("delta", "0.9", "0.1", null)]
    public void Rebuild_OfAScreen_RefusesAFilterTheScreenerWouldNotHaveApplied(string field, string? minimum, string? maximum, string? values)
    {
        var filter = new OptionScreenFilterView(
            field,
            minimum is null ? null : decimal.Parse(minimum, System.Globalization.CultureInfo.InvariantCulture),
            maximum is null ? null : decimal.Parse(maximum, System.Globalization.CultureInfo.InvariantCulture),
            values?.Split(',', StringSplitOptions.RemoveEmptyEntries));
        var saved = Screen(Criteria(new OptionScreenRequestValues()), null) with { Filters = [filter] };

        Assert.Null(OptionAnswerRefreshRequest.ScreenQueryOf(saved));
    }

    [Theory]
    [InlineData("open_interest", "descending", false)]
    [InlineData("open_interest", "1", true)]
    [InlineData("unknown_key", "descending", true)]
    [InlineData("difference", "sideways", true)]
    public void Rebuild_OfAScreen_ChecksTheSavedOrder(string key, string direction, bool refused)
    {
        var saved = Screen(Criteria(new OptionScreenRequestValues()), null) with
        {
            SortKey = key, SortDirection = direction, SortIsDefault = false
        };

        Assert.Equal(refused, OptionAnswerRefreshRequest.ScreenQueryOf(saved) is null);
    }

    [Fact]
    public void Rebuild_OfAScreen_RefusesALimitOutsideItsBounds()
    {
        var saved = Screen(Criteria(new OptionScreenRequestValues()), null) with { Limit = OptionScreenCriteria.MaximumLimit + 1 };

        Assert.Null(OptionAnswerRefreshRequest.ScreenQueryOf(saved));
    }

    [Fact]
    public async Task Refresh_OfAContractAnalysis_AsksTheContractAgain()
    {
        var fresh = Contract("ضمخا9021", 3);
        var analytics = new Analytics { Contract = new OptionContractAnalysisOutcome(fresh, OptionAnalyticsFailure.None) };
        var saved = new OptionAnalytics(1, OptionAnalyticsKind.ContractAnalysis, Contract: Contract("ضمخا9021", 3));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Equal(OptionAnswerRefreshRequest.ContractAnalysisKind, result.Kind);
        Assert.Equal(OptionAnalytics.CurrentVersion, result.OptionAnalytics!.Version);
        Assert.Equal(OptionAnalyticsKind.ContractAnalysis, result.OptionAnalytics.Kind);
        Assert.Same(fresh, result.OptionAnalytics.Contract);
        Assert.Null(result.OptionComparison);
        Assert.Equal(new OptionContractAnalysisQuery("ضمخا9021", 3), Assert.Single(analytics.Asked));
    }

    [Theory]
    [InlineData(OptionAnalyticsFailure.UnknownContract, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionAnalyticsFailure.ContractExpired, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionAnalyticsFailure.NoUnderlyingPrice, OptionAnswerRefreshFailure.NoUnderlyingPrice)]
    [InlineData(OptionAnalyticsFailure.NoOptionContracts, OptionAnswerRefreshFailure.NoOptionContracts)]
    public async Task Refresh_OfAContractAnalysis_NamesWhyThereIsNoAnswer(OptionAnalyticsFailure failure, OptionAnswerRefreshFailure expected)
    {
        var analytics = new Analytics { Contract = new OptionContractAnalysisOutcome(null, failure) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.ContractAnalysis, Contract: Contract("ضمخا9021", 1));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(expected, result.Failure);
        Assert.Null(result.OptionAnalytics);
    }

    [Fact]
    public async Task Refresh_OfAVolatilityAnswer_AsksTheUnderlyingAgain()
    {
        var fresh = Volatility("اخابر");
        var analytics = new Analytics { Volatility = new OptionVolatilityOutcome(fresh, OptionAnalyticsFailure.None) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Volatility, Volatility: Volatility("اخابر"));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Equal(OptionAnswerRefreshRequest.VolatilityKind, result.Kind);
        Assert.Same(fresh, result.OptionAnalytics!.Volatility);
        Assert.Equal("اخابر", Assert.Single(analytics.Asked));
    }

    [Fact]
    public async Task Refresh_OfAScreen_AsksTheSameFiltersAgain_AndAnEmptyResultIsAnAnswer()
    {
        var applied = Criteria(EveryFilter(OptionRight.Call) with { SortKey = OptionScreenSortKey.Difference });
        var fresh = Screen(applied, "اخابر");
        var analytics = new Analytics { Screen = new OptionScreenOutcome(fresh, OptionScreenFailure.None) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Screen, Screen: Screen(applied, "اخابر"));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Equal(OptionAnswerRefreshRequest.ScreenKind, result.Kind);
        Assert.Same(fresh, result.OptionAnalytics!.Screen);
        Assert.Empty(fresh.Rows);
        var asked = Assert.IsType<OptionScreenQuery>(Assert.Single(analytics.Asked));
        Assert.Equal("اخابر", asked.UnderlyingSymbol);
        Assert.Equal(Shape(applied), Shape(asked.Criteria));
    }

    [Theory]
    [InlineData(OptionScreenFailure.NoOptionContracts, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionScreenFailure.NoSnapshot, OptionAnswerRefreshFailure.NoOptionAnswer)]
    public async Task Refresh_OfAScreen_NamesWhyThereIsNoAnswer(OptionScreenFailure failure, OptionAnswerRefreshFailure expected)
    {
        var analytics = new Analytics { Screen = new OptionScreenOutcome(null, failure) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Screen, Screen: Screen(Criteria(new OptionScreenRequestValues()), "اخابر"));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(expected, result.Failure);
    }

    [Fact]
    public async Task Refresh_OfAScreenWithAFilterThatNoLongerPasses_IsNotAnOptionAnswer()
    {
        var analytics = new Analytics();
        var screen = Screen(Criteria(new OptionScreenRequestValues()), null) with
        {
            Filters = [new OptionScreenFilterView("relative_spread", null, 3m)]
        };

        var result = await AnalyticsUseCase(analytics, new OptionAnalytics(4, OptionAnalyticsKind.Screen, Screen: screen))
            .ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, result.Failure);
        Assert.Empty(analytics.Asked);
    }

    public static TheoryData<OptionAnalyticsKind> RefreshedKinds() =>
        new()
        {
            OptionAnalyticsKind.ContractAnalysis, OptionAnalyticsKind.Volatility, OptionAnalyticsKind.Screen,
            OptionAnalyticsKind.Scenario
        };

    [Theory]
    [MemberData(nameof(RefreshedKinds))]
    public async Task Refresh_IsOffWhileTheCapabilityOfTheAnswerIsOff(OptionAnalyticsKind kind)
    {
        var analytics = new Analytics();
        var saved = new OptionAnalytics(4, kind,
            Contract: Contract("ضمخا9021", 1),
            Volatility: Volatility("اخابر"),
            Screen: Screen(Criteria(new OptionScreenRequestValues()), null),
            Scenario: Scenario());
        var off = new OptionAnalyticsOptions
        {
            ContractAnalysisEnabled = kind != OptionAnalyticsKind.ContractAnalysis,
            VolatilityEnabled = kind != OptionAnalyticsKind.Volatility,
            ScreenEnabled = kind != OptionAnalyticsKind.Screen,
            ScenarioEnabled = kind != OptionAnalyticsKind.Scenario
        };

        var result = await AnalyticsUseCase(analytics, saved, off).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.SwitchedOff, result.Failure);
        Assert.Empty(analytics.Asked);
    }

    // ── Step 3: scenario (AC-13) ─────────────────────────────────────────────

    // AC-13: a target price is asked again as the price, not as the change it was against the price of that moment.
    [Fact]
    public void Rebuild_OfAScenario_KeepsTheAskedTargetPrice_AndTheOtherAskedAxes()
    {
        // At 1,500 rial the target 1,800 was the change +0.2; the question also asked for -10% itself.
        var saved = Scenario(
            stance: "short", quantity: 4, entryPrice: 160, entrySource: "user", underlyingPrice: 1500,
            moves: [-0.1m, 0.2m], targets: [1800m], days: [5, 20], shifts: [-10m, 10m]);

        var question = OptionAnswerRefreshRequest.ScenarioQueryOf(saved);

        Assert.NotNull(question);
        Assert.Equal("ضمخا9021", question.ContractSymbol);
        Assert.Equal(OptionStance.Short, question.Stance);
        Assert.Equal(4, question.Quantity);
        Assert.Equal(160m, question.EntryPrice);
        Assert.Equal([-0.1m], question.Moves!);
        Assert.Equal([1800m], question.TargetPrices!);
        Assert.Equal([5, 20], question.Days!);
        Assert.Equal([-10m, 10m], question.VolatilityShifts!);
    }

    [Theory]
    [InlineData("ask_fill")]
    [InlineData("bid_fill")]
    [InlineData("market_basis")]
    public void Rebuild_OfAScenario_TakesTheMarketPriceAgain_WhenTheUserGaveNone(string entrySource)
    {
        var question = OptionAnswerRefreshRequest.ScenarioQueryOf(Scenario(entryPrice: 310, entrySource: entrySource));

        Assert.NotNull(question);
        Assert.Null(question.EntryPrice);
    }

    [Fact]
    public void Rebuild_OfAScenarioBeforeVersion5_AsksTheSavedChangesAgain()
    {
        var question = OptionAnswerRefreshRequest.ScenarioQueryOf(Scenario(moves: [-0.1m, 0.2m]));

        Assert.NotNull(question);
        Assert.Equal([-0.1m, 0.2m], question.Moves!);
        Assert.Null(question.TargetPrices);
    }

    [Fact]
    public void Rebuild_OfTheDefaultScenario_AsksForTheDefaults()
    {
        var question = OptionAnswerRefreshRequest.ScenarioQueryOf(Scenario(stance: "covered"));

        Assert.Equal(new OptionScenarioQuery("ضمخا9021", OptionStance.Covered), question);
    }

    [Theory]
    [InlineData("", "long", 1, 0)]
    [InlineData("ضمخا9021", "sideways", 1, 0)]
    [InlineData("ضمخا9021", "1", 1, 0)]
    [InlineData("ضمخا9021", "long", 0, 0)]
    [InlineData("ضمخا9021", "long", OptionComparisonUseCase.MaxQuantity + 1, 0)]
    [InlineData("ضمخا9021", "long", 1, -5)]
    public void Rebuild_OfAScenario_RefusesWhatTheScenarioWouldNotAsk(string contract, string stance, int quantity, int target)
    {
        var saved = Scenario(stance: stance, quantity: quantity, targets: target == 0 ? null : [target]) with
        {
            ContractSymbol = contract
        };

        Assert.Null(OptionAnswerRefreshRequest.ScenarioQueryOf(saved));
    }

    [Fact]
    public void Rebuild_OfAScenario_RefusesAUserEntryPriceThatIsNotPositive()
    {
        Assert.Null(OptionAnswerRefreshRequest.ScenarioQueryOf(Scenario(entryPrice: 0, entrySource: "user")));
    }

    [Fact]
    public async Task Refresh_OfAScenario_AsksTheSamePositionAgain()
    {
        var fresh = Scenario(underlyingPrice: 1600);
        var analytics = new Analytics { ScenarioOutcome = new OptionScenarioOutcome(fresh, OptionScenarioFailure.None) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Scenario,
            Scenario: Scenario(entryPrice: 150, entrySource: "user", quantity: 2, targets: [1800m]));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        Assert.Equal(OptionAnswerRefreshRequest.ScenarioKind, result.Kind);
        Assert.Equal(OptionAnalytics.CurrentVersion, result.OptionAnalytics!.Version);
        Assert.Equal(OptionAnalyticsKind.Scenario, result.OptionAnalytics.Kind);
        Assert.Same(fresh, result.OptionAnalytics.Scenario);
        var asked = Assert.IsType<OptionScenarioQuery>(Assert.Single(analytics.Asked));
        Assert.Equal(150m, asked.EntryPrice);
        Assert.Equal(2, asked.Quantity);
        Assert.Equal([1800m], asked.TargetPrices!);
    }

    [Fact]
    public async Task Refresh_OfAScenarioThatCannotBeAskedAgain_IsRefusedWithoutAsking()
    {
        var analytics = new Analytics();
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Scenario, Scenario: Scenario(quantity: 0));

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(OptionAnswerRefreshFailure.NoOptionAnswer, result.Failure);
        Assert.Equal(OptionAnswerRefreshRequest.ScenarioKind, result.Kind);
        Assert.Empty(analytics.Asked);
    }

    [Theory]
    [InlineData(OptionScenarioFailure.UnknownContract, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionScenarioFailure.ContractExpired, OptionAnswerRefreshFailure.NoOptionContracts)]
    [InlineData(OptionScenarioFailure.NoUnderlyingPrice, OptionAnswerRefreshFailure.NoUnderlyingPrice)]
    [InlineData(OptionScenarioFailure.NoEntryPrice, OptionAnswerRefreshFailure.NoOptionAnswer)]
    [InlineData(OptionScenarioFailure.NoVolatility, OptionAnswerRefreshFailure.NoOptionAnswer)]
    [InlineData(OptionScenarioFailure.AxesRejected, OptionAnswerRefreshFailure.NoOptionAnswer)]
    public async Task Refresh_OfAScenario_NamesWhyThereIsNoAnswer(OptionScenarioFailure failure, OptionAnswerRefreshFailure expected)
    {
        var analytics = new Analytics { ScenarioOutcome = new OptionScenarioOutcome(null, failure) };
        var saved = new OptionAnalytics(4, OptionAnalyticsKind.Scenario, Scenario: Scenario());

        var result = await AnalyticsUseCase(analytics, saved).ExecuteAsync(Query(), default);

        Assert.Equal(expected, result.Failure);
        Assert.Null(result.OptionAnalytics);
    }

    [Fact]
    public void TheScenario_SavesTheAskedTargetPrices_InVersion5()
    {
        var withTarget = JsonSerializer.Serialize(Scenario(targets: [1800m]));
        var beforeVersion5 = JsonSerializer.Serialize(Scenario())
            .Replace(",\"RequestedTargetPrices\":null", string.Empty, StringComparison.Ordinal);

        Assert.True(OptionAnalytics.CurrentVersion >= 5);
        Assert.Contains("\"RequestedTargetPrices\":[1800]", withTarget, StringComparison.Ordinal);
        Assert.DoesNotContain("RequestedTargetPrices", beforeVersion5, StringComparison.Ordinal);
        Assert.Null(JsonSerializer.Deserialize<OptionScenarioAnalysis>(beforeVersion5)!.RequestedTargetPrices);
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(5, true)]
    [InlineData(15, true)]
    [InlineData(300, true)]
    [InlineData(4, false)]
    [InlineData(301, false)]
    public void TheGapBetweenTwoRefreshes_IsBetween5And300Seconds(int seconds, bool valid)
    {
        var options = new OptionAnswersOptions { RefreshMinimumGapSeconds = seconds };

        Assert.Equal(valid, options.IsValid(out _));
    }

    [Fact]
    public void Refresh_IsOnByDefault_WithA15SecondGap()
    {
        var options = new OptionAnswersOptions();

        Assert.True(options.RefreshEnabled);
        Assert.Equal(15, options.RefreshMinimumGapSeconds);
    }

    [Fact]
    public void TheComparison_SavesTheAskedExpiry_SinceVersion3()
    {
        Assert.True(OptionOrderBookLevel.TryCreate(1, 0, 0, 1, 544, 10, 1, out var level));
        var contract = new OptionMarketContract("ضمخا9021", OptionSide.Call, 1000, Near, 1000, 7, null, [level!]);
        var snapshot = new OptionMarketSnapshot("اخابر", "IRO1MKBT0001", new OptionUnderlyingQuote(1489, Today, Now), [Near, Far], [contract], Now, Now);

        var asked = OptionComparisonPolicy.Build(snapshot, new OptionComparisonQuery("اخابر", OptionComparisonView.Call, 1, Near), new OptionAnswersOptions(), null);
        var nearest = OptionComparisonPolicy.Build(snapshot, new OptionComparisonQuery("اخابر", OptionComparisonView.Call), new OptionAnswersOptions(), null);

        Assert.True(asked.Version >= 3);
        Assert.Equal(Near, asked.RequestedExpiryDate);
        Assert.Null(nearest.RequestedExpiryDate);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static OptionAnswerRefreshQuery Query() => new(Tenant, Actor, Conversation, Message);

    private static readonly OptionAnalyticsOptions AllAnalyticsOn = new()
    {
        ContractAnalysisEnabled = true, VolatilityEnabled = true, ScreenEnabled = true, ScenarioEnabled = true
    };

    private static OptionAnswerRefreshUseCase UseCase(IOptionComparisonUseCase comparison, AssistantMessagePayload payload) =>
        new(new OneConversation(), new OneMessage(Assistant(payload)), comparison,
            Analytics.None, Analytics.None, Analytics.None, Analytics.None, new OptionAnswersOptions { Enabled = true }, AllAnalyticsOn);

    private static OptionAnswerRefreshUseCase AnalyticsUseCase(
        Analytics analytics, OptionAnalytics saved, OptionAnalyticsOptions? analyticsOptions = null)
    {
        var payload = Payload(null) with { OptionAnalytics = saved };
        var comparison = new RecordingComparison(new OptionComparisonOutcome(null, OptionComparisonFailure.None, []));
        return new OptionAnswerRefreshUseCase(
            new OneConversation(), new OneMessage(Assistant(payload)), comparison, analytics, analytics, analytics, analytics,
            new OptionAnswersOptions { Enabled = true }, analyticsOptions ?? AllAnalyticsOn);
    }

    /// <summary>A saved answer with the members the refresh reads; the others keep their defaults.</summary>
    private static OptionContractAnalysis Contract(string symbol, int quantity) =>
        JsonSerializer.Deserialize<OptionContractAnalysis>("{}")! with { ContractSymbol = symbol, Quantity = quantity };

    /// <summary>A saved scenario with the members the refresh reads; the others keep their defaults.</summary>
    private static OptionScenarioAnalysis Scenario(
        string stance = "long",
        int quantity = 1,
        decimal entryPrice = 310,
        string entrySource = "ask_fill",
        decimal underlyingPrice = 1500,
        decimal[]? moves = null,
        decimal[]? targets = null,
        int[]? days = null,
        decimal[]? shifts = null) =>
        JsonSerializer.Deserialize<OptionScenarioAnalysis>("{}")! with
        {
            ContractSymbol = "ضمخا9021",
            Stance = stance,
            Quantity = quantity,
            EntryPrice = entryPrice,
            EntryPriceSource = entrySource,
            UnderlyingPrice = underlyingPrice,
            RequestedMoves = moves ?? [],
            RequestedTargetPrices = targets,
            RequestedDays = days ?? [],
            RequestedVolatilityShifts = shifts ?? []
        };

    private static OptionVolatilityAnalysis Volatility(string underlying) =>
        JsonSerializer.Deserialize<OptionVolatilityAnalysis>("{}")! with { UnderlyingSymbol = underlying };

    /// <summary>Every filter of the screener set, inside its bounds.</summary>
    private static OptionScreenRequestValues EveryFilter(OptionRight right) => new(
        Right: right,
        MinimumDaysToExpiry: 5,
        MaximumDaysToExpiry: 90,
        Moneyness: [OptionMoneyness.OutOfTheMoney, OptionMoneyness.AtTheMoney],
        MinimumAbsoluteDelta: 0.25m,
        MaximumAbsoluteDelta: 0.75m,
        MinimumOpenInterest: 1000,
        MinimumTradeValue: 5_000_000_000m,
        MaximumRelativeSpread: 0.05m,
        MinimumDepth: 50,
        MinimumImpliedVolatility: 0.2m,
        MaximumImpliedVolatility: 0.9m,
        MinimumImpliedToHistorical: 0.8m,
        MaximumImpliedToHistorical: 1.6m,
        MinimumDifference: -0.1m,
        MaximumDifference: 0.25m);

    private static OptionScreenCriteria Criteria(OptionScreenRequestValues values)
    {
        Assert.Empty(OptionScreenCriteria.TryCreate(values, out var criteria));
        return criteria!;
    }

    /// <summary>A screen as the screener saves it for <paramref name="criteria"/>.</summary>
    private static OptionScreenAnalysis Screen(OptionScreenCriteria criteria, string? underlying) => new(
        underlying,
        OptionScreenerUseCase.Filters(criteria),
        OptionAnalyticsCodes.Of(criteria.SortKey),
        OptionAnalyticsCodes.Of(criteria.SortDirection),
        criteria.SortIsDefault,
        criteria.Limit,
        TotalMatches: 0,
        UniverseSize: 0,
        Rows: [],
        SnapshotDate: Today,
        SnapshotComputedAt: Now,
        AsOfDate: Today,
        OrderBookIsCurrent: true,
        OrderBookObservedAt: Now,
        OpenInterestObservedAt: Now,
        Model: "black_scholes",
        ModelVersion: 1);

    /// <summary>What a screen applies, as text: the filters as the payload states them, the order and the size.</summary>
    private static string Shape(OptionScreenCriteria criteria) => JsonSerializer.Serialize(new
    {
        Filters = OptionScreenerUseCase.Filters(criteria),
        criteria.SortKey,
        criteria.SortDirection,
        criteria.SortIsDefault,
        criteria.Limit
    });

    private static MessageRecord Assistant(AssistantMessagePayload payload) =>
        new(Message, Conversation, MessageRole.Assistant, "متن پاسخ", null, Now, payload);

    private static AssistantMessagePayload Payload(OptionComparison? comparison) =>
        JsonSerializer.Deserialize<AssistantMessagePayload>("""{"Version":1}""")! with
        {
            OptionComparison = comparison
        };

    private static OptionComparison Saved(
        OptionComparisonView view = OptionComparisonView.Call,
        int quantity = 1,
        DateOnly[]? expiries = null,
        DateOnly[]? listed = null,
        string? requested = null)
    {
        var shown = expiries ?? [Near];
        var rows = shown
            .Select((expiry, index) => new OptionComparisonExpiry(expiry, expiry.DayNumber - Today.DayNumber,
            [
                new OptionComparisonRow(
                    index == 0 && requested is not null ? requested : $"ض{index}", 1000, 1000, 7, OptionRowState.Fillable, 544, 10, null,
                    IsNearestToMoney: index == 0, IsRequestedContract: index == 0 && requested is not null, Highlights: [])
            ]))
            .ToArray();
        return new OptionComparison(
            OptionComparison.CurrentVersion, "اخابر", OptionUnderlyingClass.Share, 1654, Today, Now, quantity, view,
            [new OptionComparisonViewResult(OptionComparisonView.Call, rows), new OptionComparisonViewResult(OptionComparisonView.Put, [])],
            listed ?? shown, new OptionFeeRates(0.001m, 0.0005m, 0.005m), true, Now, Now);
    }

    private sealed class RecordingComparison(OptionComparisonOutcome outcome) : IOptionComparisonUseCase
    {
        public List<OptionComparisonQuery> Queries { get; } = [];

        public Task<OptionComparisonOutcome> ExecuteAsync(OptionComparisonQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Task.FromResult(outcome);
        }
    }

    /// <summary>The four analytics answers; each records what it was asked and gives its configured outcome.</summary>
    private sealed class Analytics :
        IOptionContractAnalyticsUseCase, IUnderlyingVolatilityUseCase, IOptionScreenerUseCase, IOptionScenarioUseCase
    {
        public static Analytics None => new();

        public OptionContractAnalysisOutcome Contract { get; init; } = new(null, OptionAnalyticsFailure.UnknownContract);
        public OptionVolatilityOutcome Volatility { get; init; } = new(null, OptionAnalyticsFailure.NoUnderlyingPrice);
        public OptionScreenOutcome Screen { get; init; } = new(null, OptionScreenFailure.NoSnapshot);
        public OptionScenarioOutcome ScenarioOutcome { get; init; } = new(null, OptionScenarioFailure.UnknownContract);
        public List<object> Asked { get; } = [];

        public Task<OptionContractAnalysisOutcome> ExecuteAsync(OptionContractAnalysisQuery query, CancellationToken cancellationToken)
        {
            Asked.Add(query);
            return Task.FromResult(Contract);
        }

        public Task<OptionVolatilityOutcome> ExecuteAsync(string underlyingSymbol, CancellationToken cancellationToken)
        {
            Asked.Add(underlyingSymbol);
            return Task.FromResult(Volatility);
        }

        public Task<OptionScreenOutcome> ExecuteAsync(OptionScreenQuery query, CancellationToken cancellationToken)
        {
            Asked.Add(query);
            return Task.FromResult(Screen);
        }

        public Task<OptionScenarioOutcome> ExecuteAsync(OptionScenarioQuery query, CancellationToken cancellationToken)
        {
            Asked.Add(query);
            return Task.FromResult(ScenarioOutcome);
        }
    }

    /// <summary>One conversation of one owner. Every member that writes fails the test (AC-01).</summary>
    private sealed class OneConversation : IConversationRepository
    {
        public Task<ConversationSummary?> FindAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(conversationId == Conversation && tenantId == Tenant && actorId == Actor
                ? new ConversationSummary(Conversation, Tenant, Actor, Now, Now, 2, "اختیار خرید اخابر")
                : null);

        public Task<Guid> CreateAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<Guid> CreateEmptyAsync(Guid tenantId, Guid actorId, DateTimeOffset startedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<IReadOnlyCollection<ConversationSummary>> ListByActorAsync(Guid tenantId, Guid actorId, int limit, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh reads one conversation.");

        public Task TouchAsync(Guid conversationId, DateTimeOffset updatedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<bool> DeleteAsync(Guid conversationId, Guid tenantId, Guid actorId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<PersistedConversationExchange> PersistExchangeAsync(ConversationExchange exchange, bool createConversation, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");
    }

    private sealed class OneMessage(MessageRecord message) : IMessageRepository
    {
        public Task<Guid> AppendAsync(Guid conversationId, MessageRole role, string content, string? scannerQueryPlanJson, DateTimeOffset createdAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A refresh must not write.");

        public Task<IReadOnlyCollection<MessageRecord>> ListByConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<MessageRecord>>(conversationId == message.ConversationId ? [message] : []);
    }
}
