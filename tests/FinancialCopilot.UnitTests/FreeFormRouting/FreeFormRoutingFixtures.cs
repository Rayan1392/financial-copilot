using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 189: one paraphrase and the gate-routed answer it should reach.</summary>
public sealed record FreeFormParaphrase(string Text, string Expected);

/// <summary>
/// Feature 189: the paraphrase set (<c>tests/fixtures/free-form-routing/paraphrases.json</c>) and the fixed rule of each
/// rewrite target. Shared by the unit tests and the opt-in live rewrite evaluation in the integration tests.
/// </summary>
public static class FreeFormParaphrases
{
    public static readonly IReadOnlyList<FundAliasEntry> Funds =
        [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "اهرم", "اهرم", ["اهرم", "اهرمی کاریزما"])];

    public static IReadOnlyList<FreeFormParaphrase> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FreeFormRouting", "paraphrases.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => new FreeFormParaphrase(item.GetProperty("text").GetString()!, item.GetProperty("expected").GetString()!))
            .ToArray();
    }

    /// <summary>Whether the capability's own fixed rule accepts the text (the gate tries these rules before the model).</summary>
    public static bool RulesAccept(string code, string text) => code switch
    {
        _ when code == SymbolSnapshotCapability.Code => SymbolSnapshotIntentRules.ExtractSingleWord(text) is not null,
        _ when code == ValuationGaugeCapability.Code => ValuationGaugeIntentRules.TryMatch(text) is not null,
        _ when code == OptionComparisonCapability.Code => OptionComparisonIntentRules.TryMatch(text) is not null,
        _ when code == OptionAnalyticsCapability.ContractAnalysisCode || code == OptionAnalyticsCapability.VolatilityCode =>
            OptionAnalyticsIntentRules.TryMatch(text) is { } analytics && OptionAnalyticsCapability.CodeFor(analytics.Kind) == code,
        _ when code == OptionAnalyticsCapability.ScenarioCode => OptionScenarioIntentRules.TryMatch(text) is not null,
        _ when code == OptionAnalyticsCapability.ScreenCode => OptionScreenIntentRules.TryMatch(text) is not null,
        _ when code == OptionAnalyticsCapability.UnderlyingsCode => OptionUnderlyingsIntentRules.TryMatch(text) is not null,
        _ when code == OptionAnalyticsCapability.HedgeCode => OptionHedgeIntentRules.TryMatch(text) is not null,
        _ when code == ProductionSalesTrendCapability.Code => ProductionSalesTrendIntentRules.TryMatch(text) is not null,
        _ when code == FundPortfolioCapability.Code => FundPortfolioIntentRules.TryMatch(text, Funds) is not null,
        _ when code == ShareholderHoldingsCapability.Code => ShareholderHoldingsIntentRules.TryMatch(text) is not null,
        _ when code == GreenValueFundBuyersCapability.Code || code == GreenValueMajorHolderBuyersCapability.Code =>
            GreenValueBuyersIntentRules.CapabilityOf(text) == code,
        _ when code == GreenValuationRankingCapability.Code => GreenValuationRankingIntentRules.TryMatch(text) is not null,
        _ when code == FundCategoryListCapability.Code => FundCategoryIntentRules.TryMatch(text, Funds) is not null,
        _ when code == ImeSalesPreviewCapability.Code => ImeSalesPreviewIntentRules.TryMatch(text) is not null,
        _ when code == ImeProductPriceCapability.Code => ImeProductPriceIntentRules.TryMatch(text) is not null,
        _ when code == TechnicalOverviewCapability.Code =>
            UnavailableTopicCatalog.Match(text)?.ReasonCode == UnavailableTopicCatalog.TechnicalAnalysisReasonCode,
        _ when code == TechnicalScreenCapability.Code => TechnicalScreenIntentRules.TryMatch(text) is not null,
        _ when code == TechnicalRadarCapability.Code => TechnicalRadarIntentRules.Matches(text),
        _ => throw new InvalidOperationException($"No fixed rule known for rewrite target '{code}'; add it here.")
    };
}
