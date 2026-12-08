namespace FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;

/// <summary>Where a Codal monthly activity letter stands in the catch-up (BUG-133).</summary>
public enum MonthlyReportPublicationStatus
{
    /// <summary>Waiting for its first check (after the grace period that leaves room for the channel post).</summary>
    Pending,

    /// <summary>Already in our database when checked; no provider call was needed.</summary>
    Stored,

    /// <summary>Fetched by the catch-up.</summary>
    Fetched,

    /// <summary>A fetch did not bring the report (the provider does not have it yet); retried later.</summary>
    Waiting,

    /// <summary>Still missing at the give-up limit; never retried.</summary>
    GaveUp,

    /// <summary>No company of ours has the letter's symbol.</summary>
    Unresolved,

    /// <summary>The company is outside the provider's eligible scope.</summary>
    NotEligible
}

/// <summary>Calendar month of a Jalali report period.</summary>
public readonly record struct JalaliReportMonth
{
    public JalaliReportMonth(int year, int month)
    {
        if (year is < 1300 or > 1500) throw new ArgumentOutOfRangeException(nameof(year));
        if (month is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(month));
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }
}

/// <summary>
/// BUG-133: one Codal monthly activity letter («گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به …») and its catch-up state.
/// Aggregate root; identity is Codal's TracingNo. A letter whose report is missing is fetched, and retried on a growing
/// schedule until the report arrives or <c>giveUpAfter</c> has passed since publication.
/// </summary>
public sealed class MonthlyReportPublication
{
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), TimeSpan.FromHours(8)
    ];

    private static readonly TimeSpan LaterRetryDelay = TimeSpan.FromHours(12);

    private MonthlyReportPublication(
        long tracingNo, string symbol, string companyName, string? externalCompanyId, JalaliReportMonth period,
        bool isCorrection, DateTimeOffset publishedAtUtc, MonthlyReportPublicationStatus status, int attempts,
        DateTimeOffset? nextAttemptAtUtc, string? lastError)
    {
        TracingNo = tracingNo;
        Symbol = symbol;
        CompanyName = companyName;
        ExternalCompanyId = externalCompanyId;
        Period = period;
        IsCorrection = isCorrection;
        PublishedAtUtc = publishedAtUtc;
        Status = status;
        Attempts = attempts;
        NextAttemptAtUtc = nextAttemptAtUtc;
        LastError = lastError;
    }

    public long TracingNo { get; }

    public string Symbol { get; }

    public string CompanyName { get; }

    public string? ExternalCompanyId { get; }

    public JalaliReportMonth Period { get; }

    public bool IsCorrection { get; }

    public DateTimeOffset PublishedAtUtc { get; }

    public MonthlyReportPublicationStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAtUtc { get; private set; }

    public string? LastError { get; private set; }

    public bool IsOpen => Status is MonthlyReportPublicationStatus.Pending or MonthlyReportPublicationStatus.Waiting;

    /// <summary>A newly listed letter of a company we follow: first checked once <paramref name="grace"/> has passed since publication.</summary>
    public static MonthlyReportPublication Discovered(
        long tracingNo, string symbol, string companyName, string externalCompanyId, JalaliReportMonth period,
        bool isCorrection, DateTimeOffset publishedAtUtc, DateTimeOffset nowUtc, TimeSpan grace)
    {
        Validate(tracingNo, symbol);
        if (string.IsNullOrWhiteSpace(externalCompanyId)) throw new ArgumentException("A company id is required.", nameof(externalCompanyId));
        if (grace < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(grace));
        var firstCheck = publishedAtUtc + grace > nowUtc ? publishedAtUtc + grace : nowUtc;
        return new MonthlyReportPublication(tracingNo, symbol.Trim(), companyName.Trim(), externalCompanyId.Trim(), period,
            isCorrection, publishedAtUtc, MonthlyReportPublicationStatus.Pending, 0, firstCheck, null);
    }

    /// <summary>A letter that is never fetched: unknown symbol or a company outside the provider's scope.</summary>
    public static MonthlyReportPublication NotFetchable(
        long tracingNo, string symbol, string companyName, string? externalCompanyId, JalaliReportMonth period,
        bool isCorrection, DateTimeOffset publishedAtUtc, MonthlyReportPublicationStatus status)
    {
        Validate(tracingNo, symbol);
        if (status is not (MonthlyReportPublicationStatus.Unresolved or MonthlyReportPublicationStatus.NotEligible))
            throw new ArgumentOutOfRangeException(nameof(status));
        return new MonthlyReportPublication(tracingNo, symbol.Trim(), companyName.Trim(), externalCompanyId?.Trim(), period,
            isCorrection, publishedAtUtc, status, 0, null, null);
    }

    /// <summary>Rebuilds a stored letter (persistence only).</summary>
    public static MonthlyReportPublication Restore(
        long tracingNo, string symbol, string companyName, string? externalCompanyId, JalaliReportMonth period,
        bool isCorrection, DateTimeOffset publishedAtUtc, MonthlyReportPublicationStatus status, int attempts,
        DateTimeOffset? nextAttemptAtUtc, string? lastError) =>
        new(tracingNo, symbol, companyName, externalCompanyId, period, isCorrection, publishedAtUtc, status, attempts,
            nextAttemptAtUtc, lastError);

    public bool IsDue(DateTimeOffset nowUtc) => IsOpen && NextAttemptAtUtc is { } next && next <= nowUtc;

    /// <summary>The report was in our database before any fetch of the catch-up.</summary>
    public void MarkAlreadyStored()
    {
        EnsureOpen();
        Status = Attempts == 0 ? MonthlyReportPublicationStatus.Stored : MonthlyReportPublicationStatus.Fetched;
        NextAttemptAtUtc = null;
    }

    /// <summary>A fetch brought the report.</summary>
    public void MarkFetched()
    {
        EnsureOpen();
        Attempts++;
        Status = MonthlyReportPublicationStatus.Fetched;
        NextAttemptAtUtc = null;
        LastError = null;
    }

    /// <summary>A fetch ended without the report. Retried on the schedule; given up once <paramref name="giveUpAfter"/> has passed since publication.</summary>
    public void RecordMiss(DateTimeOffset nowUtc, TimeSpan giveUpAfter, string? error)
    {
        EnsureOpen();
        if (giveUpAfter <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(giveUpAfter));
        Attempts++;
        LastError = string.IsNullOrWhiteSpace(error) ? null : error.Trim()[..Math.Min(error.Trim().Length, 500)];
        var next = nowUtc + (Attempts <= RetryDelays.Length ? RetryDelays[Attempts - 1] : LaterRetryDelay);
        if (nowUtc >= PublishedAtUtc + giveUpAfter || next > PublishedAtUtc + giveUpAfter)
        {
            Status = MonthlyReportPublicationStatus.GaveUp;
            NextAttemptAtUtc = null;
            return;
        }

        Status = MonthlyReportPublicationStatus.Waiting;
        NextAttemptAtUtc = next;
    }

    private void EnsureOpen()
    {
        if (!IsOpen) throw new InvalidOperationException($"Letter {TracingNo} is {Status}; it is no longer checked.");
    }

    private static void Validate(long tracingNo, string symbol)
    {
        if (tracingNo <= 0) throw new ArgumentOutOfRangeException(nameof(tracingNo));
        if (string.IsNullOrWhiteSpace(symbol)) throw new ArgumentException("A symbol is required.", nameof(symbol));
    }
}
