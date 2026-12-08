using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;

namespace FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;

/// <summary>
/// BUG-133, one bounded pass: (1) read Codal's list of monthly activity letters newest first until the newest letter of
/// the previous complete pass or the lookback limit, and store the new ones; (2) check the due letters against our
/// database and fetch at most <see cref="MonthlyReportCatchUpOptions.MaxFetchesPerPass"/> missing reports, one company at
/// a time. A Codal failure ends step 1 (the stop point stays) but step 2 still runs. Every step is idempotent.
/// </summary>
public sealed class MonthlyReportCatchUpRunner(
    IMonthlyActivityLetterSource source,
    IMonthlyReportPublicationRepository letters,
    IMonthlyReportCompanyResolver companies,
    IStoredMonthlyReportProbe probe,
    IMonthlyReportFetcher fetcher,
    MonthlyReportCatchUpOptions options,
    TimeProvider clock)
{
    public async Task<MonthlyReportCatchUpResult> RunAsync(CancellationToken cancellationToken)
    {
        var counts = new Counts();
        var state = await letters.GetStateAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var newest = await ReadListAsync(state, now, counts, cancellationToken);
        if (counts.ListComplete)
        {
            var key = newest is not null && string.CompareOrdinal(newest, state.LastPublishKey) > 0 ? newest : state.LastPublishKey;
            await letters.SaveStateAsync(new MonthlyReportCatchUpState(key, true), now, cancellationToken);
        }

        await CheckDueLettersAsync(counts, cancellationToken);

        var (open, oldest) = await letters.GetOpenSummaryAsync(cancellationToken);
        return counts.ToResult(open, oldest is { } published ? clock.GetUtcNow() - published : null);
    }

    // ── 1. The list ─────────────────────────────────────────────────────────

    /// <summary>Returns the newest publish key seen.</summary>
    private async Task<string?> ReadListAsync(
        MonthlyReportCatchUpState state, DateTimeOffset now, Counts counts, CancellationToken cancellationToken)
    {
        var cutoff = now.AddDays(-(state.InitialPassDone ? options.LookbackDays : options.InitialLookbackDays));
        string? newest = null;
        try
        {
            for (var page = 1; page <= options.MaxPagesPerPass; page++)
            {
                var result = await source.ListMonthlyActivityLettersAsync(page, cancellationToken);
                counts.PagesRead++;
                counts.SkippedTitles += result.SkippedTitles;
                var reachedEnd = false;
                var fresh = new List<MonthlyActivityLetter>();
                foreach (var letter in result.Letters)
                {
                    newest ??= letter.PublishKey;
                    if (string.CompareOrdinal(letter.PublishKey, newest) > 0) newest = letter.PublishKey;
                    if (letter.PublishedAtUtc < cutoff
                        || (state.LastPublishKey is { } last && string.CompareOrdinal(letter.PublishKey, last) < 0))
                    {
                        // Newest first: everything after this letter was read by an earlier complete pass or is too old.
                        reachedEnd = true;
                        continue;
                    }

                    fresh.Add(letter);
                }

                counts.LettersSeen += fresh.Count;
                await AddNewAsync(fresh, now, counts, cancellationToken);

                if (reachedEnd || page >= result.PageCount || result.Letters.Count == 0 && result.SkippedTitles == 0)
                {
                    counts.ListComplete = true;
                    break;
                }
            }
        }
        catch (CodalSourceException exception)
        {
            counts.ListError = $"{exception.Failure}: {exception.Message}";
        }

        return newest;
    }

    private async Task AddNewAsync(
        IReadOnlyList<MonthlyActivityLetter> fresh, DateTimeOffset now, Counts counts, CancellationToken cancellationToken)
    {
        if (fresh.Count == 0) return;
        var known = await letters.GetKnownAsync(fresh.Select(letter => letter.TracingNo).ToArray(), cancellationToken);
        foreach (var letter in fresh.Where(letter => !known.Contains(letter.TracingNo)).DistinctBy(letter => letter.TracingNo))
        {
            var company = await companies.ResolveAsync(letter.Symbol, cancellationToken);
            var publication = company.Resolution switch
            {
                MonthlyReportCompanyResolution.Eligible => MonthlyReportPublication.Discovered(
                    letter.TracingNo, letter.Symbol, letter.CompanyName, company.ExternalCompanyId!, letter.Period,
                    letter.IsCorrection, letter.PublishedAtUtc, now, TimeSpan.FromMinutes(options.GraceMinutes)),
                MonthlyReportCompanyResolution.NotEligible => MonthlyReportPublication.NotFetchable(
                    letter.TracingNo, letter.Symbol, letter.CompanyName, company.ExternalCompanyId, letter.Period,
                    letter.IsCorrection, letter.PublishedAtUtc, MonthlyReportPublicationStatus.NotEligible),
                _ => MonthlyReportPublication.NotFetchable(
                    letter.TracingNo, letter.Symbol, letter.CompanyName, null, letter.Period,
                    letter.IsCorrection, letter.PublishedAtUtc, MonthlyReportPublicationStatus.Unresolved)
            };

            if (!await letters.TryAddAsync(publication, now, cancellationToken)) continue;
            counts.LettersAdded++;
            if (publication.Status == MonthlyReportPublicationStatus.Unresolved) counts.Unresolved++;
            if (publication.Status == MonthlyReportPublicationStatus.NotEligible) counts.NotEligible++;
        }
    }

    // ── 2. Due letters ──────────────────────────────────────────────────────

    private async Task CheckDueLettersAsync(Counts counts, CancellationToken cancellationToken)
    {
        var due = await letters.GetDueAsync(clock.GetUtcNow(), options.MaxFetchesPerPass * 5, cancellationToken);
        var fetchedCompanies = new HashSet<string>(StringComparer.Ordinal);
        var giveUpAfter = TimeSpan.FromHours(options.GiveUpAfterHours);
        foreach (var letter in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await probe.HasReportAsync(letter, cancellationToken))
            {
                letter.MarkAlreadyStored();
                await letters.SaveAsync(letter, clock.GetUtcNow(), cancellationToken);
                counts.AlreadyStored++;
                continue;
            }

            // One provider call per company and pass; the budget bounds the provider load.
            if (counts.FetchCalls >= options.MaxFetchesPerPass || !fetchedCompanies.Add(letter.ExternalCompanyId!)) continue;

            counts.FetchCalls++;
            string? error;
            try
            {
                error = await fetcher.FetchAsync(letter.ExternalCompanyId!, letter.Period, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                error = exception.GetType().Name + ": " + exception.Message;
            }

            if (await probe.HasReportAsync(letter, cancellationToken))
            {
                letter.MarkFetched();
                counts.Fetched++;
            }
            else
            {
                letter.RecordMiss(clock.GetUtcNow(), giveUpAfter, error ?? "The provider run completed without the report.");
                if (letter.Status == MonthlyReportPublicationStatus.GaveUp) counts.GaveUp++;
                else counts.Waiting++;
            }

            await letters.SaveAsync(letter, clock.GetUtcNow(), cancellationToken);
        }
    }

    private sealed class Counts
    {
        public int PagesRead;
        public int LettersSeen;
        public int LettersAdded;
        public int Unresolved;
        public int NotEligible;
        public int SkippedTitles;
        public int AlreadyStored;
        public int Fetched;
        public int Waiting;
        public int GaveUp;
        public int FetchCalls;
        public bool ListComplete;
        public string? ListError;

        public MonthlyReportCatchUpResult ToResult(int open, TimeSpan? oldestOpenAge) =>
            new(PagesRead, LettersSeen, LettersAdded, Unresolved, NotEligible, SkippedTitles, AlreadyStored, Fetched,
                Waiting, GaveUp, FetchCalls, ListComplete, ListError, open, oldestOpenAge);
    }
}
