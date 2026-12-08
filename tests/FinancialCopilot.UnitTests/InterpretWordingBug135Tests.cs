using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-135: «ترازنامه رمپنا را تفسیر کن» (the Feature 162 interpretation suggestion, typed by hand) answered
/// «نماد «رمپناتفسیر» را در فهرست نمادها پیدا نکردم». «تفسیر» now routes exactly like «تحلیل» on the V2 path.
/// </summary>
public sealed class InterpretWordingBug135Tests
{
    private static QueryInterpretation Interpret(string message) =>
        new DeterministicCapabilityInterpreter(
                new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()), null, Feature154RoutingScope.V2)
            .Interpret(message);

    [Theory]
    [InlineData("ترازنامه رمپنا را تفسیر کن", "ترازنامه رمپنا را تحلیل کن")]
    [InlineData("صورت سود و زیان رمپنا را تفسیر کن", "صورت سود و زیان رمپنا را تحلیل کن")]
    [InlineData("روند فروش ماهانه رمپنا را تفسیر کن", "روند فروش ماهانه رمپنا را تحلیل کن")]
    [InlineData("تفسیر ترازنامه رمپنا", "تحلیل ترازنامه رمپنا")]
    public void InterpretWording_RoutesLikeAnalysisWording(string interpret, string analysis)
    {
        var typed = Interpret(interpret);
        var expected = Interpret(analysis);

        Assert.Equal(
            expected.CapabilityCandidates.Select(candidate => candidate.CapabilityCode),
            typed.CapabilityCandidates.Select(candidate => candidate.CapabilityCode));
        Assert.Equal(
            expected.EntityMentions.Select(mention => mention.Text),
            typed.EntityMentions.Select(mention => mention.Text));
        Assert.DoesNotContain(typed.EntityMentions, mention => mention.Text.Contains("تفسیر", StringComparison.Ordinal));
        Assert.Contains(typed.EntityMentions, mention => mention.Text == "رمپنا");
    }

    [Theory]
    [InlineData("ترازنامه رمپنا را تفسیر کن")]
    [InlineData("تفسیر ترازنامه رمپنا")]
    public void BalanceSheetInterpretWording_IsNotTheReportTable(string message)
    {
        Assert.False(FinancialStatementTableIntentRules.LooksLikeBalanceSheetReportQuery(message));
        Assert.DoesNotContain(Interpret(message).Evidence, item => item.Value == "balance-sheet-report");
    }

    [Fact]
    public void BalanceSheetReport_WithoutInterpretWording_IsUnchanged()
    {
        Assert.True(FinancialStatementTableIntentRules.LooksLikeBalanceSheetReportQuery("ترازنامه رمپنا"));
        Assert.Equal("رمپنا", FinancialStatementTableIntentRules.BuildV2Query("ترازنامه رمپنا").CompanyQuery);
    }

    [Fact]
    public void InterpretSuggestionMessages_AreAllCovered()
    {
        foreach (var family in new[] { ReportFamily.QuarterlyIncomeStatement, ReportFamily.BalanceSheet, ReportFamily.MonthlySales })
        {
            var message = ReportInterpretationFollowUp.Message(family, "رمپنا");
            Assert.DoesNotContain(Interpret(message).EntityMentions, mention => mention.Text.Contains("تفسیر", StringComparison.Ordinal));
        }
    }
}
