namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

/// <summary>
/// Price-adjustment history of the TSETMC TsePublicV2 web service (Feature 169). The response is the
/// whole history of one flow (about 9k rows for flow 1), read as a stream.
/// </summary>
public interface ITsetmcAdjPriceWebServiceClient
{
    /// <summary>
    /// Calls AdjPrice(UserName, Password, Flow). Flow numbers of this method: 1 TSE, 2 IFB,
    /// 3 futures, 4 IFB base market.
    /// </summary>
    Task<IReadOnlyList<TsetmcAdjPriceRecord>> GetAdjPriceAsync(byte flow, CancellationToken cancellationToken);
}

/// <summary>
/// Row of TSETMC AdjPrice(flow). <see cref="Date"/> is null when DEven is missing or not a valid
/// yyyyMMdd date; such a row is counted as malformed by the sync and never stored.
/// </summary>
public sealed record TsetmcAdjPriceRecord(
    long InsCode,                 // InsCode
    DateOnly? Date,               // DEven (yyyyMMdd, Gregorian, no time)
    decimal AdjustedPrice,        // PClosing
    decimal UnadjustedPrice);     // PClosingNoAdj
