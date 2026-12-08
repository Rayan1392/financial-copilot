using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

public enum CodalFetchStartFailure
{
    None,
    Disabled,
    InvalidRange,
    FundNotFound,
    NoCodalSymbol
}

public sealed record CodalFetchStartResult(CodalFetchRun? Run, bool AlreadyRunning, CodalFetchStartFailure Failure, string? Message = null);

/// <summary>Change 179 «codal-fetch»: what the admin page asks for (start a run, read a run, set a fund's Codal symbol).</summary>
public sealed class CodalFetchAdminUseCases(ICodalFetchStore store, CodalFetchSettings settings, TimeProvider clock)
{
    public const int MaxCodalSymbolLength = 40;

    public async Task<CodalFetchStartResult> StartAsync(Guid? fundId, int monthsBack, string actorId, CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
            return new(null, false, CodalFetchStartFailure.Disabled, "دریافت از کدال روی این سرور خاموش است (CodalFundPortfolio:Enabled).");
        if (monthsBack < 1 || monthsBack > settings.MaxMonthsBack)
            return new(null, false, CodalFetchStartFailure.InvalidRange, $"بازهٔ دریافت باید ۱ تا {settings.MaxMonthsBack} ماه باشد.");
        if (fundId is { } id)
        {
            var fund = (await store.GetFundsAsync(cancellationToken)).FirstOrDefault(item => item.Fund.FundId == id);
            if (fund is null) return new(null, false, CodalFetchStartFailure.FundNotFound, "صندوق پیدا نشد.");
            if (string.IsNullOrWhiteSpace(fund.EffectiveCodalSymbol))
                return new(null, false, CodalFetchStartFailure.NoCodalSymbol, "این صندوق نماد ندارد؛ نماد کدال را در صفحهٔ صندوق وارد کنید.");
        }

        var now = clock.GetUtcNow();
        var (run, created) = await store.QueueAsync(new CodalFetchRun(Guid.NewGuid(), CodalFetchRunStatus.Queued, actorId, fundId, monthsBack,
            now, null, null, null, null, null, 0, 0), cancellationToken);
        return new(run, !created, CodalFetchStartFailure.None);
    }

    public Task<CodalFetchRunView?> GetRunAsync(Guid runId, CancellationToken cancellationToken) => store.GetRunAsync(runId, cancellationToken);

    public Task<CodalFetchRunView?> GetLatestRunAsync(CancellationToken cancellationToken) => store.GetLatestRunAsync(cancellationToken);

    public Task<IReadOnlyList<CodalFund>> GetFundsAsync(CancellationToken cancellationToken) => store.GetFundsAsync(cancellationToken);

    /// <summary>The automatic daily run as it applies: off whenever fetching itself is off.</summary>
    public CodalScheduleSettings GetSchedule() =>
        settings.Enabled ? settings.Schedule : settings.Schedule with { Enabled = false };

    /// <summary>Sets the Codal symbol of a fund (null or blank clears it: the fund's own symbol is used).</summary>
    public async Task<(bool Found, string? Error)> SetCodalSymbolAsync(Guid fundId, string? codalSymbol, CancellationToken cancellationToken)
    {
        var value = string.IsNullOrWhiteSpace(codalSymbol) ? null : codalSymbol.Trim();
        if (value is { Length: > MaxCodalSymbolLength }) return (true, $"نماد کدال حداکثر {MaxCodalSymbolLength} نویسه است.");
        return (await store.SetCodalSymbolAsync(fundId, value, clock.GetUtcNow(), cancellationToken), null);
    }
}

/// <summary>
/// Change 179 «codal-fetch»: one run. Change «codal-fetch-skip-stored»: a run over all funds walks Codal's own list of fund
/// portfolio letters (<see cref="ICodalFundDisclosureSource.ListPortfolioLettersAsync"/>), newest first, down to the run's
/// window or to the previous run's <see cref="CodalStopPoint"/>; a run for one fund searches that fund's Codal symbol. For each
/// letter, <see cref="CodalLetterSkipPolicy"/> decides from the list row alone whether any request is needed: a fund and
/// period already stored is skipped (<see cref="CodalFetchOutcome.AlreadyStored"/>), a correction is read once. A letter that
/// is read has its workbooks routed to funds (<see cref="CodalAttachmentFundResolver"/>), a fund Codal names but Sapio does
/// not have is registered (owner's answer (a)), and each workbook is imported through the same preview and confirm as a
/// manual upload. BUG-104: a page, letter or file Codal does not give is recorded as an unsettled row and the run goes on
/// (ending <see cref="CodalFetchRunStatus.PartialSuccess"/>). Stops on a Codal block, on
/// <see cref="CodalFetchSettings.MaxConsecutiveSourceFailures"/> failures in a row, on the attachment cap and on the time budget.
/// </summary>
public sealed class CodalFetchRunner(
    ICodalFundDisclosureSource source,
    ICodalFetchStore store,
    IPreviewFundPortfolioImportUseCase preview,
    IConfirmFundPortfolioImportUseCase confirm,
    CodalFetchSettings settings,
    TimeProvider clock,
    ICodalFundUnitCatalog fundUnits,
    IFundWorkbookTextReader workbookText)
{
    /// <summary>BUG-127: at most this many texts of a workbook are searched for its sub-fund symbol.</summary>
    public const int MaxWorkbookTexts = 20_000;

    private const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string XlsContentType = "application/vnd.ms-excel";

    /// <summary>The Codal symbol shown for a failed page of the market-wide list.</summary>
    public const string ListSymbol = "فهرست کدال";

    /// <summary>The state of one run while it executes.</summary>
    private sealed class RunState(CodalFetchRun run, List<CodalFund> funds, DateTimeOffset deadline)
    {
        public CodalFetchRun Run { get; } = run;
        public List<CodalFund> Funds { get; } = funds;
        public DateTimeOffset Deadline { get; } = deadline;
        public int Letters { get; set; }
        public int Attachments { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public int Streak { get; set; }
        public int Pages { get; set; }
        public CodalSourceException? LastFailure { get; set; }
        /// <summary>The oldest publish key of a letter with a failed item: the next run must walk back to it.</summary>
        public string? OldestFailedKey { get; set; }
        /// <summary>A list page failed: what it held is unknown, so the stop point is not moved.</summary>
        public bool ListIncomplete { get; set; }
        /// <summary>BUG-127: the catalog's fund units, read once per run when an umbrella letter needs them.</summary>
        public IReadOnlyList<FundInstrumentRef>? FundUnits { get; set; }

        public IReadOnlyList<CodalFund> InScope =>
            Run.FundId is { } only ? Funds.Where(fund => fund.Fund.FundId == only).ToArray() : Funds;
    }

    /// <summary>How a step ended: go on, or stop the run with this status.</summary>
    private readonly record struct Step(CodalFetchRunStatus? Stop)
    {
        public static readonly Step Next = new(null);
    }

    public async Task<CodalFetchRunStatus> ExecuteAsync(CodalFetchRun run, CancellationToken cancellationToken)
    {
        var started = clock.GetUtcNow();
        var state = new RunState(run, (await store.GetFundsAsync(cancellationToken)).ToList(), started + settings.RunBudget);
        try
        {
            // A run of N months looks at letters published from N months before this month: the portfolio of month M is
            // published in month M+1 (Codal's deadline is 10 days).
            var fromMonth = CodalJalali.MonthKey(started) - run.MonthsBack;
            var step = run.FundId is null
                ? await WalkListAsync(state, fromMonth, cancellationToken)
                : await SearchSymbolsAsync(state, fromMonth, cancellationToken);
            if (step.Stop is { } stopped) return stopped;

            var skipped = state.Skipped == 0 ? null : $"{state.Skipped} اطلاعیه از قبل دریافت شده بود و از کدال پرسیده نشد.";
            return state.Failed == 0
                ? await StopAsync(state, CodalFetchRunStatus.Succeeded, skipped, cancellationToken)
                : await StopAsync(state, CodalFetchRunStatus.PartialSuccess,
                    $"{state.Failed} مورد از کدال دریافت نشد (در جدول زیر)؛ اجرای بعدی همان‌ها را دوباره امتحان می‌کند." +
                    (skipped is null ? string.Empty : " " + skipped), cancellationToken);
        }
        catch (CodalSourceException exception) when (IsStop(exception))
        {
            return await StopAsync(state, CodalFetchRunStatus.Failed,
                $"کدال درخواست‌ها را رد کرد (ضدربات یا محدودیت)؛ اجرا متوقف شد و اجرای بعدی از همین‌جا ادامه می‌دهد. بارگذاری دستی کار می‌کند. ({exception.Message})",
                CancellationToken.None);
        }
    }

    /// <summary>
    /// Change «codal-fetch-skip-stored»: all funds. Pages Codal's portfolio list newest first until a letter is older than
    /// the window, or than the previous stop point when that one covers the window; then saves the new stop point.
    /// </summary>
    private async Task<Step> WalkListAsync(RunState state, int fromMonth, CancellationToken cancellationToken)
    {
        var previous = await store.GetStopPointAsync(cancellationToken);
        var stopAt = previous is { } point && point.CoversFromMonth <= fromMonth ? point : null;
        string? newest = null;
        for (var page = 1; ; page++)
        {
            await Progress(state, null, null, cancellationToken);
            if (clock.GetUtcNow() > state.Deadline) return await BudgetAsync(state, cancellationToken);
            CodalLetterPage result;
            try
            {
                result = await source.ListPortfolioLettersAsync(page, cancellationToken);
                state.Streak = 0;
                state.Pages++;
            }
            catch (CodalSourceException exception)
            {
                state.ListIncomplete = true;
                var step = await FailedAsync(state, ListFailure(state.Run, page, exception), exception, cancellationToken);
                if (step.Stop is not null) return step;
                // The next page may still be read; a failure on page N leaves pages N+1… in place.
                if (page >= settings.MaxListPages) break;
                continue;
            }

            var inRange = new List<CodalPortfolioLetter>();
            var end = false;
            foreach (var letter in result.Letters)
            {
                var key = CodalJalali.PublishKey(letter.PublishedJalali);
                if (key is null) continue;
                if (CodalJalali.MonthKeyOf(key) < fromMonth ||
                    (stopAt is not null && string.CompareOrdinal(key, stopAt.PublishedKey) < 0))
                {
                    end = true;
                    break;
                }

                newest ??= key;
                inRange.Add(letter);
            }

            var history = await HistoryAsync(state, inRange, cancellationToken);
            foreach (var letter in inRange)
            {
                var step = await LetterAsync(state, letter, history, settled: null, cancellationToken);
                if (step.Stop is not null) return step;
            }

            await RenewAsync(state, cancellationToken);
            if (end || page >= result.PageCount || result.Letters.Count == 0 || page >= settings.MaxListPages) break;
        }

        // Everything from the window (or the old stop point) up to the newest letter was handled, except the failed items:
        // the next run walks back to the oldest of those.
        if (!state.ListIncomplete && (state.OldestFailedKey ?? newest ?? stopAt?.PublishedKey) is { } stopKey)
            await store.SetStopPointAsync(state.Run.Id, new CodalStopPoint(stopKey, stopAt?.CoversFromMonth ?? fromMonth), cancellationToken);
        await Progress(state, null, null, cancellationToken);
        return Step.Next;
    }

    /// <summary>One fund: the letters of its Codal symbol (one search instead of paging the whole market).</summary>
    private async Task<Step> SearchSymbolsAsync(RunState state, int fromMonth, CancellationToken cancellationToken)
    {
        var symbols = state.InScope.Select(fund => fund.EffectiveCodalSymbol).Where(symbol => !string.IsNullOrWhiteSpace(symbol))
            .Select(symbol => symbol!.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        for (var done = 0; done < symbols.Length; done++)
        {
            var symbol = symbols[done];
            await store.MarkProgressAsync(state.Run.Id, new CodalFetchProgress(symbol, null, symbols.Length, done), cancellationToken);
            IReadOnlyList<CodalPortfolioLetter> found;
            try
            {
                found = await source.FindPortfolioLettersAsync(symbol, fromMonth, cancellationToken);
                state.Streak = 0;
            }
            catch (CodalSourceException exception)
            {
                var step = await FailedAsync(state, SymbolFailure(state.Run, symbol, state.InScope, exception), exception, cancellationToken);
                if (step.Stop is not null) return step;
                continue;
            }

            var history = await HistoryAsync(state, found, cancellationToken);
            var settled = await store.GetSettledKeysAsync(found.Select(letter => letter.TracingNo).ToArray(), cancellationToken);
            foreach (var letter in found)
            {
                var step = await LetterAsync(state, letter, history, settled, cancellationToken, symbols.Length, done);
                if (step.Stop is not null) return step;
            }
        }

        await store.MarkProgressAsync(state.Run.Id, new CodalFetchProgress(null, null, symbols.Length, symbols.Length), cancellationToken);
        return Step.Next;
    }

    private async Task<CodalLetterHistory> HistoryAsync(RunState state, IReadOnlyCollection<CodalPortfolioLetter> letters, CancellationToken cancellationToken)
    {
        if (letters.Count == 0) return new([], new HashSet<(long, Guid)>(), new HashSet<long>());
        var fundIds = letters.SelectMany(letter => CodalLetterSkipPolicy.FundsOf(letter.CodalSymbol, state.InScope))
            .Select(fund => fund.Fund.FundId).Distinct().ToArray();
        var periodEnds = letters.Select(letter => CodalJalali.ToDate(letter.PeriodEndJalali)).OfType<DateOnly>().Distinct().ToArray();
        return await store.GetLetterHistoryAsync(fundIds, periodEnds, letters.Select(letter => letter.TracingNo).ToArray(), cancellationToken);
    }

    /// <summary>One letter: skipped from the list row alone, or read, its workbooks imported.</summary>
    private async Task<Step> LetterAsync(
        RunState state,
        CodalPortfolioLetter letter,
        CodalLetterHistory history,
        IReadOnlySet<string>? settled,
        CancellationToken cancellationToken,
        int symbolsTotal = 0,
        int symbolsDone = 0)
    {
        var run = state.Run;
        if (clock.GetUtcNow() > state.Deadline) return await BudgetAsync(state, cancellationToken);
        var fundsOfLetter = CodalLetterSkipPolicy.FundsOf(letter.CodalSymbol, state.InScope);
        if (CodalLetterSkipPolicy.Decide(letter, fundsOfLetter, history) == CodalLetterDecision.Skip)
        {
            state.Skipped++;
            await store.AddItemAsync(AlreadyStoredItem(run, letter, fundsOfLetter), cancellationToken);
            return Step.Next;
        }

        state.Letters++;
        await store.MarkProgressAsync(run.Id, new CodalFetchProgress(letter.CodalSymbol, letter.PeriodEndJalali, symbolsTotal, symbolsDone, state.Pages), cancellationToken);
        CodalAttachment[] files;
        try
        {
            files = (await source.GetAttachmentsAsync(letter, cancellationToken)).Where(file => file.IsWorkbook).ToArray();
            state.Streak = 0;
        }
        catch (CodalSourceException exception)
        {
            MarkFailedLetter(state, letter);
            var step = await FailedAsync(state, LetterFailure(run, letter, state.InScope, exception), exception, cancellationToken);
            if (step.Stop is null) await RenewAsync(state, cancellationToken);
            return step;
        }

        settled ??= await store.GetSettledKeysAsync([letter.TracingNo], cancellationToken);
        Dictionary<string, PlannedWorkbook>? plan = null;
        foreach (var attachment in files)
        {
            if (settled.Contains(Key(letter.TracingNo, attachment.AttachmentId))) continue;
            if (state.Attachments >= settings.MaxAttachmentsPerRun)
                return new(await StopAsync(state, CodalFetchRunStatus.Failed,
                    $"سقف {settings.MaxAttachmentsPerRun} فایل در یک اجرا؛ اجرای بعدی ادامه می‌دهد.", cancellationToken));
            if (files.Length > 1 && plan is null)
            {
                var (planned, planStep) = await PlanLetterAsync(state, letter, files, settled, history, cancellationToken);
                if (planStep.Stop is not null) return planStep;
                plan = planned;
            }

            PlannedWorkbook? workbook = null;
            if (plan is not null && (!plan.TryGetValue(attachment.AttachmentId, out workbook) || workbook.Done)) continue;
            state.Attachments++;
            var match = workbook?.Match ?? CodalAttachmentFundResolver.Resolve(attachment, letter, files.Length, state.Funds);
            // A one-fund run handles only that fund's workbooks of a shared (umbrella) letter.
            if (run.FundId is { } scoped && match.Fund?.FundId != scoped) continue;
            var (item, failure) = await ImportAsync(state, letter, attachment, match, cancellationToken, workbook?.File, workbook?.ReviewMessage);
            await store.AddItemAsync(item, cancellationToken);
            if (item.FundId is { } fundId && CodalFetchOutcomes.IsSettled(item.Outcome) && CodalJalali.ToDate(letter.PeriodEndJalali) is { } periodEnd)
                history.ActivePeriods.Add((fundId, periodEnd));
            if (plan is not null && item.FundId is { } subFundId && CodalFetchOutcomes.IsSettled(item.Outcome))
                await PublishedUnderAsync(state, subFundId, letter, cancellationToken);
            if (failure is null) continue;

            MarkFailedLetter(state, letter);
            state.Failed++;
            state.LastFailure = failure;
            if (IsStop(failure)) throw failure;
            if (++state.Streak >= settings.MaxConsecutiveSourceFailures) return new(await BreakAsync(state));
        }

        await RenewAsync(state, cancellationToken);
        return Step.Next;
    }

    /// <summary>BUG-127: one workbook of a letter with several, matched before any is imported.</summary>
    private sealed record PlannedWorkbook(CodalFundMatch Match, CodalDownloadedFile? File, string? ReviewMessage, bool Done = false);

    /// <summary>
    /// BUG-127: the open workbooks of a letter with several, matched together. Each description is read
    /// (<see cref="CodalDescriptionSymbol"/>); a workbook whose description names nothing, or names what another's also
    /// names, is downloaded (once: the import uses the same bytes) and its text read (<see cref="CodalWorkbookSymbols"/>);
    /// then <see cref="CodalLetterAssignment"/> gives each file at most one symbol. A failed download is recorded like any
    /// other and the file left out; the run stops on a block or when the breaker trips.
    /// </summary>
    private async Task<(Dictionary<string, PlannedWorkbook> Plan, Step Step)> PlanLetterAsync(
        RunState state,
        CodalPortfolioLetter letter,
        IReadOnlyList<CodalAttachment> files,
        IReadOnlySet<string> settled,
        CodalLetterHistory history,
        CancellationToken cancellationToken)
    {
        state.FundUnits ??= await fundUnits.GetFundUnitsAsync(cancellationToken);
        var candidates = CodalUmbrella.Candidates(letter, state.Funds, state.FundUnits);
        var open = files.Select((file, index) => (File: file, Position: index + 1))
            .Where(entry => !settled.Contains(Key(letter.TracingNo, entry.File.AttachmentId))).ToArray();
        var described = open.ToDictionary(entry => entry.File.AttachmentId, entry => CodalDescriptionSymbol.Find(entry.File.Description, candidates));
        var descriptionCounts = described.Values.OfType<string>().GroupBy(CodalSubFundText.Key).ToDictionary(group => group.Key, group => group.Count());

        var plan = new Dictionary<string, PlannedWorkbook>(StringComparer.Ordinal);
        var downloaded = new Dictionary<string, CodalDownloadedFile>(StringComparer.Ordinal);
        var clues = new List<CodalWorkbookClue>();
        foreach (var (file, position) in open)
        {
            var named = described[file.AttachmentId];
            IReadOnlySet<string>? textSymbols = null;
            if (named is null || descriptionCounts[CodalSubFundText.Key(named)] > 1)
            {
                try
                {
                    var content = await source.DownloadAsync(file, cancellationToken);
                    downloaded[file.AttachmentId] = content;
                    textSymbols = CodalWorkbookSymbols.Find(workbookText.ReadTexts(content.Content, MaxWorkbookTexts), candidates);
                }
                catch (CodalSourceException exception)
                {
                    plan[file.AttachmentId] = new PlannedWorkbook(new CodalFundMatch(CodalFundResolution.NotDetected, null, named), null, null, Done: true);
                    state.Attachments++;
                    MarkFailedLetter(state, letter);
                    var step = await FailedAsync(state,
                        new CodalFetchItem(Guid.NewGuid(), state.Run.Id, letter.TracingNo, file.AttachmentId, letter.CodalSymbol, file.Description,
                            letter.PeriodEndJalali, letter.IsCorrection, null, named, CodalFetchOutcome.DownloadFailed, Reason(exception),
                            null, null, null, letter.LetterUrl, clock.GetUtcNow()),
                        exception, cancellationToken);
                    if (step.Stop is not null) return (plan, step);
                    continue;
                }
            }

            clues.Add(new CodalWorkbookClue(file.AttachmentId, position, named, textSymbols));
        }

        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fund in state.Funds.Where(fund => history.SettledLetterFunds.Contains((letter.TracingNo, fund.Fund.FundId))))
        {
            if (CodalSubFundText.Key(fund.Fund.Symbol) is { Length: > 0 } symbol) taken.Add(symbol);
            foreach (var alias in fund.Fund.Aliases) taken.Add(CodalSubFundText.Key(alias));
        }

        foreach (var assignment in CodalLetterAssignment.Assign(clues, taken))
        {
            var match = assignment.Symbol is { } symbol
                ? CodalAttachmentFundResolver.ByNamedSymbol(symbol, state.Funds)
                : new CodalFundMatch(CodalFundResolution.NotDetected, null, null);
            plan[assignment.AttachmentId] = new PlannedWorkbook(match, downloaded.GetValueOrDefault(assignment.AttachmentId), assignment.ReviewMessage);
        }

        return (plan, Step.Next);
    }

    /// <summary>Records a source failure; stops on a block, and when the breaker trips (that many in a row, no success between).</summary>
    private async Task<Step> FailedAsync(RunState state, CodalFetchItem item, CodalSourceException exception, CancellationToken cancellationToken)
    {
        await store.AddItemAsync(item, cancellationToken);
        state.Failed++;
        state.LastFailure = exception;
        if (IsStop(exception)) throw exception;
        return ++state.Streak >= settings.MaxConsecutiveSourceFailures ? new(await BreakAsync(state)) : Step.Next;
    }

    private static void MarkFailedLetter(RunState state, CodalPortfolioLetter letter)
    {
        if (CodalJalali.PublishKey(letter.PublishedJalali) is not { } key) return;
        if (state.OldestFailedKey is null || string.CompareOrdinal(key, state.OldestFailedKey) < 0) state.OldestFailedKey = key;
    }

    private Task Progress(RunState state, string? symbol, string? period, CancellationToken cancellationToken) =>
        store.MarkProgressAsync(state.Run.Id, new CodalFetchProgress(symbol, period, 0, 0, state.Pages), cancellationToken);

    private Task RenewAsync(RunState state, CancellationToken cancellationToken) =>
        store.RenewLeaseAsync(state.Run.Id, clock.GetUtcNow() + settings.Lease, state.Letters, state.Attachments, cancellationToken);

    private async Task<Step> BudgetAsync(RunState state, CancellationToken cancellationToken) =>
        new(await StopAsync(state, CodalFetchRunStatus.Failed, "زمان مجاز اجرا تمام شد؛ اجرای بعدی از همین‌جا ادامه می‌دهد.", cancellationToken));

    private Task<CodalFetchRunStatus> BreakAsync(RunState state) =>
        StopAsync(state, CodalFetchRunStatus.Failed,
            $"{settings.MaxConsecutiveSourceFailures} خطای پشت‌سرهم از کدال؛ اجرا متوقف شد و بعداً دوباره امتحان کنید. ({state.LastFailure?.Message})",
            CancellationToken.None);

    /// <summary>A block (403, 429, «IsAttacker», a verification page that outlasted the cool-downs) stops the run: going on would deepen it.</summary>
    private static bool IsStop(CodalSourceException exception) => exception.Failure is CodalSourceFailure.Blocked or CodalSourceFailure.Throttled;

    /// <summary>Why Codal did not give us the item, for the admin table and the log.</summary>
    public static string Reason(CodalSourceException exception) => exception.Failure switch
    {
        CodalSourceFailure.Blocked => $"کدال درخواست را رد کرد (ضدربات یا محدودیت). ({exception.Message})",
        CodalSourceFailure.Throttled => $"کدال به‌جای پاسخ صفحهٔ «تأیید کاربر» داد. ({exception.Message})",
        CodalSourceFailure.Unavailable => $"کدال پاسخ نداد. ({exception.Message})",
        CodalSourceFailure.InvalidFile => exception.Message,
        _ => $"پاسخ کدال شکل مورد انتظار را نداشت. ({exception.Message})"
    };

    private CodalFetchItem ListFailure(CodalFetchRun run, int page, CodalSourceException exception) =>
        new(Guid.NewGuid(), run.Id, 0, string.Empty, ListSymbol, $"صفحهٔ {page} فهرست گزارش‌های پورتفوی کدال", string.Empty, false,
            null, null, CodalFetchOutcome.LettersUnavailable, Reason(exception), null, null, null, null, clock.GetUtcNow());

    private CodalFetchItem SymbolFailure(CodalFetchRun run, string codalSymbol, IReadOnlyList<CodalFund> inScope, CodalSourceException exception)
    {
        var (fundId, fundSymbol) = FundsOf(CodalLetterSkipPolicy.FundsOf(codalSymbol, inScope));
        return new(Guid.NewGuid(), run.Id, 0, string.Empty, codalSymbol, $"فهرست اطلاعیه‌های «{codalSymbol}»", string.Empty, false,
            fundId, fundSymbol, CodalFetchOutcome.LettersUnavailable, Reason(exception), null, null, null, null, clock.GetUtcNow());
    }

    private CodalFetchItem LetterFailure(CodalFetchRun run, CodalPortfolioLetter letter, IReadOnlyList<CodalFund> inScope, CodalSourceException exception)
    {
        var (fundId, fundSymbol) = FundsOf(CodalLetterSkipPolicy.FundsOf(letter.CodalSymbol, inScope));
        return new(Guid.NewGuid(), run.Id, letter.TracingNo, string.Empty, letter.CodalSymbol, letter.Title, letter.PeriodEndJalali,
            letter.IsCorrection, fundId, fundSymbol, CodalFetchOutcome.AttachmentsUnavailable, Reason(exception), null, null, null,
            letter.LetterUrl, clock.GetUtcNow());
    }

    private CodalFetchItem AlreadyStoredItem(CodalFetchRun run, CodalPortfolioLetter letter, IReadOnlyList<CodalFund> fundsOfLetter)
    {
        var (fundId, fundSymbol) = FundsOf(fundsOfLetter);
        return new(Guid.NewGuid(), run.Id, letter.TracingNo, string.Empty, letter.CodalSymbol, letter.Title, letter.PeriodEndJalali,
            letter.IsCorrection, fundId, fundSymbol, CodalFetchOutcome.AlreadyStored,
            letter.IsCorrection ? "این اصلاحیه قبلاً دریافت شده است." : $"گزارش {letter.PeriodEndJalali} قبلاً ثبت شده است.",
            null, null, null, letter.LetterUrl, clock.GetUtcNow());
    }

    /// <summary>The fund (one) or funds (an umbrella symbol) published under a Codal symbol, before the workbooks name them.</summary>
    private static (Guid? FundId, string? FundSymbol) FundsOf(IReadOnlyList<CodalFund> funds) => funds.Count switch
    {
        0 => (null, null),
        1 => (funds[0].Fund.FundId, funds[0].Fund.Symbol),
        _ => (null, string.Join("، ", funds.Select(fund => fund.Fund.Symbol)))
    };

    /// <summary>The row for one workbook, and the Codal failure when the download failed (the caller counts it and may stop).</summary>
    private async Task<(CodalFetchItem Item, CodalSourceException? Failure)> ImportAsync(
        RunState state,
        CodalPortfolioLetter letter,
        CodalAttachment attachment,
        CodalFundMatch match,
        CancellationToken cancellationToken,
        CodalDownloadedFile? downloaded = null,
        string? reviewMessage = null)
    {
        var run = state.Run;
        CodalFetchItem Item(CodalFetchOutcome outcome, string? message, Guid? fundId, string? fundSymbol, Guid? reportId = null, int? revision = null, int? unresolved = null) =>
            new(Guid.NewGuid(), run.Id, letter.TracingNo, attachment.AttachmentId, letter.CodalSymbol, attachment.Description,
                letter.PeriodEndJalali, letter.IsCorrection, fundId, fundSymbol, outcome, message,
                reportId, revision, unresolved, letter.LetterUrl, clock.GetUtcNow());
        var namedSymbol = match.Fund?.Symbol ?? match.NamedSymbol;

        // Change «codal-fetch-skip-stored»: a fund Codal names but Sapio does not have is registered (owner's answer (a));
        // a one-fund run never registers.
        var register = match.Resolution == CodalFundResolution.NotRegistered && run.FundId is null && !string.IsNullOrWhiteSpace(match.NamedSymbol);
        if (match.Resolution == CodalFundResolution.NotRegistered && !register)
            return (Item(CodalFetchOutcome.FundNotRegistered,
                $"صندوقی با نماد «{match.NamedSymbol}» ثبت نشده است؛ پس از ثبت صندوق، اجرای بعدی این فایل را می‌گیرد.", null, namedSymbol), null);
        if (match.Resolution == CodalFundResolution.NotDetected)
            return (Item(CodalFetchOutcome.FundNotDetected, reviewMessage ?? (match.NamedSymbol is null
                ? "شرح پیوست نماد صندوق را ندارد و اطلاعیه چند فایل دارد."
                : $"نماد «{match.NamedSymbol}» به بیش از یک صندوق می‌خورد."), null, namedSymbol), null);

        CodalDownloadedFile file;
        try
        {
            file = downloaded ?? await source.DownloadAsync(attachment, cancellationToken);
        }
        catch (CodalSourceException exception)
        {
            return (Item(CodalFetchOutcome.DownloadFailed, Reason(exception), match.Fund?.FundId, namedSymbol), exception);
        }

        var (fileName, contentType) = ImportName(file, letter.TracingNo, attachment.AttachmentId);
        var previewed = await preview.ExecuteAsync(file.Content, fileName, contentType, run.RequestedBy, cancellationToken);
        if (previewed.Preview is not { } p) return (Item(CodalFetchOutcome.ImportRefused, previewed.Message, match.Fund?.FundId, namedSymbol), null);
        if (p.AlreadyImported is { } stored)
            return (Item(CodalFetchOutcome.AlreadyImported, "همین فایل قبلاً ثبت شده است.", stored.FundId, namedSymbol, stored.ReportId, stored.Revision), null);
        if (!p.CanConfirm) return (Item(CodalFetchOutcome.ImportRefused, "گزارش خطای مانع ثبت دارد.", match.Fund?.FundId, namedSymbol), null);

        // A sub-fund of an umbrella letter has the umbrella's company name: only the letter's own fund takes it.
        var ownSymbol = CodalAttachmentFundResolver.Key(match.NamedSymbol) == CodalAttachmentFundResolver.Key(letter.CodalSymbol);
        var confirmed = await confirm.ExecuteAsync(new FundImportConfirmRequest(p.PreviewId, match.Fund?.FundId, null, [],
            ReplaceExisting: letter.IsCorrection, run.RequestedBy, $"codal-fetch:{run.Id:N}",
            register ? new FundImportCodalFund(match.NamedSymbol!, ownSymbol ? letter.CompanyName : null, letter.CodalSymbol) : null), cancellationToken);
        if (register && confirmed.Failure == FundImportFailure.None && confirmed.FundId is { } newFundId)
            await RegisteredAsync(state, newFundId, letter, cancellationToken);
        var fundId = confirmed.FundId ?? match.Fund?.FundId;
        return (confirmed.Failure switch
        {
            FundImportFailure.None => Item(confirmed.Outcome switch
                {
                    FundImportOutcome.Replaced => CodalFetchOutcome.Replaced,
                    FundImportOutcome.AlreadyImported => CodalFetchOutcome.AlreadyImported,
                    _ => CodalFetchOutcome.Imported
                }, register ? "صندوق از روی کدال ثبت شد." : null, fundId, namedSymbol, confirmed.ReportId, confirmed.Revision, confirmed.UnresolvedCount),
            FundImportFailure.MonthExists => Item(CodalFetchOutcome.MonthExists,
                $"گزارش {letter.PeriodEndJalali} این صندوق ثبت شده است و این اطلاعیه اصلاحیه نیست.", fundId, namedSymbol),
            _ => Item(register ? CodalFetchOutcome.FundNotRegistered : CodalFetchOutcome.ImportRefused,
                register ? $"ثبت خودکار صندوق «{match.NamedSymbol}» نشد: {confirmed.Message}" : confirmed.Message, fundId, namedSymbol)
        }, null);
    }

    /// <summary>
    /// BUG-127: a sub-fund found in an umbrella letter is published under the letter's Codal symbol; recorded once, so the
    /// skip policy counts it among the letter's funds and a one-fund run searches the right symbol.
    /// </summary>
    private async Task PublishedUnderAsync(RunState state, Guid fundId, CodalPortfolioLetter letter, CancellationToken cancellationToken)
    {
        var index = state.Funds.FindIndex(fund => fund.Fund.FundId == fundId);
        if (index < 0) return;
        var codalSymbol = letter.CodalSymbol.Trim();
        if (CodalSubFundText.Key(state.Funds[index].EffectiveCodalSymbol) == CodalSubFundText.Key(codalSymbol)) return;
        await store.SetCodalSymbolAsync(fundId, codalSymbol, clock.GetUtcNow(), cancellationToken);
        state.Funds[index] = state.Funds[index] with { CodalSymbol = codalSymbol };
    }

    /// <summary>A fund registered from Codal: published under the letter's Codal symbol (kept when it differs from its own).</summary>
    private async Task RegisteredAsync(RunState state, Guid fundId, CodalPortfolioLetter letter, CancellationToken cancellationToken)
    {
        if (state.Funds.Any(fund => fund.Fund.FundId == fundId)) return;
        var funds = await store.GetFundsAsync(cancellationToken);
        if (funds.FirstOrDefault(fund => fund.Fund.FundId == fundId) is not { } registered) return;
        var codalSymbol = letter.CodalSymbol.Trim();
        if (CodalAttachmentFundResolver.Key(registered.Fund.Symbol) != CodalAttachmentFundResolver.Key(codalSymbol))
        {
            await store.SetCodalSymbolAsync(fundId, codalSymbol, clock.GetUtcNow(), cancellationToken);
            registered = registered with { CodalSymbol = codalSymbol };
        }

        state.Funds.Add(registered);
    }

    private async Task<CodalFetchRunStatus> StopAsync(RunState state, CodalFetchRunStatus status, string? message, CancellationToken cancellationToken)
    {
        await store.FinishAsync(state.Run.Id, status, message, clock.GetUtcNow(), state.Letters, state.Attachments, cancellationToken);
        return status;
    }

    public static string Key(long tracingNo, string attachmentId) => $"{tracingNo}:{attachmentId}";

    /// <summary>BUG-116: the stored name carries the extension of the content (.xlsx or .xls), whatever Codal called the file.</summary>
    public static (string FileName, string ContentType) ImportName(CodalDownloadedFile file, long tracingNo, string attachmentId)
    {
        var extension = FundWorkbookFormat.Extension(file.Content) ?? ".xlsx";
        var fileName = Path.GetExtension(file.FileName).Equals(extension, StringComparison.OrdinalIgnoreCase)
            ? file.FileName
            : $"codal-{tracingNo}-{attachmentId}{extension}";
        return (fileName, extension == ".xls" ? XlsContentType : WorkbookContentType);
    }
}

/// <summary>Change 179 «codal-fetch»: what the worker does on each cycle (recover, then run the oldest queued run).</summary>
public sealed class CodalFetchCycle(ICodalFetchStore store, CodalFetchRunner runner, CodalFetchSettings settings, TimeProvider clock)
{
    public Task<int> RecoverAsync(CancellationToken cancellationToken) => store.AbandonExpiredAsync(clock.GetUtcNow(), cancellationToken);

    /// <summary>
    /// Change «codal-fetch-schedule»: queues the automatic run for all funds when <see cref="CodalFetchSchedule.IsDue"/>.
    /// Returns the queued run, or null when it is not due or another run is still queued or running (a later cycle retries).
    /// </summary>
    public async Task<CodalFetchRun?> QueueScheduledIfDueAsync(CancellationToken cancellationToken)
    {
        if (!settings.Enabled || !settings.Schedule.Enabled) return null;
        var now = clock.GetUtcNow();
        var last = await store.GetLastRunCreatedAtAsync(CodalFetchSchedule.Requester, cancellationToken);
        if (!CodalFetchSchedule.IsDue(settings.Schedule, now, last)) return null;
        var (run, created) = await store.QueueAsync(new CodalFetchRun(Guid.NewGuid(), CodalFetchRunStatus.Queued, CodalFetchSchedule.Requester,
            null, CodalFetchSchedule.MonthsBack, now, null, null, null, null, null, 0, 0), cancellationToken);
        return created ? run : null;
    }

    /// <summary>The run it executed and how it ended, or null when nothing was queued.</summary>
    public async Task<(CodalFetchRun Run, CodalFetchRunStatus Status)?> RunQueuedAsync(string owner, CancellationToken cancellationToken)
    {
        if (!settings.Enabled) return null;
        var run = await store.ClaimQueuedAsync(owner, clock.GetUtcNow(), settings.Lease, cancellationToken);
        if (run is null) return null;
        return (run, await runner.ExecuteAsync(run, cancellationToken));
    }
}
