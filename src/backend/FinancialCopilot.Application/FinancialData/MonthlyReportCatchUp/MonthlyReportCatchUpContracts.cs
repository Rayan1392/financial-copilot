using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;

namespace FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;

// BUG-133: monthly production/sales reports reach us through the Noavaran channel posts (Feature 133) or a manual fetch
// only. The catch-up reads Codal's market-wide list of monthly activity letters, records each letter's publish time, and
// fetches the reports we do not have. Codal shapes stay in Infrastructure; this layer sees only the types below.

public sealed class MonthlyReportCatchUpOptions
{
    public const string SectionName = "MonthlyReportCatchUp";

    public bool Enabled { get; set; }

    public int IntervalSeconds { get; set; } = 1800;

    /// <summary>Letters published longer ago than this are not read.</summary>
    public int LookbackDays { get; set; } = 10;

    /// <summary>The first pass after deploy reads further back, so the reports missed before the change are fetched once.</summary>
    public int InitialLookbackDays { get; set; } = 25;

    public int MaxPagesPerPass { get; set; } = 60;

    public int MaxFetchesPerPass { get; set; } = 20;

    /// <summary>A new letter is first checked this long after publication: the channel post usually brings the report first.</summary>
    public int GraceMinutes { get; set; } = 20;

    public int GiveUpAfterHours { get; set; } = 72;

    public bool IsValid() =>
        IntervalSeconds is >= 60 and <= 86_400
        && LookbackDays is >= 1 and <= 60
        && InitialLookbackDays >= LookbackDays && InitialLookbackDays <= 90
        && MaxPagesPerPass is >= 1 and <= 500
        && MaxFetchesPerPass is >= 1 and <= 200
        && GraceMinutes is >= 0 and <= 1440
        && GiveUpAfterHours is >= 1 and <= 720;
}

/// <summary>One monthly activity letter as listed by Codal, translated to local terms.</summary>
public sealed record MonthlyActivityLetter(
    long TracingNo,
    string Symbol,
    string CompanyName,
    JalaliReportMonth Period,
    bool IsCorrection,
    DateTimeOffset PublishedAtUtc,
    string PublishKey);

/// <summary>One page of the list (newest first) and how many pages it has.</summary>
public sealed record MonthlyActivityLetterPage(IReadOnlyList<MonthlyActivityLetter> Letters, int PageCount, int SkippedTitles);

/// <summary>Port to Codal's list of monthly activity letters; throws <c>CodalSourceException</c> on a block or an unexpected answer.</summary>
public interface IMonthlyActivityLetterSource
{
    Task<MonthlyActivityLetterPage> ListMonthlyActivityLettersAsync(int page, CancellationToken cancellationToken);
}

public enum MonthlyReportCompanyResolution
{
    Eligible,
    Unresolved,
    NotEligible
}

public sealed record MonthlyReportCompany(MonthlyReportCompanyResolution Resolution, string? ExternalCompanyId);

/// <summary>Which of our companies a Codal symbol is, and whether the provider covers it (same rule as Feature 133).</summary>
public interface IMonthlyReportCompanyResolver
{
    Task<MonthlyReportCompany> ResolveAsync(string symbol, CancellationToken cancellationToken);
}

/// <summary>Whether the report a letter announces is already in our database.</summary>
public interface IStoredMonthlyReportProbe
{
    /// <summary>
    /// True when an accepted report of the company and month is stored; for a correction, only one received at or after
    /// the correction's publication counts.
    /// </summary>
    Task<bool> HasReportAsync(MonthlyReportPublication letter, CancellationToken cancellationToken);
}

/// <summary>Fetches one company's month from the provider (the path Feature 133 uses).</summary>
public interface IMonthlyReportFetcher
{
    /// <summary>Null when the provider run completed; otherwise a short reason.</summary>
    Task<string?> FetchAsync(string externalCompanyId, JalaliReportMonth period, CancellationToken cancellationToken);
}

public sealed record MonthlyReportCatchUpState(string? LastPublishKey, bool InitialPassDone);

public interface IMonthlyReportPublicationRepository
{
    Task<MonthlyReportCatchUpState> GetStateAsync(CancellationToken cancellationToken);

    Task SaveStateAsync(MonthlyReportCatchUpState state, DateTimeOffset passAtUtc, CancellationToken cancellationToken);

    /// <summary>The TracingNos among <paramref name="tracingNos"/> already stored.</summary>
    Task<IReadOnlySet<long>> GetKnownAsync(IReadOnlyCollection<long> tracingNos, CancellationToken cancellationToken);

    /// <summary>Adds a letter; false when it was stored before (TracingNo is unique).</summary>
    Task<bool> TryAddAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Open letters due at <paramref name="nowUtc"/>, oldest publication first.</summary>
    Task<IReadOnlyList<MonthlyReportPublication>> GetDueAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken);

    Task SaveAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Count and oldest publication of the letters still open.</summary>
    Task<(int Count, DateTimeOffset? OldestPublishedAtUtc)> GetOpenSummaryAsync(CancellationToken cancellationToken);
}

public sealed record MonthlyReportCatchUpResult(
    int PagesRead,
    int LettersSeen,
    int LettersAdded,
    int Unresolved,
    int NotEligible,
    int SkippedTitles,
    int AlreadyStored,
    int Fetched,
    int Waiting,
    int GaveUp,
    int FetchCalls,
    bool ListComplete,
    string? ListError,
    int OpenLetters,
    TimeSpan? OldestOpenAge);
