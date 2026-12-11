namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Tsetmc;

/// <summary>
/// Deterministic <c>DailyInstrumentTrades.ExternalTradeId</c> of a TSETMC daily row: one id per (InsCode, day), shared
/// by the live feed and the Feature 199 historical backfill so both find each other's rows.
/// </summary>
public static class TsetmcDailyTradeIds
{
    public static Guid For(long insCode, DateOnly date)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes[..8], insCode);
        BitConverter.TryWriteBytes(bytes[8..], (long)date.DayNumber);
        return new Guid(bytes);
    }
}
