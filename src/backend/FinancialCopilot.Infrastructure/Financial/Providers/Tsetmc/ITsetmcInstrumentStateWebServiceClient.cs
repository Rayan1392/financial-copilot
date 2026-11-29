namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

/// <summary>
/// Daily price band and trading status of the TSETMC TsePublicV2 web service (Feature 169).
/// The service description lists both methods with a Flow parameter; it does not list their result
/// columns, so the mappers read the column names TSETMC documents and the sync counts rows that lack
/// them as malformed (verified on production at checkpoint 1.7).
/// </summary>
public interface ITsetmcInstrumentStateWebServiceClient
{
    /// <summary>Calls StaticThresholds(UserName, Password, Flow): the allowed price range per instrument.</summary>
    Task<IReadOnlyList<TsetmcPriceBandRecord>> GetPriceBandsAsync(byte flow, CancellationToken cancellationToken);

    /// <summary>Calls InstrumentsState(UserName, Password, Flow): the trading status per instrument.</summary>
    Task<IReadOnlyList<TsetmcInstrumentStateRecord>> GetInstrumentStatesAsync(byte flow, CancellationToken cancellationToken);
}

/// <summary>Row of StaticThresholds. Null values mean the column was missing or unreadable.</summary>
public sealed record TsetmcPriceBandRecord(
    long InsCode,                 // InsCode
    DateOnly? Date,               // DEven
    TimeOnly? Time,               // HEven
    decimal? UpperLimit,          // PSGelStaMax
    decimal? LowerLimit);         // PSGelStaMin

/// <summary>Row of InstrumentsState. <see cref="StateCode"/> is the provider's code (CEtaval), e.g. A, AS, I.</summary>
public sealed record TsetmcInstrumentStateRecord(
    long InsCode,                 // InsCode
    DateOnly? Date,               // DEven (date of the last state change)
    TimeOnly? Time,               // HEven
    string StateCode);            // CEtaval
