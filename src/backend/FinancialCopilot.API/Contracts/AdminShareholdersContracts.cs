using System.Text.Json.Serialization;

namespace FinancialCopilot.API.Contracts;

// TSETMC instrument codes have up to 17 digits, beyond the integers a JavaScript number holds exactly
// (2^53). They are written as JSON strings and read from a string or a number.

/// <summary>Feature 181: body of <c>POST /api/v1/admin/tsetmc/shareholders/sync</c>; no code = all symbols.</summary>
public sealed record AdminShareholderSyncRequest(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long? InstrumentCode = null);

public sealed record AdminShareholderRunResponse(
    Guid Id,
    string Trigger,
    string Scope,
    [property: JsonNumberHandling(JsonNumberHandling.WriteAsString)] long? InstrumentCode,
    DateTimeOffset? Slot,
    string RequestedBy,
    string Status,
    DateOnly? PublishedFor,
    DateOnly? AfterSession,
    int Planned,
    int Processed,
    int Changed,
    int Unchanged,
    int Empty,
    int Refused,
    int Failed,
    int RowsDropped,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? LastError);

public sealed record AdminShareholderStatusResponse(
    bool Enabled,
    bool ScheduleEnabled,
    IReadOnlyList<string> ScheduleTehran,
    DateTimeOffset? NextAttempt,
    DateOnly? LastPublishedFor,
    DateOnly? LastAfterSession,
    AdminShareholderRunResponse? ActiveRun,
    IReadOnlyList<AdminShareholderRunResponse> RecentRuns);

public sealed record AdminShareholderInstrumentResponse(
    [property: JsonNumberHandling(JsonNumberHandling.WriteAsString)] long InstrumentCode, string Symbol, string Name, string Isin);

public sealed record AdminShareholderHolderResponse(string Name, decimal Shares, decimal Percent);

/// <param name="Kind">Entered, Left, Increased, Decreased or Unchanged.</param>
public sealed record AdminShareholderChangeResponse(
    string Name,
    string Kind,
    decimal? PreviousShares,
    decimal? CurrentShares,
    decimal? PreviousPercent,
    decimal? CurrentPercent);

public sealed record AdminInstrumentShareholdersResponse(
    [property: JsonNumberHandling(JsonNumberHandling.WriteAsString)] long InstrumentCode,
    string Symbol,
    string Name,
    DateOnly? ObservedOn,
    DateTimeOffset? FetchedAt,
    decimal TotalPercent,
    IReadOnlyList<AdminShareholderHolderResponse> Holders,
    DateOnly? PreviousObservedOn,
    IReadOnlyList<AdminShareholderChangeResponse> Changes,
    IReadOnlyList<DateOnly> SnapshotDates);

/// <param name="Outcome">Changed, Unchanged, Empty, Refused or Failed.</param>
public sealed record AdminSingleShareholderSyncResponse(
    string Outcome,
    string? Error,
    DateOnly ObservedOn,
    AdminShareholderRunResponse Run,
    AdminInstrumentShareholdersResponse Instrument);
