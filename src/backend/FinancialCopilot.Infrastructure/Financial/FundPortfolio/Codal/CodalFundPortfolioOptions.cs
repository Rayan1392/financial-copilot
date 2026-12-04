using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

/// <summary>
/// Change 179 «codal-fetch»: fund portfolio workbooks from Codal (public pages, no credentials). Off by default; the API
/// (starts runs, reads results) and the worker (executes runs) read the same section. Endpoints verified 2026-12-04, see
/// <c>specs/179-fund-portfolio-answers/changes/codal-fetch/design-proposal.md</c>.
/// </summary>
public sealed class CodalFundPortfolioOptions
{
    public const string SectionName = "CodalFundPortfolio";

    /// <summary>Master switch. Off: the button is refused and the worker makes no request.</summary>
    public bool Enabled { get; init; }

    /// <summary>Letter search (<c>api/search/v2/q</c>).</summary>
    public string SearchBaseUrl { get; init; } = "https://search.codal.ir/";

    /// <summary>Attachments page and download (<c>Reports/Attachment.aspx</c>, <c>Reports/DownloadFile.aspx</c>).</summary>
    public string SiteBaseUrl { get; init; } = "https://www.codal.ir/";

    public int RequestTimeoutSeconds { get; init; } = 20;

    /// <summary>
    /// Pause between two requests to Codal (its bot shield is real: the search answer carries «IsAttacker»). BUG-104: 1 s
    /// drew the «تأیید کاربر» page after about 70 requests; 2 s by default.
    /// </summary>
    public int DelayBetweenRequestsMilliseconds { get; init; } = 2000;

    /// <summary>BUG-104: first pause after Codal's «تأیید کاربر» page (doubles on each further one, jittered).</summary>
    public int ThrottleCooldownSeconds { get; init; } = 60;

    /// <summary>BUG-104: how many cool-downs before the verification page counts as a block and stops the run.</summary>
    public int MaxThrottleRetries { get; init; } = 2;

    /// <summary>Retries after a timeout or a 5xx; 4xx and «IsAttacker» are never retried.</summary>
    public int MaxRetries { get; init; } = 2;

    public int RetryDelayMilliseconds { get; init; } = 2000;

    /// <summary>Search pages read per Codal symbol (newest first) before stopping.</summary>
    public int MaxSearchPages { get; init; } = 10;

    /// <summary>Change «codal-fetch-skip-stored»: at most this many pages of Codal's portfolio list in one run (20 letters a page).</summary>
    public int MaxListPages { get; init; } = 500;

    public int MaxResponseBytes { get; init; } = 2 * 1024 * 1024;

    public int MaxMonthsBack { get; init; } = 12;

    public int MaxAttachmentsPerRun { get; init; } = 300;

    public int RunBudgetMinutes { get; init; } = 10;

    /// <summary>Change «codal-fetch-schedule»: the automatic daily run (<c>CodalFundPortfolio:Schedule</c>).</summary>
    public CodalFundPortfolioScheduleOptions Schedule { get; init; } = new();

    public bool HasValidUrls => IsHttpsBase(SearchBaseUrl) && IsHttpsBase(SiteBaseUrl);

    public bool HasValidLimits =>
        RequestTimeoutSeconds is >= 1 and <= 60 &&
        DelayBetweenRequestsMilliseconds is >= 250 and <= 60_000 &&
        MaxRetries is >= 0 and <= 3 &&
        RetryDelayMilliseconds is >= 0 and <= 30_000 &&
        ThrottleCooldownSeconds is >= 0 and <= 600 &&
        MaxThrottleRetries is >= 0 and <= 4 &&
        MaxSearchPages is >= 1 and <= 50 &&
        MaxListPages is >= 1 and <= 5_000 &&
        MaxResponseBytes >= 64 * 1024 &&
        MaxMonthsBack is >= 1 and <= 24 &&
        MaxAttachmentsPerRun is >= 1 and <= 2_000 &&
        RunBudgetMinutes is >= 1 and <= 120;

    public CodalFetchSettings ToSettings() => new(
        Enabled, MaxMonthsBack, MaxAttachmentsPerRun, TimeSpan.FromMinutes(RunBudgetMinutes),
        // The lease is renewed after each letter; one letter takes a few requests plus an import, and (BUG-104) may wait
        // out Codal's verification page with up to MaxThrottleRetries doubling cool-downs (counted twice for the jitter).
        TimeSpan.FromSeconds(Math.Max(120, RequestTimeoutSeconds * (MaxRetries + 1) * 6 + ThrottleCooldownSeconds * ((1 << MaxThrottleRetries) - 1) * 2)))
    {
        Schedule = Schedule.ToSettings(),
        MaxListPages = MaxListPages
    };

    private static bool IsHttpsBase(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && value.EndsWith('/');
}

/// <summary>
/// Change 179 «codal-fetch-schedule»: every day from Jalali day <see cref="FirstDay"/> to <see cref="LastDay"/> of the month,
/// from <see cref="HourTehran"/> o'clock Tehran time, the worker queues one run for all funds (the last month). Needs
/// <c>CodalFundPortfolio:Enabled</c> as well. Owner's choice 2026-12-04: days 5 to 25.
/// </summary>
public sealed class CodalFundPortfolioScheduleOptions
{
    public bool Enabled { get; init; }

    public int FirstDay { get; init; } = 5;

    public int LastDay { get; init; } = 25;

    public int HourTehran { get; init; } = 10;

    public CodalScheduleSettings ToSettings() => new(Enabled, FirstDay, LastDay, HourTehran);
}
