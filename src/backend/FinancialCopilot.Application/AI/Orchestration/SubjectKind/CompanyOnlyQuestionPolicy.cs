using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// BUG-145 FR-2 / FR-8: questions that only make sense for a company (monthly sales, production and sales, statements,
/// valuation gauges, industry comparison) asked about a fund get one honest reply that points at the fund's monthly
/// portfolio, instead of «داده‌ای پیدا نشد». A fund is a symbol of the fund catalog chat already recognizes
/// (<see cref="IFundAliasCatalog"/>, funds with monthly portfolio reports). No provider call, zero-charge (NoData).
/// </summary>
public sealed class CompanyOnlyQuestionPolicy(IFundAliasCatalog funds)
{
    /// <summary>The execution routes answered only for companies; the one owner of this list.</summary>
    public static readonly IReadOnlySet<string> CompanyOnlyRoutes = new HashSet<string>(StringComparer.Ordinal)
    {
        CapabilityExecutionRoutes.MonthlyActivityTrend,
        CapabilityExecutionRoutes.MonthlyProductComparison,
        CapabilityExecutionRoutes.ProductRevenueMix,
        CapabilityExecutionRoutes.ProductSalesValue,
        CapabilityExecutionRoutes.ProductSalesTrend,
        CapabilityExecutionRoutes.ProductionSalesTrend,
        CapabilityExecutionRoutes.ImeSalesPreview,
        CapabilityExecutionRoutes.ImeProductPrice,
        CapabilityExecutionRoutes.FinancialStatementTable,
        CapabilityExecutionRoutes.FinancialStatementPeriodAnalysis,
        CapabilityExecutionRoutes.FinancialStatementValueSearch,
        CapabilityExecutionRoutes.PsGaugeVisualization,
        CapabilityExecutionRoutes.ValuationGauges,
        CapabilityExecutionRoutes.IndustryRelativeValuation
    };

    /// <summary>The NoData reply when the frame's one company is a fund and the route is company-only; otherwise null.</summary>
    public async Task<CapabilityExecutionResult?> CheckAsync(
        ValidatedQueryFrame frame, string executionRoute, CancellationToken cancellationToken)
    {
        if (!CompanyOnlyRoutes.Contains(executionRoute) ||
            frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity is not { } entity)
            return null;

        var symbol = SymbolCatalogSnapshot.NormalizeIdentity(entity.DisplaySymbol);
        if (symbol.Length == 0)
            return null;
        var catalog = await funds.GetAsync(cancellationToken);
        if (!catalog.Any(fund => fund.Symbol is { } fundSymbol && SymbolCatalogSnapshot.NormalizeIdentity(fundSymbol) == symbol))
            return null;

        return new CapabilityExecutionResult(
            frame.CapabilityCode,
            frame.RegistryVersion,
            CapabilityExecutionStatus.NoData,
            DialogueOutcomeReasonCodes.SubjectIsFund,
            FundReply(entity.DisplaySymbol, frame.Interpretation.ReplyLanguage,
                industry: executionRoute == CapabilityExecutionRoutes.IndustryRelativeValuation));
    }

    public static string FundReply(string symbol, string language, bool industry) =>
        language == "fa"
            ? (industry
                ? $"«{symbol}» صندوق سرمایه‌گذاری است؛ مقایسه با هم‌گروه‌ها با P/E، P/S و قیمت تعادلی برای شرکت‌ها انجام می‌شود."
                : $"«{symbol}» صندوق سرمایه‌گذاری است و این پرسش برای شرکت‌ها پاسخ داده می‌شود.") +
              $" برای صندوق می‌توانید پرتفوی ماهانه‌اش را ببینید: «پرتفوی {symbol}»."
            : (industry
                ? "This symbol is an investment fund; peer comparison by P/E, P/S and equilibrium price is made for companies."
                : "This symbol is an investment fund, and this question is answered for companies.") +
              " You can ask for the fund's monthly portfolio instead.";

    /// <summary>FR-8: a share whose peer comparison has no rows: P/E, P/S or the equilibrium price is missing.</summary>
    public static string ShareWithoutPeerComparison(string symbol, string language) =>
        language == "fa"
            ? $"برای «{symbol}» نسبت‌های P/E، P/S و قیمت تعادلی کامل نیست، پس مقایسه با هم‌گروه‌های صنعت ممکن نیست. گیج‌های ارزش‌گذاری «{symbol}» را می‌توانید جداگانه ببینید."
            : "P/E, P/S and the equilibrium price are not all available for this symbol, so it cannot be compared with its industry peers.";
}
