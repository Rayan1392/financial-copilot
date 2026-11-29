namespace FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;

/// <summary>
/// Trading status of an instrument on the exchange (Feature 169). Only <see cref="Allowed"/> means
/// orders can trade; the others are the exchange's reserved («محفوظ»), suspended («متوقف») and blocked
/// («مسدود») states of an allowed or a prohibited («ممنوع») instrument.
/// </summary>
public enum InstrumentTradingStatus
{
    Unknown,
    Allowed,
    AllowedReserved,
    AllowedSuspended,
    AllowedBlocked,
    Prohibited,
    ProhibitedReserved,
    ProhibitedSuspended,
    ProhibitedBlocked
}

/// <summary>Translates the TSETMC state code (CEtaval) into the local status.</summary>
public static class InstrumentTradingStatusCodes
{
    public const int MaximumCodeLength = 8;

    public static InstrumentTradingStatus FromTsetmcCode(string? code) =>
        code?.Trim().ToUpperInvariant() switch
        {
            "A" => InstrumentTradingStatus.Allowed,
            "AR" => InstrumentTradingStatus.AllowedReserved,
            "AS" => InstrumentTradingStatus.AllowedSuspended,
            "AG" => InstrumentTradingStatus.AllowedBlocked,
            "I" => InstrumentTradingStatus.Prohibited,
            "IR" => InstrumentTradingStatus.ProhibitedReserved,
            "IS" => InstrumentTradingStatus.ProhibitedSuspended,
            "IG" => InstrumentTradingStatus.ProhibitedBlocked,
            _ => InstrumentTradingStatus.Unknown
        };

    public static bool IsTradable(this InstrumentTradingStatus status) => status == InstrumentTradingStatus.Allowed;
}

/// <summary>
/// The exchange's allowed price range for one day. Valid only when both limits are positive and the upper
/// limit is not below the lower one.
/// </summary>
public sealed record DailyPriceBand(decimal LowerLimit, decimal UpperLimit)
{
    public static DailyPriceBand? TryCreate(decimal? lowerLimit, decimal? upperLimit) =>
        lowerLimit is > 0 && upperLimit is > 0 && upperLimit >= lowerLimit
            ? new DailyPriceBand(lowerLimit.Value, upperLimit.Value)
            : null;
}
