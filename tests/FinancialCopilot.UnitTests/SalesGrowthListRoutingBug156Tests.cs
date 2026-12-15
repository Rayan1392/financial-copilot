using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-156: «سهم‌های با رشد فروش بالای ۳۰ درصد نسبت به ماه قبل» went to the product revenue mix because «سهم» (share,
/// as in «سهم‌ها») was read as «سهم فروش» (share of sales). A market list with a sales-growth shape is the scanner.
/// </summary>
public sealed class SalesGrowthListRoutingBug156Tests
{
    private static readonly ConversationalCapabilityRegistry Registry = new(InitialConversationalCapabilityCatalog.Create());

    private static string? Winner(string message) =>
        new DeterministicCapabilityInterpreter(
                Registry, null, Feature154RoutingScope.V2, new Feature161CashFlowRoutingScope(true, Feature154RoutingScope.V2))
            .Interpret(message).CapabilityCandidates.FirstOrDefault()?.CapabilityCode;

    [Theory]
    [InlineData("سهمهای با رشد فروش بالای 30 درصد نسبت به ماه قبل دوره جاری")]
    [InlineData("سهم‌هایی که رشد فروش بالای ۳۰ درصد نسبت به ماه قبل داشته‌اند")]
    [InlineData("سهمهای با رشد فروش بالای 30 درصد نسبت به سال قبل")]
    [InlineData("کدام سهم‌ها فروش این ماهشان نسبت به ماه قبل رشد داشته")]
    [InlineData("فهرست شرکت‌هایی که فروش ماهانه آنها نسبت به ماه مشابه سال قبل ۲ برابر شده")]
    public void SalesGrowthList_RoutesToTheScanner(string message) =>
        Assert.Equal("stock_screening", Winner(message));

    [Theory]
    [InlineData("ترکیب فروش محصولات فولاد")]
    [InlineData("سهم فروش محصولات کگل")]
    [InlineData("کگل بیشتر از چه محصولی درآمد دارد؟")]
    public void ProductRevenueMix_StaysTheRevenueMix(string message) =>
        Assert.Equal("product_revenue_mix", Winner(message));
}
