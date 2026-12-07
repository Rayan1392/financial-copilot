using FinancialCopilot.API.Contracts;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 188 B.8: maps the hedge-plan body to the use-case query. A failure is a field code only (for example
/// <c>holding.required</c>), never a value from the request.
/// </summary>
internal static class OptionHedgeHttpMapping
{
    public static string? TryMap(string underlying, OptionHedgeHttpRequest? request, out OptionHedgeQuery? query)
    {
        query = null;
        if (string.IsNullOrWhiteSpace(underlying) || underlying.Length > 32)
            return "underlying.invalid";
        if (request?.Holding is not { } holding)
            return "holding.required";
        if ((holding.Shares is null) == (holding.AmountRial is null))
            return "holding.shares_or_amount";
        if (holding.Shares is < 0 || holding.AmountRial is <= 0)
            return "holding.out_of_range";

        OptionHedgeAmountReading? reading = null;
        if (holding.AmountRial is not null)
        {
            switch (holding.Reading?.Trim().ToLowerInvariant())
            {
                case "marketvalue" or "market_value": reading = OptionHedgeAmountReading.MarketValue; break;
                case "acquisitioncost" or "acquisition_cost": reading = OptionHedgeAmountReading.AcquisitionCost; break;
                default: return "holding.reading_required";
            }
        }

        if (request.EntryPriceRial is <= 0)
            return "entryPriceRial.out_of_range";
        if (request.BudgetRial is < 0)
            return "budgetRial.out_of_range";

        OptionHedgeLossLimitInput? maxLoss = null;
        if (request.MaxLoss is { } loss)
        {
            if ((loss.Percent is null) == (loss.AmountRial is null))
                return "maxLoss.percent_or_amount";
            if (loss.Percent is < 0 or > 100 || (loss.Percent is { } p && p * 100 != decimal.Truncate(p * 100)) || loss.AmountRial is < 0)
                return "maxLoss.out_of_range";
            HedgeBaseline baseline;
            switch (loss.Baseline?.Trim().ToLowerInvariant())
            {
                case "current" or null: baseline = HedgeBaseline.Current; break;
                case "entry": baseline = HedgeBaseline.Entry; break;
                default: return "maxLoss.baseline";
            }

            if (baseline == HedgeBaseline.Entry && request.EntryPriceRial is null)
                return "maxLoss.entry_price_required";
            maxLoss = new OptionHedgeLossLimitInput(loss.Percent, loss.AmountRial, baseline);
        }

        if (request.Expiries is { Count: > 24 })
            return "expiries.too_many";

        query = new OptionHedgeQuery(
            underlying.Trim(),
            new OptionHedgeHolding(holding.Shares, holding.AmountRial, reading),
            request.EntryPriceRial,
            request.BudgetRial,
            maxLoss,
            request.Expiries);
        return null;
    }
}
