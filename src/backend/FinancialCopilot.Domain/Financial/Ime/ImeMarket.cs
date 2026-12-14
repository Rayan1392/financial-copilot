namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>
/// The IME statistics a trade comes from. <see cref="Physical"/> is «آمار معاملات فیزیکی» (the domestic physical
/// floors); <see cref="Export"/> is «آمار معاملات صادراتی» (the export floor, priced in US dollars or in export rial).
/// </summary>
public enum ImeMarket
{
    Physical,
    Export
}

/// <summary>
/// The value of one IME trade in thousand rial, the unit every sum of Feature 205 uses. Physical rows report
/// <c>TotalPrice</c> in thousand rial already (price in rial per kilogram × tonnes). Export rows report it in the
/// trade's currency: export rial rows in rial, foreign-currency rows in that currency with the day's settlement rate
/// (<c>NerkhArz</c>, rial per unit) beside them.
/// </summary>
public static class ImeTradeValue
{
    /// <summary>Null when the value cannot be stated in rial (a foreign-currency row without a settlement rate).</summary>
    public static decimal? ThousandRial(ImeMarket market, string? currency, decimal? totalPrice, decimal? exchangeRate)
    {
        if (totalPrice is not { } total) return null;
        if (market == ImeMarket.Physical) return total;
        if (IsRial(currency)) return total / 1000m;
        return exchangeRate is > 0 ? total * exchangeRate.Value / 1000m : null;
    }

    /// <summary>
    /// What <c>TotalPrice</c> should be for <c>Price × Quantity</c>: equal for physical and foreign-currency rows,
    /// a thousand times larger for export rial rows (price per kilogram, total in rial).
    /// </summary>
    public static decimal ExpectedTotalFactor(ImeMarket market, string? currency) =>
        market == ImeMarket.Export && IsRial(currency) ? 1000m : 1m;

    public static bool IsRial(string? currency) =>
        currency is not null && currency.Contains("ریال", StringComparison.Ordinal);
}
