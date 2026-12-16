namespace FinancialCopilot.Domain.Financial.MarketCalendar;

/// <summary>Where the Tehran exchanges are in their day, by the clock alone.</summary>
public enum MarketSessionPhase
{
    /// <summary>A trading day before the open.</summary>
    PreOpen,

    /// <summary>Continuous trading, open to close included.</summary>
    Open,

    /// <summary>After the close, while closing prices and settlement data still arrive (to 17:00, Wednesday 20:00).</summary>
    AfterClose,

    /// <summary>A trading day after the settlement cutoff.</summary>
    Closed,

    /// <summary>Thursday or Friday. Official holidays are not known from the clock (OQ-217).</summary>
    Holiday
}

/// <summary>
/// Feature 213: the one owner of the market phase by Tehran wall-clock time, shared by the market summary badge and
/// Market Pulse. Pure: the caller gives the moment. A weekday holiday cannot be seen here; callers that have quotes
/// downgrade an Open day without any quote of that day (see <see cref="WithoutTradesToday"/>).
/// </summary>
public static class TehranMarketSession
{
    private static readonly TimeOnly SettlementCutoff = new(17, 0);
    private static readonly TimeOnly WednesdaySettlementCutoff = new(20, 0);

    public static MarketSessionPhase PhaseAt(DateTimeOffset moment)
    {
        var date = TehranMarketHours.TehranDate(moment);
        if (!TehranMarketHours.IsTradingDay(date)) return MarketSessionPhase.Holiday;

        var time = TehranMarketHours.TehranTime(moment);
        var hours = TehranMarketHours.On(date);
        if (time < hours.Open) return MarketSessionPhase.PreOpen;
        if (time <= hours.Close) return MarketSessionPhase.Open;

        var cutoff = date.DayOfWeek == DayOfWeek.Wednesday ? WednesdaySettlementCutoff : SettlementCutoff;
        return time < cutoff ? MarketSessionPhase.AfterClose : MarketSessionPhase.Closed;
    }

    /// <summary>
    /// The phase of a trading day that has produced no trade yet. Once the market should be open, a day without any
    /// trade is a holiday the clock could not know; before the open nothing is expected yet.
    /// </summary>
    public static MarketSessionPhase WithoutTradesToday(MarketSessionPhase phase) =>
        phase is MarketSessionPhase.Open or MarketSessionPhase.AfterClose or MarketSessionPhase.Closed
            ? MarketSessionPhase.Holiday
            : phase;
}
