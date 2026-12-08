using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

// Change 179 «codal-fetch»: the monthly «صورت وضعیت پورتفوی» workbooks of the registered funds, fetched from Codal on the
// server. The Codal shapes (JSON search, the attachments HTML page, the download) stay in Infrastructure; this layer
// sees only the local types below.

/// <summary>One Codal letter that is a monthly portfolio statement of a fund.</summary>
public sealed record CodalPortfolioLetter(
    long TracingNo,
    string CodalSymbol,
    string CompanyName,
    string Title,
    string PeriodEndJalali,
    bool IsCorrection,
    string PublishedJalali,
    string? AttachmentPageUrl,
    string? LetterUrl);

/// <summary>One file listed on a letter's attachments page.</summary>
public sealed record CodalAttachment(string AttachmentId, string Description, bool IsWorkbook);

public sealed record CodalDownloadedFile(byte[] Content, string FileName, string ContentType);

public enum CodalSourceFailure
{
    /// <summary>Timeouts, 5xx or a dropped connection after the retries: the run stops or skips, a later run may succeed.</summary>
    Unavailable,
    /// <summary>Codal flagged the client («IsAttacker»), or answered 403/429: the run stops at once.</summary>
    Blocked,
    /// <summary>A response that does not have the verified shape: the run reports it, the manual upload still works.</summary>
    UnexpectedResponse,
    /// <summary>A download that is not an .xlsx or .xls workbook or is larger than the import accepts.</summary>
    InvalidFile,
    /// <summary>
    /// BUG-104: Codal answered HTTP 200 with its «تأیید کاربر» verification page (it throttles bursts). The client cools down
    /// and retries; when it persists it becomes <see cref="Blocked"/>. Never solved or bypassed.
    /// </summary>
    Throttled
}

public sealed class CodalSourceException(CodalSourceFailure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public CodalSourceFailure Failure { get; } = failure;
}

/// <summary>Port to Codal (anticorruption layer); implemented in Infrastructure with explicit timeouts, retries and pacing.</summary>
public interface ICodalFundDisclosureSource
{
    /// <summary>
    /// The monthly portfolio letters of one Codal symbol published in or after <paramref name="publishedFromJalaliMonth"/>
    /// (a month key, <see cref="CodalJalali.MonthKey(int,int)"/>), oldest first.
    /// </summary>
    Task<IReadOnlyList<CodalPortfolioLetter>> FindPortfolioLettersAsync(
        string codalSymbol,
        int publishedFromJalaliMonth,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CodalAttachment>> GetAttachmentsAsync(CodalPortfolioLetter letter, CancellationToken cancellationToken);

    Task<CodalDownloadedFile> DownloadAsync(CodalAttachment attachment, CancellationToken cancellationToken);

    /// <summary>
    /// Change «codal-fetch-skip-stored»: one page (from 1) of Codal's market-wide list of fund portfolio letters
    /// (<c>LetterType=8</c>), in Codal's order: newest first. Letters whose title is not a portfolio statement are left out.
    /// </summary>
    Task<CodalLetterPage> ListPortfolioLettersAsync(int page, CancellationToken cancellationToken);
}

/// <summary>One page of Codal's portfolio-letter list and how many pages the list has.</summary>
public sealed record CodalLetterPage(IReadOnlyList<CodalPortfolioLetter> Letters, int PageCount);

public enum CodalFetchRunStatus
{
    Queued,
    Running,
    Succeeded,
    /// <summary>BUG-104: the run reached the end, but some symbols, letters or files failed (unsettled rows; the next run retries them).</summary>
    PartialSuccess,
    /// <summary>The run stopped early (Codal blocked or unavailable); the rows done until then stay.</summary>
    Failed,
    /// <summary>The worker that ran it stopped reporting (lease expired).</summary>
    Abandoned
}

public enum CodalFetchOutcome
{
    Imported,
    Replaced,
    /// <summary>The same file is already stored (same SHA-256).</summary>
    AlreadyImported,
    /// <summary>The fund already has a report for that month and the letter is not a correction.</summary>
    MonthExists,
    /// <summary>Several workbooks in the letter and none names a symbol: never guessed from the report name.</summary>
    FundNotDetected,
    /// <summary>The attachment names a symbol that no registered fund has (OQ answer 1a: not registered automatically).</summary>
    FundNotRegistered,
    /// <summary>The reader blocked the file, or the import refused it.</summary>
    ImportRefused,
    /// <summary>The file could not be downloaded or is not a workbook; a later run tries again.</summary>
    DownloadFailed,
    /// <summary>BUG-104: the letter search of one Codal symbol failed (no TracingNo, no month); a later run tries again.</summary>
    LettersUnavailable,
    /// <summary>BUG-104: the attachments page of one letter failed (no attachment id); a later run tries again.</summary>
    AttachmentsUnavailable,
    /// <summary>
    /// Change «codal-fetch-skip-stored»: the letter was not opened because its fund(s) already have that period (or this
    /// letter was handled by an earlier run). Not settled and not a failure: no request was made.
    /// </summary>
    AlreadyStored
}

public static class CodalFetchOutcomes
{
    /// <summary>Outcomes that settle an attachment: a later run does not process it again.</summary>
    public static bool IsSettled(CodalFetchOutcome outcome) => outcome is
        CodalFetchOutcome.Imported or CodalFetchOutcome.Replaced or CodalFetchOutcome.AlreadyImported or
        CodalFetchOutcome.MonthExists or CodalFetchOutcome.ImportRefused;

    /// <summary>BUG-104: outcomes that mean Codal did not give us the item (counted for <see cref="CodalFetchRunStatus.PartialSuccess"/>).</summary>
    public static bool IsSourceFailure(CodalFetchOutcome outcome) => outcome is
        CodalFetchOutcome.DownloadFailed or CodalFetchOutcome.LettersUnavailable or CodalFetchOutcome.AttachmentsUnavailable;
}

public sealed record CodalFetchItem(
    Guid Id,
    Guid RunId,
    long TracingNo,
    string AttachmentId,
    string CodalSymbol,
    string AttachmentDescription,
    string PeriodEndJalali,
    bool IsCorrection,
    Guid? FundId,
    string? FundSymbol,
    CodalFetchOutcome Outcome,
    string? Message,
    Guid? ReportId,
    int? Revision,
    int? UnresolvedCount,
    string? LetterUrl,
    DateTimeOffset CreatedAtUtc);

public sealed record CodalFetchRun(
    Guid Id,
    CodalFetchRunStatus Status,
    string RequestedBy,
    Guid? FundId,
    int MonthsBack,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    string? LeaseOwner,
    DateTimeOffset? LeaseExpiresAtUtc,
    string? FailureMessage,
    int LettersSeen,
    int AttachmentsSeen,
    string? CurrentCodalSymbol = null,
    string? CurrentPeriodEndJalali = null,
    int SymbolsTotal = 0,
    int SymbolsDone = 0,
    int PagesRead = 0);

/// <summary>
/// Change «funds-table-redesign»: what a running run is working on now — the Codal symbol, the month of the letter being read
/// (null while the symbol's letters are searched), and how many of the run's symbols are done.
/// </summary>
public sealed record CodalFetchProgress(string? CurrentCodalSymbol, string? CurrentPeriodEndJalali, int SymbolsTotal, int SymbolsDone, int PagesRead = 0);

/// <summary>
/// Change «codal-fetch-skip-stored»: how far Codal's portfolio list has been handled. Every letter published from
/// <see cref="CoversFromMonth"/> (a month key) up to <see cref="PublishedKey"/> («yyyy/MM/dd HH:mm:ss», Latin digits) was
/// handled or recorded, so a run whose window starts at or after <see cref="CoversFromMonth"/> stops paging there.
/// </summary>
public sealed record CodalStopPoint(string PublishedKey, int CoversFromMonth);

/// <summary>
/// Change «codal-fetch-skip-stored»: what earlier runs and the stored reports say about a batch of letters, read once per
/// list page. <see cref="ActivePeriods"/> grows while the run imports, so a later letter of the same period is skipped.
/// </summary>
public sealed record CodalLetterHistory(
    HashSet<(Guid FundId, DateOnly PeriodEnd)> ActivePeriods,
    IReadOnlySet<(long TracingNo, Guid FundId)> SettledLetterFunds,
    IReadOnlySet<long> LettersWithUnregisteredWorkbooks);

public sealed record CodalFetchRunView(CodalFetchRun Run, IReadOnlyList<CodalFetchItem> Items);

/// <summary>A registered fund with the Codal symbol its letters are published under (its own symbol when not set).</summary>
public sealed record CodalFund(FundIdentity Fund, string? CodalSymbol)
{
    public string? EffectiveCodalSymbol => string.IsNullOrWhiteSpace(CodalSymbol) ? Fund.Symbol : CodalSymbol;
}

public interface ICodalFetchStore
{
    /// <summary>Queues a run unless one is queued or running; returns the new run, or the active one with <c>Created=false</c>.</summary>
    Task<(CodalFetchRun Run, bool Created)> QueueAsync(CodalFetchRun run, CancellationToken cancellationToken);

    /// <summary>Takes the oldest queued run for <paramref name="owner"/> with a lease, or null.</summary>
    Task<CodalFetchRun?> ClaimQueuedAsync(string owner, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    Task RenewLeaseAsync(Guid runId, DateTimeOffset expiresAtUtc, int lettersSeen, int attachmentsSeen, CancellationToken cancellationToken);

    /// <summary>Change «funds-table-redesign»: records the run's progress while it is running.</summary>
    Task MarkProgressAsync(Guid runId, CodalFetchProgress progress, CancellationToken cancellationToken);

    /// <summary>Ends a running run; also clears its current symbol and month.</summary>
    Task FinishAsync(Guid runId, CodalFetchRunStatus status, string? failureMessage, DateTimeOffset now, int lettersSeen, int attachmentsSeen, CancellationToken cancellationToken);

    /// <summary>Marks running runs whose lease ran out as abandoned; returns how many.</summary>
    Task<int> AbandonExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task AddItemAsync(CodalFetchItem item, CancellationToken cancellationToken);

    /// <summary>
    /// Change «codal-fetch-skip-stored»: the active reports among these funds and period ends, the (letter, fund) pairs settled
    /// by earlier runs, and the letters with a workbook still waiting for its fund to be registered.
    /// </summary>
    Task<CodalLetterHistory> GetLetterHistoryAsync(
        IReadOnlyCollection<Guid> fundIds,
        IReadOnlyCollection<DateOnly> periodEnds,
        IReadOnlyCollection<long> tracingNos,
        CancellationToken cancellationToken);

    /// <summary>Change «codal-fetch-skip-stored»: the newest stop point saved by a run over all funds, or null.</summary>
    Task<CodalStopPoint?> GetStopPointAsync(CancellationToken cancellationToken);

    Task SetStopPointAsync(Guid runId, CodalStopPoint stopPoint, CancellationToken cancellationToken);

    /// <summary>The keys «TracingNo:AttachmentId» already settled by an earlier run.</summary>
    Task<IReadOnlySet<string>> GetSettledKeysAsync(IReadOnlyCollection<long> tracingNos, CancellationToken cancellationToken);

    Task<CodalFetchRunView?> GetRunAsync(Guid runId, CancellationToken cancellationToken);

    /// <summary>BUG-127: one row of a run, or null.</summary>
    Task<CodalFetchItem?> GetItemAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// BUG-127: records the admin's manual choice on a row (fund, outcome, message, report). False when the row is gone or
    /// was settled meanwhile (it is then left as it is).
    /// </summary>
    Task<bool> UpdateUnsettledItemAsync(CodalFetchItem item, CancellationToken cancellationToken);

    Task<CodalFetchRunView?> GetLatestRunAsync(CancellationToken cancellationToken);

    /// <summary>When the newest run of <paramref name="requestedBy"/> was created, or null when it never made one.</summary>
    Task<DateTimeOffset?> GetLastRunCreatedAtAsync(string requestedBy, CancellationToken cancellationToken);

    Task<IReadOnlyList<CodalFund>> GetFundsAsync(CancellationToken cancellationToken);

    /// <summary>Sets or clears the fund's Codal symbol; false when the fund does not exist.</summary>
    Task<bool> SetCodalSymbolAsync(Guid fundId, string? codalSymbol, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Bounds of one run (validated configuration; see <c>CodalFundPortfolio</c> options).</summary>
public sealed record CodalFetchSettings(
    bool Enabled,
    int MaxMonthsBack,
    int MaxAttachmentsPerRun,
    TimeSpan RunBudget,
    TimeSpan Lease)
{
    public static readonly CodalFetchSettings Default = new(false, 12, 300, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(2));

    /// <summary>BUG-104 breaker: this many source failures in a row (no success between them) stop the run.</summary>
    public int MaxConsecutiveSourceFailures { get; init; } = 3;

    /// <summary>Change «codal-fetch-skip-stored»: at most this many pages of Codal's portfolio list in one run (20 letters a page).</summary>
    public int MaxListPages { get; init; } = 500;

    /// <summary>Change «codal-fetch-schedule»: the automatic daily run (off by default).</summary>
    public CodalScheduleSettings Schedule { get; init; } = CodalScheduleSettings.Off;
}
