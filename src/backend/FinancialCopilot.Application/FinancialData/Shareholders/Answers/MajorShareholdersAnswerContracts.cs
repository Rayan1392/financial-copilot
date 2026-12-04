using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>Feature 182: switch of the major shareholders answer. Off means the capability answers that it is not enabled.</summary>
public sealed class MajorShareholdersAnswersOptions
{
    public const string SectionName = "MajorShareholdersAnswers";

    public bool Enabled { get; set; }
}

/// <summary>Which view of the card the question opens.</summary>
public enum MajorShareholdersView
{
    List,
    Changes
}

/// <summary>The one owner of the operation words the model returns for this answer (requirement 5).</summary>
public static class MajorShareholdersOperations
{
    public const string List = "list";
    public const string Changes = "changes";

    /// <summary>In prompt order. Every word but <c>list</c> opens the changes.</summary>
    public static IReadOnlyList<string> All { get; } = [List, Changes, "buyers", "sellers", "entries", "exits"];

    /// <summary>The view of the first operation that is one of the words; null when none is.</summary>
    public static MajorShareholdersView? ViewFrom(IEnumerable<string>? operations)
    {
        foreach (var operation in operations ?? [])
        {
            var text = operation.Trim().ToLowerInvariant();
            if (text == List) return MajorShareholdersView.List;
            if (All.Contains(text, StringComparer.Ordinal)) return MajorShareholdersView.Changes;
        }

        return null;
    }

    public static string Code(MajorShareholdersView view) => view == MajorShareholdersView.Changes ? Changes : List;
}

/// <summary>
/// Feature 182: the request as it travels in the task state (the metricSet slot), so a clarified share keeps it.
/// Format: «view=changes;window=d30».
/// </summary>
public sealed record MajorShareholdersRequest(MajorShareholdersView View, ShareholdingWindow Window = ShareholdingWindow.Latest)
{
    private const string ViewKey = "view=";
    private const string WindowKey = "window=";

    public string SlotValue => ViewKey + MajorShareholdersOperations.Code(View) + ";" + WindowKey + ShareholdingWindows.Code(Window);

    public static MajorShareholdersRequest? ParseSlot(string? value)
    {
        if (value?.StartsWith(ViewKey, StringComparison.Ordinal) != true) return null;
        MajorShareholdersView? view = null;
        var window = ShareholdingWindow.Latest;
        foreach (var part in value.Split(';'))
        {
            if (part.StartsWith(ViewKey, StringComparison.Ordinal))
                view = part[ViewKey.Length..] switch
                {
                    MajorShareholdersOperations.List => MajorShareholdersView.List,
                    MajorShareholdersOperations.Changes => MajorShareholdersView.Changes,
                    _ => null
                };
            else if (part.StartsWith(WindowKey, StringComparison.Ordinal) && ShareholdingWindows.Parse(part[WindowKey.Length..]) is { } parsed)
                window = parsed;
        }

        return view is { } known ? new MajorShareholdersRequest(known, window) : null;
    }
}

// ---- Reading the stored lists ----

/// <summary>The share's instrument that has the newest stored list, and the days of its snapshots, newest first.</summary>
/// <param name="ConfirmedThrough">The confirmed session of the newest snapshot; null when none.</param>
public sealed record MajorShareholdersInstrument(
    long InstrumentCode,
    string CompanyName,
    IReadOnlyList<DateOnly> SnapshotDays,
    DateOnly? ConfirmedThrough = null);

/// <param name="IsListedShare">False when the company has no active ordinary-share instrument.</param>
/// <param name="Instrument">Null when no list of the share is stored yet.</param>
public sealed record MajorShareholdersLookup(bool IsListedShare, MajorShareholdersInstrument? Instrument);

/// <param name="AfterSession">The session the run that stored the list recorded; null when it recorded none.</param>
/// <param name="ProviderDate">Set for a list read by the history backfill; then <see cref="ObservedOn"/> is the session it follows.</param>
/// <param name="ConfirmedThrough">The latest session after which the list was read and found the same; null when none.</param>
public sealed record MajorShareholdersSnapshot(
    DateOnly ObservedOn,
    DateOnly? AfterSession,
    DateOnly? ProviderDate,
    IReadOnlyList<MajorShareholding> Holdings,
    DateOnly? ConfirmedThrough = null)
{
    public ShareholdingListDates Dates => ShareholdingListDates.Of(ObservedOn, ProviderDate, AfterSession, ConfirmedThrough);
}

/// <summary>Feature 182: read-only access to the lists Feature 181 stores (requirements 8, 14). No outbound call.</summary>
public interface IMajorShareholdersReader
{
    /// <param name="companyId">The resolver's company id; null when the resolver gave only a symbol.</param>
    Task<MajorShareholdersLookup> FindInstrumentAsync(Guid? companyId, string symbol, CancellationToken cancellationToken);

    /// <summary>The snapshots of those days with their holders, largest holder first.</summary>
    Task<IReadOnlyList<MajorShareholdersSnapshot>> LoadAsync(
        long instrumentCode, IReadOnlyCollection<DateOnly> days, CancellationToken cancellationToken);
}

// ---- Card payload (schema version 2; version 1 had no LastChange and its «latest» set was the last change). Shares are counts, percents are percent of the company's shares, values are Toman. ----

/// <summary>A day as the card shows it.</summary>
/// <param name="Jalali">«1405/09/11».</param>
/// <param name="AfterSession">True: the list follows the trades of this day («پس از معاملات …»). False: the day the list was read.</param>
public sealed record MajorShareholdersDay(DateOnly Date, string Jalali, bool AfterSession);

public sealed record MajorShareholdersHolder(int Rank, string Key, string Name, decimal Shares, decimal Percent);

/// <param name="OthersPercent">What the holders below 1% own together: 100 − <paramref name="TotalPercent"/>, not below zero.</param>
public sealed record MajorShareholdersTotals(int HolderCount, decimal TotalPercent, decimal OthersPercent);

/// <param name="Kind">entered, left, increased or decreased.</param>
public sealed record MajorShareholdersChange(
    string Key,
    string Name,
    string Kind,
    decimal? PreviousShares,
    decimal? CurrentShares,
    decimal? PreviousPercent,
    decimal? CurrentPercent,
    decimal? SharesDelta,
    decimal? PercentDelta,
    decimal? ValueToman);

public sealed record MajorShareholdersChangeTotal(int Holders, decimal? Shares, decimal? ValueToman);

/// <param name="Window">latest, d7, d30 or d90.</param>
/// <param name="Base">
/// The day of the list compared with. In version 2 an empty «latest» set (the latest session brought no change) has the
/// as-of day as base and current day.
/// </param>
/// <param name="Partial">The share has been tracked for less than the period; <paramref name="Base"/> is its first list.</param>
/// <param name="CapitalChanged">The company's share count changed between the lists: changes are in percentage points only.</param>
/// <param name="PriceDate">The trading day of the closing price the values use; null when no value is given.</param>
public sealed record MajorShareholdersChangeSet(
    string Window,
    MajorShareholdersDay Base,
    MajorShareholdersDay Current,
    bool Partial,
    bool CapitalChanged,
    DateOnly? PriceDate,
    IReadOnlyList<MajorShareholdersChange> Items,
    MajorShareholdersChangeTotal Bought,
    MajorShareholdersChangeTotal Sold,
    int Entered,
    int Left);

/// <param name="View">list or changes: the view the card opens on.</param>
/// <param name="Window">The change set the card opens on; «latest» when the asked one does not exist.</param>
/// <param name="TrackedSince">The day of the share's oldest stored list.</param>
/// <param name="AsOf">The latest day the list is known to hold (version 2); in version 1 the day the newest list started.</param>
/// <param name="ChangeSets">The sets that exist, in the order latest, d7, d30, d90; empty while the share has one list.</param>
/// <param name="LastChange">The day the current list started when the latest session brought no change; else null (version 2).</param>
public sealed record MajorShareholdersCard(
    int SchemaVersion,
    string Symbol,
    string CompanyName,
    string View,
    string Window,
    MajorShareholdersDay AsOf,
    MajorShareholdersDay TrackedSince,
    MajorShareholdersTotals Totals,
    IReadOnlyList<MajorShareholdersHolder> Holders,
    IReadOnlyList<MajorShareholdersChangeSet> ChangeSets,
    MajorShareholdersDay? LastChange = null)
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>A card is charged when it lists at least one holder (requirement 22).</summary>
    public bool HasRows() => Holders.Count > 0;
}

public enum MajorShareholdersFailure
{
    None,
    NotAListedShare,
    NoSnapshot
}

public sealed record MajorShareholdersResult(MajorShareholdersCard? Card, MajorShareholdersFailure Failure);

/// <summary>Feature 182: the latest major shareholders of one share and what changed. Computed on read from stored lists.</summary>
public interface IGetMajorShareholdersCardUseCase
{
    Task<MajorShareholdersResult> ExecuteAsync(
        Guid? companyId, string symbol, MajorShareholdersRequest request, CancellationToken cancellationToken);
}
