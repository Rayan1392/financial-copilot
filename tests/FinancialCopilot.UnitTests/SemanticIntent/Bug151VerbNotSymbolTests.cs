using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;
using FinancialCopilot.Application.FinancialData.Options;
using static FinancialCopilot.UnitTests.SemanticIntent.SemanticIntentTestKit;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>BUG-151: a trade verb is never a symbol; a put choice with money and no holding is a selection, not a hedge.</summary>
public sealed class Bug151VerbNotSymbolTests
{
    [Theory]
    [InlineData("میخوام اختیار خرید بگیرم", OptionComparisonView.Call)]
    [InlineData("اختیار فروش بگیرم", OptionComparisonView.Put)]
    [InlineData("میخوام اختیار خرید می‌گیرم", OptionComparisonView.Call)]
    [InlineData("اختیار خرید می گیرم", OptionComparisonView.Call)]
    [InlineData("میخوام اختیار خرید معامله کنم", OptionComparisonView.Call)]
    [InlineData("میخوام اختیار خرید داشته باشم", OptionComparisonView.Call)]
    public void FixedRule_NeverReadsAVerbAsTheCompany(string message, OptionComparisonView view)
    {
        var request = OptionComparisonIntentRules.TryMatch(message);

        Assert.NotNull(request);
        Assert.Equal(view, request.View);
        Assert.Null(request.CompanyText);
    }

    [Fact]
    public void FixedRule_KeepsTheCompanyBesideAVerb() =>
        Assert.Equal("اخابر", OptionComparisonIntentRules.TryMatch("اختیار خرید اخابر بگیرم")?.CompanyText);

    [Theory]
    [InlineData("میخوام اختیار خرید بگیرم")]
    [InlineData("اختیار خرید اخابر بگیرم")]
    public void Detector_ReadsAVerbAsADecision(string message)
    {
        var detection = OptionDomainDetector.Detect(Turn(message, gateMatched: true));

        Assert.True(detection.InDomain);
        Assert.True(detection.Complex);
        Assert.Contains("decision", detection.Signals);
    }

    [Fact]
    public void PlainChainQuestion_KeepsTheFastPath() =>
        Assert.False(OptionDomainDetector.Detect(Turn("اختیار خرید اخابر", gateMatched: true)).Complex);

    [Fact]
    public void Fallback_NeverMakesAVerbTheUnderlying()
    {
        var envelope = OptionDeterministicExtractor.Extract("میخوام اختیار خرید بگیرم", Turn("میخوام اختیار خرید بگیرم"));

        Assert.False(envelope.Shared.ContainsKey(OptionIntentParameters.Underlying));
    }

    private const string ReelPutQuestion = "با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟";

    [Fact]
    public void ReelQuestion_IsNotAHedge_AndTheFallbackReadsASelection()
    {
        Assert.Null(OptionHedgeIntentRules.TryMatch(ReelPutQuestion));
        Assert.Null(OptionHedgeIntentRules.TryMatchSymbolAnswer(ReelPutQuestion));

        var envelope = OptionDeterministicExtractor.Extract(ReelPutQuestion, Turn(ReelPutQuestion));

        Assert.Equal(OptionIntentTypes.ContractSelection, envelope.Intents[0].Type);
        Assert.Equal("وبملت", envelope.Shared[OptionIntentParameters.Underlying][0].Text);
        Assert.Equal("put", envelope.Shared[OptionIntentParameters.OptionSide][0].Value);
        // G3 (F196 corpus q014…): «با X تومان» names no role; the fixed rules never make it firm.
        var money = Assert.Single(envelope.Shared[OptionIntentParameters.Money]);
        Assert.Equal(OptionIntentParameters.UnknownRole, money.Role);
    }

    [Theory]
    [InlineData("۱۰۰ هزار سهم وبملت دارم، کدام اختیار فروش را بگیرم؟")]
    [InlineData("پوشش ریسک وبملت با ۳۵ میلیون تومان")]
    [InlineData("برای وبملت چه اختیار فروشی بخرم")]
    [InlineData("۵۰ میلیون تومان وبملت خریدم، کدام اختیار فروش را بگیرم؟")]
    public void HedgeQuestions_StayHedges(string message) => Assert.NotNull(OptionHedgeIntentRules.TryMatch(message));

    [Fact]
    public void NoVerbIsASymbolOfTheCatalogFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature178", "symbol-catalog.tsv");
        var keys = File.ReadLines(path, Encoding.UTF8).Select(line => line.Split('\t')).Where(parts => parts.Length == 3)
            .SelectMany(parts => new[] { parts[0], parts[1] }).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(keys, OptionTradeVerbs.IsWord);
    }

    // ── chip (OQ-a) ─────────────────────────────────────────────────────────────────────────────────────────────

    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static ChatCapabilityAvailability Availability(bool underlyings) =>
        new(FinancialDataChatProvider.CyclicalWaves, ChatCapabilitySourceMap.Empty, optionAnswersEnabled: true,
            optionUnderlyingsEnabled: underlyings, optionSelectionEnabled: true);

    private static FollowUpSuggestionContext AskContext(string capability, string? metricSet, DialogueOutcome outcome = DialogueOutcome.ClarificationNeeded)
    {
        var interpretation = OptionComparisonIntentRules.BuildInterpretation("x", new OptionComparisonRequest(OptionComparisonView.Call, null), Registry.Version);
        var slots = metricSet is null
            ? Array.Empty<ResolvedQuerySlot>()
            : [new ResolvedQuerySlot(QuerySlotType.MetricSet, metricSet, QueryValueProvenance.UserExplicit, 1m, QuerySlotValidationState.Valid, capability)];
        var frame = new ValidatedQueryFrame(capability, Registry.Version, slots, interpretation);
        return new FollowUpSuggestionContext(
            new AiQueryRequest("میخوام اختیار خرید بگیرم", Guid.NewGuid(), Guid.NewGuid(), "151", SemanticFrame: frame),
            DetectedIntent.OptionSelection, outcome, "fa");
    }

    [Theory]
    [InlineData(OptionComparisonCapability.Code, "view=put;qty=1", OptionAskSymbolFollowUpProvider.PutsQuestion)]
    [InlineData(OptionComparisonCapability.Code, null, OptionAskSymbolFollowUpProvider.CallsQuestion)]
    [InlineData(OptionAnalyticsCapability.SelectionCode, "sr=put", OptionAskSymbolFollowUpProvider.PutsQuestion)]
    [InlineData(OptionAnalyticsCapability.SelectionCode, "sr=call", OptionAskSymbolFollowUpProvider.CallsQuestion)]
    public async Task AskForTheShare_OffersTheUnderlyingsOfThatSide(string capability, string? metricSet, string expected)
    {
        var provider = new OptionAskSymbolFollowUpProvider(Registry, Availability(underlyings: true));
        var context = AskContext(capability, metricSet);

        Assert.True(provider.CanHandle(context));
        var action = Assert.Single(await provider.BuildAsync(context, CancellationToken.None));
        Assert.Equal(expected, action.Message);
        Assert.Equal(OptionAnalyticsCapability.UnderlyingsCode, action.CapabilityCode);
        Assert.NotNull(OptionUnderlyingsIntentRules.TryMatch(expected));
    }

    [Fact]
    public void NoChip_WhenTheListIsOff_OrTheAnswerWasGiven()
    {
        Assert.False(new OptionAskSymbolFollowUpProvider(Registry, Availability(underlyings: false))
            .CanHandle(AskContext(OptionComparisonCapability.Code, null)));
        Assert.False(new OptionAskSymbolFollowUpProvider(Registry, Availability(underlyings: true))
            .CanHandle(AskContext(OptionComparisonCapability.Code, null, DialogueOutcome.Answered)));
    }
}
