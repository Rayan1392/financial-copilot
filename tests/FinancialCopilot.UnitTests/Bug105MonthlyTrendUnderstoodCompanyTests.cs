using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.AI.OrchestrationV2.Workflow;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-105: the monthly sales trend route answers about the company the question was understood to name, not about a
/// question word («چارت», «شرکت») picked by its own text parser. Pure in-memory; no provider calls.
/// </summary>
public sealed class Bug105MonthlyTrendUnderstoodCompanyTests
{
    [Theory]
    [InlineData("چارت روند فروش فولاد", "فولاد")]
    [InlineData("روند فروش نماد شرکت فرابورس را نشون بده", "فرابورس")]
    [InlineData("روند فروش ماهانه بازرگام را نشان بده", "بازرگام")] // BUG-054
    [InlineData("نمودار روند فروش فولاد", "فولاد")]
    public void TextParser_SkipsQuestionWords_AndKeepsLongSymbols(string question, string expected)
    {
        Assert.True(MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(question));
        Assert.Equal(expected, MonthlyActivityTrendIntentRules.ExtractCompanySymbol(question));
    }

    [Theory]
    [InlineData("چارت روند فروش فولاد", "فولاد")]
    [InlineData("روند فروش نماد شرکت فرابورس را نشون بده", "فرابورس")]
    public void UnderstandingStep_NamesTheSameCompany(string question, string expected)
    {
        var interpretation = new DeterministicCapabilityInterpreter(
                new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()), null,
                Feature154RoutingScope.V2, new Feature161CashFlowRoutingScope(true, Feature154RoutingScope.V2))
            .Interpret(question);

        Assert.Equal("monthly_activity_trend", interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode);
        Assert.Equal([expected], interpretation.EntityMentions.Select(mention => mention.Text));
    }

    [Fact]
    public void Route_UsesTheFramesCompany_OverTheTextParser()
    {
        // The frame names «فملی» while the text would give «فولاد»: the understood company wins.
        var request = Request("چارت روند فروش فولاد", Frame(companySlot: "فملی"));

        Assert.Equal("فملی", FinancialCopilotWorkflowDefinition.MonthlyActivityTrendCompany(request));
    }

    [Fact]
    public void Route_KeepsFeature178Correction_First()
    {
        var request = Request("روند فروش فولاذ", Frame(companySlot: "فولاد", correction: new EntityCorrection("فولاذ", "فولاد", "فولاد مبارکه")));

        Assert.Equal("فولاد", FinancialCopilotWorkflowDefinition.MonthlyActivityTrendCompany(request));
    }

    [Fact]
    public void Route_WithoutACompanyInTheFrame_UsesTheTextParser()
    {
        Assert.Equal("فولاد", FinancialCopilotWorkflowDefinition.MonthlyActivityTrendCompany(Request("چارت روند فروش فولاد", null)));
        Assert.Equal("فولاد", FinancialCopilotWorkflowDefinition.MonthlyActivityTrendCompany(
            Request("چارت روند فروش فولاد", Frame(companySlot: null))));
    }

    private static AiQueryRequest Request(string message, ValidatedQueryFrame? frame) =>
        new(message, Guid.NewGuid(), Guid.NewGuid(), "bug-105") { SemanticFrame = frame };

    private static ValidatedQueryFrame Frame(string? companySlot, EntityCorrection? correction = null) =>
        new(
            "monthly_activity_trend", 1,
            companySlot is null
                ? []
                : [new ResolvedQuerySlot(QuerySlotType.CompanyOrSymbol, companySlot, QueryValueProvenance.UserExplicit, 1m,
                    QuerySlotValidationState.Valid, "monthly_activity_trend")],
            new("q", "q", "fa", [], [], [], null, null, null, [], [], 1m, [], 1),
            EntityCorrection: correction);
}
