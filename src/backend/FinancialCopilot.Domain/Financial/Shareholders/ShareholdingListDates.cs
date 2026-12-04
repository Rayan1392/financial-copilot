namespace FinancialCopilot.Domain.Financial.Shareholders;

/// <summary>A day a list is dated by.</summary>
/// <param name="IsSession">True: a trading session the list follows («پس از معاملات …»). False: the Tehran day of a read.</param>
public sealed record ShareholdingDay(DateOnly Date, bool IsSession)
{
    public static ShareholdingDay Session(DateOnly date) => new(date, true);

    public static ShareholdingDay ReadDay(DateOnly date) => new(date, false);
}

/// <summary>
/// Change 181 «latest-session-date» (BUG-102), requirement 4: the one owner of the dates of a stored list. Change-only
/// storage makes a snapshot's day the day its list started; <c>ConfirmedThrough</c> says until which session the list
/// was read and found the same.
/// </summary>
/// <param name="ListSince">The day the list started.</param>
/// <param name="AsOf">The latest day the list is known to hold: the later of <paramref name="ListSince"/> and the confirmed session.</param>
/// <param name="ChangedOnLatestSession">False when a later session confirmed the list unchanged.</param>
public sealed record ShareholdingListDates(ShareholdingDay ListSince, ShareholdingDay AsOf, bool ChangedOnLatestSession)
{
    /// <summary>
    /// The day a list started: a backfilled snapshot (<paramref name="providerDate"/> set) is stored on the session it
    /// follows; a daily snapshot shows the session its run recorded, else the day it was read.
    /// </summary>
    /// <param name="observedOn">The snapshot's day.</param>
    /// <param name="providerDate">Set for a list read by the history backfill.</param>
    /// <param name="runAfterSession">The session the run that stored the list recorded; null when none.</param>
    public static ShareholdingDay Start(DateOnly observedOn, DateOnly? providerDate, DateOnly? runAfterSession)
    {
        if (providerDate is not null) return ShareholdingDay.Session(observedOn);
        return runAfterSession is { } session ? ShareholdingDay.Session(session) : ShareholdingDay.ReadDay(observedOn);
    }

    /// <param name="confirmedThrough">The latest session after which the list was read and found the same; null when none.</param>
    public static ShareholdingListDates Of(
        DateOnly observedOn, DateOnly? providerDate, DateOnly? runAfterSession, DateOnly? confirmedThrough)
    {
        var start = Start(observedOn, providerDate, runAfterSession);
        return confirmedThrough is { } confirmed && confirmed > start.Date
            ? new ShareholdingListDates(start, ShareholdingDay.Session(confirmed), false)
            : new ShareholdingListDates(start, start, true);
    }
}

/// <summary>
/// Change 181 «latest-session-date», requirement 1: the confirmed session of a snapshot never moves backward, and a
/// read without a session (a single-symbol run, a failed publication check) leaves it as it is.
/// </summary>
public static class ShareholdingConfirmation
{
    public static DateOnly? Next(DateOnly? current, DateOnly? session)
    {
        if (session is not { } read) return current;
        return current is { } known && known >= read ? known : read;
    }
}
