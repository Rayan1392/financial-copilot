namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>One list of the provider's dated service: its own date (<c>dEven</c>) and its rows.</summary>
public sealed record DatedShareholderRows(DateOnly ProviderDate, IReadOnlyList<ShareholderSourceRow> Rows);

public enum ShareholderHistoryWalkState
{
    /// <summary><see cref="ShareholderHistoryWalk.NextRequest"/> is to be asked.</summary>
    Asking,

    /// <summary>The newest list was reached, or the lists reached the end of the period.</summary>
    Complete,

    /// <summary>The provider had no list in the period.</summary>
    Empty,

    /// <summary>More requests than the period can need: the answers did not advance. Nothing of the walk is trusted.</summary>
    BudgetUsed
}

/// <summary>
/// Change 181 «history-backfill»: reads the major-shareholder lists of one instrument from <c>from</c> towards
/// <c>until</c> through the provider's dated service. An answer holds the list dated on or before the asked date and the
/// next one; asking for the day after the newest date seen brings that newest list again, or the next one or two, so no
/// list date is skipped. Before the instrument's first list the answers are empty and the walk steps a week at a time.
/// The walk only decides what to ask; reading is the caller's job.
/// </summary>
public sealed class ShareholderHistoryWalk
{
    public const int EmptyStepDays = 7;

    /// <summary>Requests allowed beyond one per day of the period.</summary>
    public const int ExtraRequests = 5;

    private readonly DateOnly _until;
    private readonly int _budget;
    private readonly List<DatedShareholderRows> _lists = [];
    private DateOnly _ask;

    public ShareholderHistoryWalk(DateOnly from, DateOnly until)
    {
        if (from >= until) throw new ArgumentException("The period must start before it ends.", nameof(from));
        _until = until;
        _ask = from;
        _budget = until.DayNumber - from.DayNumber + ExtraRequests;
    }

    public ShareholderHistoryWalkState State { get; private set; } = ShareholderHistoryWalkState.Asking;

    /// <summary>The date to ask the dated service for; null when the walk has ended.</summary>
    public DateOnly? NextRequest => State == ShareholderHistoryWalkState.Asking ? _ask : null;

    public int Requests { get; private set; }

    /// <summary>The lists seen, oldest first, one per provider date.</summary>
    public IReadOnlyList<DatedShareholderRows> Lists => _lists;

    /// <summary>Takes the answer to <see cref="NextRequest"/>.</summary>
    public void Accept(IReadOnlyList<DatedShareholderRows> answer)
    {
        if (State != ShareholderHistoryWalkState.Asking) throw new InvalidOperationException("The walk has ended.");
        Requests++;

        DateOnly? newest = _lists.Count == 0 ? null : _lists[^1].ProviderDate;
        var fresh = answer
            .Where(list => newest is null || list.ProviderDate > newest)
            .GroupBy(list => list.ProviderDate)
            .Select(group => group.First())
            .OrderBy(list => list.ProviderDate)
            .ToArray();

        if (fresh.Length > 0)
        {
            _lists.AddRange(fresh);
            var seen = fresh[^1].ProviderDate;
            if (seen >= _until) State = ShareholderHistoryWalkState.Complete;
            else _ask = seen.AddDays(1);
        }
        else if (newest is not null)
        {
            // Only dates already seen: the newest list of the provider.
            State = ShareholderHistoryWalkState.Complete;
        }
        else
        {
            _ask = _ask.AddDays(EmptyStepDays);
            if (_ask >= _until) State = ShareholderHistoryWalkState.Empty;
        }

        if (State == ShareholderHistoryWalkState.Asking && Requests >= _budget)
            State = ShareholderHistoryWalkState.BudgetUsed;
    }
}

/// <summary>A list of an earlier day, ready to be stored.</summary>
/// <param name="ObservedOn">The list date before this one at the provider: the session whose trades the list follows.</param>
/// <param name="ProviderDate">The provider's own date of the list.</param>
public sealed record BackfilledSnapshot(DateOnly ObservedOn, DateOnly ProviderDate, ShareholderList List);

/// <param name="Insert">Oldest first; neighbours differ.</param>
/// <param name="RemoveOldestStored">The oldest stored snapshot holds the same list as the newest of <paramref name="Insert"/>.</param>
/// <param name="RefusedLists">Lists left out: above the total limit, or without a valid row.</param>
public sealed record ShareholdingHistoryPlan(
    IReadOnlyList<BackfilledSnapshot> Insert,
    bool RemoveOldestStored,
    int RefusedLists,
    int DroppedRows);

/// <summary>
/// Change 181 «history-backfill»: which lists of a walk become snapshots. Of two neighbouring list dates (P, X) the list
/// dated X is the list after the trades of P (owner, OQ-345), so it is stored on P, the day the daily read would have
/// stored it. The first list of a walk has no known predecessor and is not stored. As in the daily rule a list is kept
/// only when it differs from the one before it. When the newest kept list equals the oldest stored snapshot, that
/// snapshot is redundant: the list was in force since the earlier day (OQ-346).
/// </summary>
public static class ShareholdingHistoryRule
{
    /// <param name="lists">The lists of a walk, in any order.</param>
    /// <param name="until">Only lists that follow a day before this one are stored.</param>
    /// <param name="oldestStored">The instrument's oldest stored snapshot; null when it has none.</param>
    public static ShareholdingHistoryPlan Reduce(
        IReadOnlyList<DatedShareholderRows> lists,
        DateOnly until,
        StoredShareholdingSnapshot? oldestStored)
    {
        var kept = new List<BackfilledSnapshot>();
        var refused = 0;
        var dropped = 0;
        DateOnly? follows = null;
        foreach (var dated in lists.OrderBy(list => list.ProviderDate))
        {
            if (follows is { } day && day < until)
            {
                var list = ShareholderList.From(dated.Rows);
                dropped += list.DroppedRows;
                if (list.IsEmpty || list.ExceedsTotal)
                    refused++;
                else if (kept.Count == 0 || kept[^1].List.Fingerprint != list.Fingerprint)
                    kept.Add(new BackfilledSnapshot(day, dated.ProviderDate, list));
            }

            // A refused list still dates the one after it: that list follows the trades of this date.
            follows = dated.ProviderDate;
        }

        var joins = oldestStored is not null && kept.Count > 0 && kept[^1].List.Fingerprint == oldestStored.Fingerprint;
        return new ShareholdingHistoryPlan(kept, joins, refused, dropped);
    }
}
