using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>A company's IME products, for the price follow-ups: the display symbol and the product labels by value.</summary>
public sealed record ImeFollowUpProducts(string Symbol, IReadOnlyList<string> Labels);

/// <summary>The company's products sold on IME in the default window (last 12 months), largest value first.</summary>
public interface IImeFollowUpProductSource
{
    Task<ImeFollowUpProducts?> FindAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>Reads the product list through the Feature 208 use case (no product asked → list only).</summary>
public sealed class ImeFollowUpProductSource(GetImeProductPriceTrendUseCase trend) : IImeFollowUpProductSource
{
    public async Task<ImeFollowUpProducts?> FindAsync(string symbol, CancellationToken cancellationToken)
    {
        var result = await trend.ExecuteAsync(new ImeProductPriceRequest(null, symbol, null), cancellationToken);
        if (result.Status != ImeProductPriceStatus.Ok || result.Company is not { } company) return null;
        // Only products that were sold: a product only offered has no price to show.
        var labels = result.Products
            .Where(product => product.ValueThousandRial > 0m && !string.IsNullOrWhiteSpace(product.Label))
            .Select(product => product.Label.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return labels.Length == 0 ? null : new ImeFollowUpProducts(company.CompanySymbol ?? symbol, labels);
    }
}

/// <summary>
/// Feature 208 change «ime-price-follow-ups» (owner, 2026-12-15): under the monthly sales chart, the product revenue mix,
/// the production and sales chart and a Codal product trend, one «روند قیمت {محصول} {نماد} در بورس کالا» per product the
/// company sold on IME (from IME trades, not from the Codal product list), after the answer's own suggestions: at most
/// <see cref="MaximumActions"/>, and <see cref="FollowUpSuggestionPipeline.MaximumPresentedActionsWithImePrices"/> in all.
/// They are kept apart from the Codal «روند فروش {محصول}» suggestions. Only while the price answer is on; a failed read
/// loses the buttons, never the answer.
/// </summary>
public sealed class ImeProductPriceFollowUps(
    IChatCapabilityAvailability availability,
    IConversationalCapabilityRegistry registry,
    IImeFollowUpProductSource source)
{
    public const int MaximumActions = 4;
    public const string RelevanceReason = "ime_product_price_follow_up";

    public static string Message(string product, string symbol) => $"روند قیمت {product} {symbol} در بورس کالا";

    public static bool Applies(FollowUpSuggestionContext context) =>
        context.IsAnsweredOrPartial &&
        context.Intent is DetectedIntent.MonthlyActivityTrend or DetectedIntent.ProductRevenueMix
            or DetectedIntent.ProductionSalesTrend or DetectedIntent.MonthlyProductTrend;

    public async Task<IReadOnlyList<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken)
    {
        if (!Applies(context) || Symbol(context) is not { } symbol ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.ImeProductPrice, ImeProductPriceCapability.Code).IsAvailable)
            return [];

        ImeFollowUpProducts? products;
        try
        {
            products = await source.FindAsync(symbol, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return [];
        }

        if (products is null || string.IsNullOrWhiteSpace(products.Symbol)) return [];
        var display = products.Symbol.Trim();
        return Ordered(products.Labels, context.MonthlyProductTrend?.ProductTitle)
            .Select(label => (Label: label, Text: Message(label, display)))
            .Where(item => RoutesBack(item.Text, item.Label, display))
            .Take(MaximumActions)
            .Select(item => RelatedFollowUpActionFactory.Build(ImeProductPriceCapability.Code, registry.Version, item.Text, display, RelevanceReason))
            .ToArray();
    }

    /// <summary>A Codal product trend puts the IME product of the same name first.</summary>
    private static IEnumerable<string> Ordered(IReadOnlyList<string> labels, string? codalProduct)
    {
        if (string.IsNullOrWhiteSpace(codalProduct)) return labels;
        var same = ImeGoodsNameRules.Match(codalProduct, labels);
        return same.Count == 0 ? labels : same.Concat(labels.Except(same, StringComparer.Ordinal));
    }

    /// <summary>The text must reach the price answer with this share and this product, as a typed question would.</summary>
    private static bool RoutesBack(string text, string label, string symbol)
    {
        if (ImeProductPriceIntentRules.TryMatch(text) is not { ListOnly: false } match) return false;
        var first = ImeProductPriceIntentRules.Splits(match.Words).FirstOrDefault();
        return RelatedFollowUpActionFactory.Canonical(first.Company) == RelatedFollowUpActionFactory.Canonical(symbol) &&
               RelatedFollowUpActionFactory.Canonical(first.Product) == RelatedFollowUpActionFactory.Canonical(label);
    }

    private static string? Symbol(FollowUpSuggestionContext context)
    {
        var symbol = (context.MonthlyActivityTrend?.CompanySymbol ??
                      context.ProductRevenueMix?.CompanySymbol ??
                      context.ProductionSalesTrend?.CompanySymbol ??
                      context.MonthlyProductTrend?.CompanySymbol ??
                      context.Request.SemanticFrame?.Value(QuerySlotType.CompanyOrSymbol))?.Trim();
        return string.IsNullOrEmpty(symbol) || symbol.Length > 120 ? null : symbol;
    }
}
