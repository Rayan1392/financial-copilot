using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>
/// One row of IME «آمار معاملات فیزیکی» (<c>GetAmareMoamelatList</c>), the 34 source fields exactly as received
/// (Feature 140 <c>source-fields.json</c>). Property names follow the source; nothing here is derived.
/// </summary>
public sealed record ImeTradeObservation
{
    public string? GoodsName { get; init; }
    public string? Symbol { get; init; }
    public string? ProducerName { get; init; }
    public string? ContractType { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? Price { get; init; }
    public decimal? MaxPrice { get; init; }
    public decimal? Arze { get; init; }
    public decimal? ArzeBasePrice { get; init; }
    public decimal? ArzeMinPrice { get; init; }
    public decimal? Taghaza { get; init; }
    public decimal? TaghazaVoroudi { get; init; }
    public decimal? TaghazaMaxPrice { get; init; }
    public decimal? Quantity { get; init; }
    public decimal? TotalPrice { get; init; }
    public string? Date { get; init; }
    public string? DeliveryDate { get; init; }
    public string? Warehouse { get; init; }
    public string? ArzehKonandeh { get; init; }
    public string? SettlementDate { get; init; }
    public string? Category { get; init; }
    public long? XTalarReportPk { get; init; }
    public string? BArzehRadifTarSarresid { get; init; }
    public string? CBrokerSpcName { get; init; }
    public string? ModeDescription { get; init; }
    public string? MethodDescription { get; init; }
    public decimal? MinPrice1 { get; init; }
    public decimal? Price1 { get; init; }
    public string? Currency { get; init; }
    public string? Unit { get; init; }
    public string? ArzehPk { get; init; }
    public string? Talar { get; init; }
    public string? PacketName { get; init; }
    public string? Tasvieh { get; init; }

    /// <summary>Export statistics only: the source's row id (<c>ID</c>).</summary>
    public long? SourceId { get; init; }

    /// <summary>Export statistics only: the day's settlement rate in rial per currency unit (<c>NerkhArz</c>).</summary>
    public decimal? ExchangeRate { get; init; }
}

/// <summary>An inclusive range of market dates asked from IME.</summary>
public sealed record ImeDateRange
{
    public ImeDateRange(DateOnly from, DateOnly to)
    {
        if (to < from) throw new ArgumentException("The range ends before it starts.", nameof(to));
        From = from;
        To = to;
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public int Days => To.DayNumber - From.DayNumber + 1;
    public bool Contains(DateOnly date) => date >= From && date <= To;
}

/// <summary>What one call to IME returned. <see cref="Rows"/> is null when the call or the parse failed.</summary>
public sealed record ImeFetchResult(
    bool Succeeded,
    int Attempts,
    int? HttpStatus,
    TimeSpan Duration,
    byte[]? RawBody,
    IReadOnlyList<ImeTradeObservation>? Rows,
    string? Error);

/// <summary>Port to the IME trade statistics (physical and export).</summary>
public interface IImeTradeSource
{
    /// <summary>Reads every trade row of the range in one call. Never throws for provider failures; see <see cref="ImeFetchResult"/>.</summary>
    Task<ImeFetchResult> FetchAsync(ImeMarket market, ImeDateRange range, CancellationToken cancellationToken);
}

/// <summary>Why an import was made.</summary>
public enum ImeImportKind
{
    ScheduledAfternoon,
    ScheduledMorning,
    Admin,
    Backfill
}

public enum ImeImportStatus
{
    Running,
    Succeeded,
    Failed
}

/// <summary>A validated row ready to store, with its derived identity and linkage.</summary>
public sealed record ImeTradeToStore(
    ImeMarket Market,
    ImeTradeObservation Source,
    DateOnly TradeDate,
    string Fingerprint,
    ImeProducerCode? ProducerCode,
    Guid? ProducerId,
    Guid? ResolvedCompanyId,
    bool PriceTotalMismatch,
    decimal? ValueThousandRial);

/// <summary>Counters of a finished import, as stored on its request row and shown to administrators.</summary>
public sealed record ImeImportCounts(
    int RowsReceived,
    int RowsRejected,
    int RowsInserted,
    int RowsExisting,
    int MappedRows,
    int UnmappedRows,
    int ConflictRows,
    int MismatchRows,
    int NewProducers,
    int NewConflicts,
    IReadOnlyList<string>? NewConflictCodes = null);

public sealed record ImeImportResult(
    Guid RequestId,
    ImeMarket Market,
    ImeImportKind Kind,
    ImeDateRange Range,
    ImeImportStatus Status,
    ImeImportCounts Counts,
    string? Error)
{
    /// <summary>Set when the trades were stored but the monthly aggregate could not be refreshed.</summary>
    public string? ProjectionError { get; init; }
}

/// <summary>Persistence of import requests and trade rows.</summary>
public interface IImeTradeStore
{
    Task<Guid> BeginRequestAsync(ImeMarket market, ImeImportKind kind, ImeDateRange range, string requestedBy, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Fingerprints already stored for trades dated inside the range.</summary>
    Task<IReadOnlySet<string>> ExistingFingerprintsAsync(ImeDateRange range, CancellationToken cancellationToken);

    /// <summary>
    /// Saves new trades and the touched producers in one transaction; rows whose fingerprint already exists are
    /// skipped. Returns the number inserted.
    /// </summary>
    Task<int> SaveAsync(Guid requestId, IReadOnlyList<ImeTradeToStore> trades, IReadOnlyList<ImeProducer> producers, DateTimeOffset at, CancellationToken cancellationToken);

    Task CompleteRequestAsync(
        Guid requestId, ImeFetchResult fetch, ImeImportStatus status, ImeImportCounts counts, string? error, DateTimeOffset at,
        CancellationToken cancellationToken);

    /// <summary>Requests of a market and kind started on a Tehran market date (schedule bookkeeping).</summary>
    Task<IReadOnlyList<(ImeImportStatus Status, DateTimeOffset StartedAt)>> RequestsOfDayAsync(
        ImeMarket market, ImeImportKind kind, DateOnly tehranDate, CancellationToken cancellationToken);

    /// <summary>Drops raw bodies of successful requests finished before <paramref name="before"/>. Returns how many.</summary>
    Task<int> PurgeRawBodiesAsync(DateTimeOffset before, int batchSize, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Sets the company of every stored trade of a producer (re-resolution). Returns rows changed.</summary>
    Task<int> ReResolveAsync(Guid producerId, Guid? companyId, DateTimeOffset at, CancellationToken cancellationToken);
}

/// <summary>Aggregate repository of <see cref="ImeProducer"/>.</summary>
public interface IImeProducerRepository
{
    Task<IReadOnlyDictionary<string, ImeProducer>> GetByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<ImeProducer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Saves one producer (registry, names, mappings, new reviews).</summary>
    Task SaveAsync(ImeProducer producer, DateTimeOffset at, CancellationToken cancellationToken);
}
