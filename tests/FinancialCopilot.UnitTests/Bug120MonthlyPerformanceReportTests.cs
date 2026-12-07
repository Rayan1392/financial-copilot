using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-120: «گزارش عملکرد ماهانه فباهنر» is the monthly activity report of فباهنر. It was read as the quarterly income
/// table with the company «ماهانه فباهنر». Pure in-memory; no provider calls.
/// </summary>
public sealed class Bug120MonthlyPerformanceReportTests
{
    private static QueryInterpretation Interpret(string question) =>
        new DeterministicCapabilityInterpreter(
                new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()), null,
                Feature154RoutingScope.V2, new Feature161CashFlowRoutingScope(true, Feature154RoutingScope.V2))
            .Interpret(question);

    [Theory]
    [InlineData("گزارش عملکرد ماهانه فباهنر")]
    [InlineData("گزارش فعالیت ماهانه فباهنر")]
    [InlineData("عملکرد ماهانه فباهنر")]
    [InlineData("فعالیت ماهانه فباهنر")]
    [InlineData("گزارش عملکرد ماهانه فباهنر را نشان بده")]
    public void MonthlyReportWording_IsTheMonthlyActivityTrendOfTheNamedCompany(string question)
    {
        var interpretation = Interpret(question);

        Assert.Equal("monthly_activity_trend", interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode);
        Assert.Equal(["فباهنر"], interpretation.EntityMentions.Select(mention => mention.Text));
        Assert.False(FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(question));
        Assert.False(FinancialStatementTableIntentRules.LooksLikeQuarterlyReportTableQuery(question));
        Assert.True(MonthlyActivityTrendIntentRules.LooksLikeMonthlyActivityTrendQuery(question));
        Assert.Equal("فباهنر", MonthlyActivityTrendIntentRules.ExtractCompanySymbol(question));
    }

    [Theory]
    [InlineData("گزارش عملکرد فباهنر")]
    [InlineData("گزارش عملکرد فصلی فباهنر")]
    [InlineData("گزارش عملکرد فصلی و ماهانه فباهنر")]
    public void QuarterlyWording_StaysTheQuarterlyTable(string question)
    {
        Assert.True(FinancialStatementTableIntentRules.LooksLikeV2QuarterlyReportTableQuery(question));
        Assert.Equal("financial_statement_table", Interpret(question).CapabilityCandidates.FirstOrDefault()?.CapabilityCode);
        Assert.Equal(["فباهنر"], Interpret(question).EntityMentions.Select(mention => mention.Text));
    }
}
