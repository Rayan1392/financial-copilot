namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Decides whether an incoming trade replaces the stored <see cref="LatestMarketQuoteRow"/> of an instrument. The one
/// owner of this rule for every sync service that writes the projection (BUG-082).
/// </summary>
/// <remarks>
/// The quote of the newest trading session wins. A quote of an older session never replaces a newer one, so a
/// late end-of-day batch or a backfill cannot push the projection back in time. Within one session an intraday quote
/// is not replaced by a daily one (the daily batch can arrive after the intraday snapshot), a daily quote is
/// replaced by an intraday one, and for two quotes of the same kind the newer observation wins.
/// </remarks>
public static class LatestMarketQuoteReplacement
{
    public const string Intraday = "Intraday";
    public const string Daily = "Daily";

    public static bool ShouldReplace(
        LatestMarketQuoteRow? stored,
        string incomingSourceKind,
        DateOnly incomingTradingDate,
        DateTimeOffset incomingAsOf)
    {
        if (stored is null) return true;
        if (incomingTradingDate != stored.TradingDate) return incomingTradingDate > stored.TradingDate;
        if (stored.SourceKind == Intraday && incomingSourceKind == Daily) return false;
        if (stored.SourceKind == Daily && incomingSourceKind == Intraday) return true;
        return incomingAsOf >= stored.AsOf;
    }
}
