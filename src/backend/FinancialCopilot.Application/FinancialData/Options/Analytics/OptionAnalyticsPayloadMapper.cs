using System.Text;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>Snake_case codes of the Domain enums in the payload; the clients map them to Persian text.</summary>
public static class OptionAnalyticsCodes
{
    public static string Of<TEnum>(TEnum value) where TEnum : struct, Enum => SnakeCase(value.ToString());

    public static string SnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (char.IsUpper(character) && index > 0) builder.Append('_');
            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }
}

/// <summary>
/// Decimals of every figure, applied once at the payload boundary (Feature 170 non-functional requirement).
/// Prices are rial; ratios, volatilities and rates are fractions (0.25 = 25%).
/// </summary>
public static class OptionAnalyticsRounding
{
    public const int Price = 2;
    public const int Ratio = 4;
    public const int Volatility = 4;
    public const int Leverage = 2;
    public const int DeltaPerShare = 4;
    public const int GammaPerShare = 8;
    public const int GreekPerShare = 4;
    public const int DeltaPerContract = 2;
    public const int GammaPerContract = 6;
    public const int GreekPerContract = 0;
    public const int PositionValue = 0;
}

/// <summary>Maps the Domain figures of one contract to the versioned payload.</summary>
internal static class OptionAnalyticsPayloadMapper
{
    public const string ModelName = "black_scholes_merton_q0";
    public const int ModelVersion = 1;

    public static OptionContractAnalysis Contract(
        OptionMarketContract contract,
        OptionAnalyticsContext context,
        OptionPriceBasis basis,
        ContractAnalytics result,
        IReadOnlyList<OptionDataQualityFlag> flags)
    {
        var greeks = result.Greeks.PerShare is { } perShare && result.Greeks.Volatility is { } sigma && result.Greeks.Source is { } source
            ? new OptionGreeksView(
                PerShare(perShare),
                Scaled(result.GreeksPerContract(contract.ContractSize)!),
                Scaled(result.GreeksOfPosition(contract.ContractSize)!),
                Round(sigma, OptionAnalyticsRounding.Volatility),
                OptionAnalyticsCodes.Of(source))
            : null;

        return new OptionContractAnalysis(
            contract.Symbol,
            context.UnderlyingSymbol,
            contract.Side,
            contract.StrikePrice,
            contract.ExpiryDate,
            result.DaysToExpiry,
            contract.ContractSize,
            context.UnderlyingPrice,
            context.TradingDate,
            context.ObservedAt,
            new OptionPriceBasisView(
                OptionAnalyticsCodes.Of(basis.Kind),
                basis.Price,
                OptionAnalyticsCodes.Of(basis.Book),
                basis.Bid,
                basis.Ask,
                basis.RelativeSpread is { } spread ? Math.Round(spread, OptionAnalyticsRounding.Ratio) : null,
                basis.TradedOnTradingDate),
            Figure(result.TheoreticalValue, OptionAnalyticsRounding.Price),
            Figure(result.DifferenceFromMarket, OptionAnalyticsRounding.Ratio),
            Implied(result.ImpliedAtBasis),
            Implied(result.ImpliedAtBid),
            Implied(result.ImpliedAtAsk),
            greeks,
            greeks is null ? OptionAnalyticsCodes.Of(result.Greeks.Gap) : null,
            Round(result.IntrinsicValue, OptionAnalyticsRounding.Price),
            Figure(result.TimeValueAtMarket, OptionAnalyticsRounding.Price),
            Figure(result.TimeValueAtTheoretical, OptionAnalyticsRounding.Price),
            result.PriceSource is { } priceSource ? OptionAnalyticsCodes.Of(priceSource) : null,
            Figure(result.BreakEven, OptionAnalyticsRounding.Price),
            Figure(result.BreakEvenDistance, OptionAnalyticsRounding.Ratio),
            Figure(result.SimpleLeverage, OptionAnalyticsRounding.Leverage),
            Figure(result.EffectiveLeverage, OptionAnalyticsRounding.Leverage),
            Round(result.MoneynessRatio, OptionAnalyticsRounding.Ratio),
            OptionAnalyticsCodes.Of(result.Moneyness),
            result.Quantity,
            Figure(result.PositionValue, OptionAnalyticsRounding.PositionValue),
            HistoricalVolatility(context),
            flags.Select(OptionAnalyticsCodes.Of).ToArray(),
            Inputs(context, result.ModelVolatility));
    }

    public static IReadOnlyList<OptionHistoricalVolatilityView> HistoricalVolatility(OptionAnalyticsContext context) =>
        context.HistoricalVolatility
            .Select(estimate =>
            {
                var quality = context.WindowQuality.FirstOrDefault(item => item.WindowReturns == estimate.WindowReturns);
                return new OptionHistoricalVolatilityView(
                    estimate.WindowReturns,
                    estimate.AnnualizedVolatility is { } volatility ? Round(volatility, OptionAnalyticsRounding.Volatility) : null,
                    estimate.ReturnsUsed,
                    estimate.Flag == HistoricalVolatilityFlag.None ? null : OptionAnalyticsCodes.Of(estimate.Flag),
                    quality?.LimitHitShare is { } share ? Math.Round(share, OptionAnalyticsRounding.Ratio) : null,
                    quality?.DaysWithBand ?? 0,
                    quality?.LimitHitAboveThreshold ?? false,
                    quality?.AdjustmentDays ?? 0,
                    quality?.HasProvisionalAdjustment ?? false);
            })
            .ToArray();

    public static OptionAnalyticsInputs Inputs(OptionAnalyticsContext context, ModelVolatility? modelVolatility)
    {
        var model = modelVolatility ?? ContractAnalyticsCalculator.ChooseModelVolatility(context.HistoricalVolatility);
        return new OptionAnalyticsInputs(
            context.RiskFreeAnnualRate,
            context.RiskFreeEffectiveFrom,
            model?.WindowReturns,
            model is null ? null : Round(model.Volatility, OptionAnalyticsRounding.Volatility),
            ModelName,
            ModelVersion,
            context.Fees,
            context.UnderlyingClass,
            context.OrderBookObservedAt);
    }

    /// <summary>Feature 172: rank and percentile rounded to four decimals; a missing one carries its reason code.</summary>
    public static OptionImpliedVolatilityHistoryView VolatilityHistory(OptionSide side, ImpliedVolatilityHistorySummary summary) => new(
        side,
        summary.Latest?.ImpliedVolatility,
        summary.Latest?.TradingDate,
        summary.Latest?.ContractSymbol,
        summary.Minimum,
        summary.Maximum,
        summary.Rank is { } rank
            ? new OptionFigure(Math.Round(rank, OptionAnalyticsRounding.Ratio, MidpointRounding.AwayFromZero))
            : new OptionFigure(null, OptionAnalyticsCodes.Of(summary.RankGap)),
        summary.Percentile is { } percentile
            ? new OptionFigure(Math.Round(percentile, OptionAnalyticsRounding.Ratio, MidpointRounding.AwayFromZero))
            : new OptionFigure(null, OptionAnalyticsCodes.Of(summary.PercentileGap)),
        summary.Observations,
        ImpliedVolatilityHistory.MinimumObservations,
        ImpliedVolatilityHistory.WindowTradingDays,
        summary.WindowFrom,
        summary.WindowTo,
        summary.BackfilledObservations,
        summary.BackfilledThrough);

    public static OptionFigure Implied(ImpliedVolatilityFigure figure) =>
        figure.Value is { } value
            ? new OptionFigure(Round(value, OptionAnalyticsRounding.Volatility))
            : new OptionFigure(
                null,
                OptionAnalyticsCodes.Of(figure.Gap),
                figure.SolverFailure == ImpliedVolatilityFailure.None ? null : OptionAnalyticsCodes.Of(figure.SolverFailure));

    private static OptionFigure Figure(AnalyticsFigure figure, int decimals) =>
        figure.Value is { } value
            ? new OptionFigure(Round(value, decimals))
            : new OptionFigure(null, OptionAnalyticsCodes.Of(figure.Gap));

    private static OptionGreeksValues PerShare(OptionGreeks greeks) => new(
        Round(greeks.Delta, OptionAnalyticsRounding.DeltaPerShare),
        Round(greeks.Gamma, OptionAnalyticsRounding.GammaPerShare),
        Round(greeks.ThetaPerCalendarDay, OptionAnalyticsRounding.GreekPerShare),
        Round(greeks.VegaPerVolatilityPoint, OptionAnalyticsRounding.GreekPerShare),
        Round(greeks.RhoPerPercentagePoint, OptionAnalyticsRounding.GreekPerShare));

    private static OptionGreeksValues Scaled(OptionGreeks greeks) => new(
        Round(greeks.Delta, OptionAnalyticsRounding.DeltaPerContract),
        Round(greeks.Gamma, OptionAnalyticsRounding.GammaPerContract),
        Round(greeks.ThetaPerCalendarDay, OptionAnalyticsRounding.GreekPerContract),
        Round(greeks.VegaPerVolatilityPoint, OptionAnalyticsRounding.GreekPerContract),
        Round(greeks.RhoPerPercentagePoint, OptionAnalyticsRounding.GreekPerContract));

    // Kernel figures are finite by construction; a non-finite value would be a kernel bug, so fail loudly.
    private static decimal Round(double value, int decimals) =>
        double.IsFinite(value)
            ? Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero)
            : throw new InvalidOperationException("A non-finite option figure reached the payload.");
}
