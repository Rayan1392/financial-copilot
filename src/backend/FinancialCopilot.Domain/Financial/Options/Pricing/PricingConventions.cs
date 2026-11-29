namespace FinancialCopilot.Domain.Financial.Options.Pricing;

/// <summary>
/// Call or put, as the pricing kernel sees a contract. The Application layer's <c>OptionSide</c>
/// (Feature 167) maps onto this at the boundary because the Domain cannot reference the Application.
/// </summary>
public enum OptionRight
{
    /// <summary>اختیار خرید: the right to buy the underlying at the strike price.</summary>
    Call,

    /// <summary>اختیار فروش: the right to sell the underlying at the strike price.</summary>
    Put
}

/// <summary>
/// Unit conventions of the pricing kernel (design 169, section 5): time to expiry in calendar days ÷ 365,
/// continuously compounded rates, and volatility annualised over 240 trading days.
/// </summary>
public static class PricingConventions
{
    public const double CalendarDaysPerYear = 365.0;

    /// <summary>Tehran Stock Exchange trading days per year used to annualise daily volatility (OQ-178).</summary>
    public const int TradingDaysPerYear = 240;

    /// <summary>Years to expiry from a whole number of calendar days.</summary>
    public static double YearsFromCalendarDays(int calendarDays) => calendarDays / CalendarDaysPerYear;

    /// <summary>Continuously compounded rate equivalent to an annual effective rate: ln(1 + rate).</summary>
    public static double ContinuousRateFromAnnualEffective(double annualEffectiveRate) => Math.Log(1 + annualEffectiveRate);
}
