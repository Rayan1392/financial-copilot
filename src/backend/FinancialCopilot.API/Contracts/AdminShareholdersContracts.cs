using FinancialCopilot.Application.FinancialData.Shareholders;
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
    int Waiting,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? LastError,
    AdminShareholderRepairResponse? Repair = null);

/// <summary>Change «partial-publication» (BUG-126): a re-read of given sessions, oldest first.</summary>
/// <param name="CheckInstrumentCodes">Up to 5 shares whose read list the result shows.</param>
/// <summary>BUG-149: the individuals repair; a dry run by default.</summary>
public sealed record AdminShareholderIndividualsRepairRequest(
    bool DryRun = true,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] IReadOnlyList<long>? CheckInstrumentCodes = null);

public sealed record AdminShareholderRepairRequest(
    IReadOnlyList<DateOnly>? Sessions,
    bool DryRun = true,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] IReadOnlyList<long>? CheckInstrumentCodes = null);

/// <param name="Individuals">BUG-149: the individuals repair (no sessions; one result: Replaced = rewritten).</param>
public sealed record AdminShareholderRepairResponse(
    IReadOnlyList<DateOnly> Sessions,
    bool DryRun,
    IReadOnlyList<ShareholderRepairSessionResult> Results,
    bool Individuals = false);

/// <param name="Backfill">The active backfill, else the one asked for last; null when there was none.</param>
/// <param name="OrdinaryShares">How many shares an all-symbols backfill reads (for the estimate).</param>
public sealed record AdminShareholderStatusResponse(
    bool Enabled,
    bool ScheduleEnabled,
    IReadOnlyList<string> ScheduleTehran,
    DateTimeOffset? NextAttempt,
    DateOnly? LastPublishedFor,
    DateOnly? LastAfterSession,
    AdminShareholderRunResponse? ActiveRun,
    IReadOnlyList<AdminShareholderRunResponse> RecentRuns,
    AdminShareholderBackfillResponse? Backfill,
    int OrdinaryShares,
    int DelayBetweenRequestsMilliseconds,
    int BackfillMaxDays,
    int ScheduleRetryMinutes);

/// <summary>Change «history-backfill»: body of <c>POST …/backfill</c>; no code = all symbols.</summary>
public sealed record AdminShareholderBackfillRequest(
    int Days,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long? InstrumentCode = null);

/// <param name="From">The first day asked for.</param>
/// <param name="LastInstrumentCode">The cursor: instruments up to this code are done.</param>
/// <param name="Attempts">How often the run was queued again after its worker vanished.</param>
public sealed record AdminShareholderBackfillResponse(
    AdminShareholderRunResponse Run,
    DateOnly From,
    [property: JsonNumberHandling(JsonNumberHandling.WriteAsString)] long? LastInstrumentCode,
    int Attempts,
    int SnapshotsStored);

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

/// <param name="AsOf">Change 181 «latest-session-date»: the latest day the newest list is known to hold; null when none is stored.</param>
/// <param name="AsOfAfterSession">True: <paramref name="AsOf"/> is a session («پس از معاملات …»); false: the day of a read.</param>
/// <param name="ListSince">The day the newest list started.</param>
/// <param name="ChangedOnLatestSession">False: a later session confirmed the list unchanged and <paramref name="Changes"/> shows no change.</param>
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
    IReadOnlyList<DateOnly> SnapshotDates,
    DateOnly? AsOf,
    bool AsOfAfterSession,
    DateOnly? ListSince,
    bool ChangedOnLatestSession);

/// <param name="Outcome">Changed, Unchanged, Empty, Refused or Failed.</param>
public sealed record AdminSingleShareholderSyncResponse(
    string Outcome,
    string? Error,
    DateOnly ObservedOn,
    AdminShareholderRunResponse Run,
    AdminInstrumentShareholdersResponse Instrument);
