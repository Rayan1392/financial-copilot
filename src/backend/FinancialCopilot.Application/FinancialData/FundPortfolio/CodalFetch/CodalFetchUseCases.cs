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
/// Change 179 «codal-fetch»: one run. For each Codal symbol of the funds in scope it lists the portfolio letters of the last
/// months (oldest first, so a correction comes after the letter it corrects), finds the fund of each workbook
/// (<see cref="CodalAttachmentFundResolver"/>), and imports it through the same preview and confirm as a manual upload,
/// for that fund. Attachments settled by an earlier run are skipped; a correction replaces the month, anything else that
/// finds the month stored is skipped. BUG-104: a symbol, letter or file Codal does not give is recorded as an unsettled row
/// and the run goes on (ending <see cref="CodalFetchRunStatus.PartialSuccess"/>). Stops on a Codal block, on
/// <see cref="CodalFetchSettings.MaxConsecutiveSourceFailures"/> failures in a row, on the attachment cap and on the time budget.
/// </summary>
public sealed class CodalFetchRunner(
    ICodalFundDisclosureSource source,
    ICodalFetchStore store,
    IPreviewFundPortfolioImportUseCase preview,
    IConfirmFundPortfolioImportUseCase confirm,
    CodalFetchSettings settings,
    TimeProvider clock)
{
    private const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<CodalFetchRunStatus> ExecuteAsync(CodalFetchRun run, CancellationToken cancellationToken)
    {
        var started = clock.GetUtcNow();
        var deadline = started + settings.RunBudget;
        var letters = 0;
        var attachments = 0;
        // BUG-104: one bad symbol, letter or file is recorded (unsettled, so the next run retries it) and the run goes on;
        // only a block, the breaker, the cap and the budget stop it.
        var failed = 0;
        var streak = 0;
        CodalSourceException? lastFailure = null;
        try
        {
            var funds = await store.GetFundsAsync(cancellationToken);
            var inScope = run.FundId is { } only ? funds.Where(fund => fund.Fund.FundId == only).ToArray() : funds.ToArray();
            var symbols = inScope.Select(fund => fund.EffectiveCodalSymbol).Where(symbol => !string.IsNullOrWhiteSpace(symbol))
                .Select(symbol => symbol!.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            // A run of N months looks at letters published from N months before this month: the portfolio of month M is
            // published in month M+1 (Codal's deadline is 10 days).
            var fromMonth = CodalJalali.MonthKey(started) - run.MonthsBack;

            // Records a source failure; true when the breaker trips (that many failures in a row, no success between).
            async Task<bool> FailedAsync(CodalFetchItem item, CodalSourceException exception)
            {
                await store.AddItemAsync(item, cancellationToken);
                failed++;
                lastFailure = exception;
                return ++streak >= settings.MaxConsecutiveSourceFailures;
            }

            for (var done = 0; done < symbols.Length; done++)
            {
                var symbol = symbols[done];
                await store.MarkProgressAsync(run.Id, new CodalFetchProgress(symbol, null, symbols.Length, done), cancellationToken);
                IReadOnlyList<CodalPortfolioLetter> found;
                try
                {
                    found = await source.FindPortfolioLettersAsync(symbol, fromMonth, cancellationToken);
                    streak = 0;
                }
                catch (CodalSourceException exception)
                {
                    var broken = await FailedAsync(SymbolFailure(run, symbol, inScope, exception), exception);
                    if (IsStop(exception)) throw;
                    if (broken) return await BreakAsync(run, letters, attachments);
                    continue;
                }

                var settled = await store.GetSettledKeysAsync(found.Select(letter => letter.TracingNo).ToArray(), cancellationToken);
                foreach (var letter in found)
                {
                    if (clock.GetUtcNow() > deadline) return await StopAsync(run, CodalFetchRunStatus.Failed, "زمان مجاز اجرا تمام شد؛ اجرای بعدی از همین‌جا ادامه می‌دهد.", letters, attachments, cancellationToken);
                    letters++;
                    await store.MarkProgressAsync(run.Id, new CodalFetchProgress(symbol, letter.PeriodEndJalali, symbols.Length, done), cancellationToken);
                    CodalAttachment[] files;
                    try
                    {
                        files = (await source.GetAttachmentsAsync(letter, cancellationToken)).Where(file => file.IsWorkbook).ToArray();
                        streak = 0;
                    }
                    catch (CodalSourceException exception)
                    {
                        var broken = await FailedAsync(LetterFailure(run, letter, inScope, exception), exception);
                        if (IsStop(exception)) throw;
                        if (broken) return await BreakAsync(run, letters, attachments);
                        await store.RenewLeaseAsync(run.Id, clock.GetUtcNow() + settings.Lease, letters, attachments, cancellationToken);
                        continue;
                    }

                    foreach (var attachment in files)
                    {
                        if (settled.Contains(Key(letter.TracingNo, attachment.AttachmentId))) continue;
                        if (attachments >= settings.MaxAttachmentsPerRun)
                            return await StopAsync(run, CodalFetchRunStatus.Failed, $"سقف {settings.MaxAttachmentsPerRun} فایل در یک اجرا؛ اجرای بعدی ادامه می‌دهد.", letters, attachments, cancellationToken);
                        attachments++;
                        var match = CodalAttachmentFundResolver.Resolve(attachment, letter, files.Length, funds);
                        // A one-fund run handles only that fund's workbooks of a shared (umbrella) letter.
                        if (run.FundId is { } scoped && match.Fund?.FundId != scoped) continue;
                        var (item, failure) = await ImportAsync(run, letter, attachment, match, cancellationToken);
                        if (failure is null)
                        {
                            await store.AddItemAsync(item, cancellationToken);
                            continue;
                        }

                        var broken = await FailedAsync(item, failure);
                        if (IsStop(failure)) throw failure;
                        if (broken) return await BreakAsync(run, letters, attachments);
                    }

                    await store.RenewLeaseAsync(run.Id, clock.GetUtcNow() + settings.Lease, letters, attachments, cancellationToken);
                }
            }

            await store.MarkProgressAsync(run.Id, new CodalFetchProgress(null, null, symbols.Length, symbols.Length), cancellationToken);
            return failed == 0
                ? await StopAsync(run, CodalFetchRunStatus.Succeeded, null, letters, attachments, cancellationToken)
                : await StopAsync(run, CodalFetchRunStatus.PartialSuccess,
                    $"{failed} مورد از کدال دریافت نشد (در جدول زیر)؛ اجرای بعدی همان‌ها را دوباره امتحان می‌کند.", letters, attachments, cancellationToken);
        }
        catch (CodalSourceException exception) when (IsStop(exception))
        {
            return await StopAsync(run, CodalFetchRunStatus.Failed,
                $"کدال درخواست‌ها را رد کرد (ضدربات یا محدودیت)؛ اجرا متوقف شد و اجرای بعدی از همین‌جا ادامه می‌دهد. بارگذاری دستی کار می‌کند. ({exception.Message})",
                letters, attachments, CancellationToken.None);
        }

        Task<CodalFetchRunStatus> BreakAsync(CodalFetchRun stopped, int seenLetters, int seenAttachments) =>
            StopAsync(stopped, CodalFetchRunStatus.Failed,
                $"{settings.MaxConsecutiveSourceFailures} خطای پشت‌سرهم از کدال؛ اجرا متوقف شد و بعداً دوباره امتحان کنید. ({lastFailure?.Message})",
                seenLetters, seenAttachments, CancellationToken.None);
    }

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

    private CodalFetchItem SymbolFailure(CodalFetchRun run, string codalSymbol, IReadOnlyList<CodalFund> inScope, CodalSourceException exception)
    {
        var (fundId, fundSymbol) = FundsOf(codalSymbol, inScope);
        return new(Guid.NewGuid(), run.Id, 0, string.Empty, codalSymbol, $"فهرست اطلاعیه‌های «{codalSymbol}»", string.Empty, false,
            fundId, fundSymbol, CodalFetchOutcome.LettersUnavailable, Reason(exception), null, null, null, null, clock.GetUtcNow());
    }

    private CodalFetchItem LetterFailure(CodalFetchRun run, CodalPortfolioLetter letter, IReadOnlyList<CodalFund> inScope, CodalSourceException exception)
    {
        var (fundId, fundSymbol) = FundsOf(letter.CodalSymbol, inScope);
        return new(Guid.NewGuid(), run.Id, letter.TracingNo, string.Empty, letter.CodalSymbol, letter.Title, letter.PeriodEndJalali,
            letter.IsCorrection, fundId, fundSymbol, CodalFetchOutcome.AttachmentsUnavailable, Reason(exception), null, null, null,
            letter.LetterUrl, clock.GetUtcNow());
    }

    /// <summary>The fund (one) or funds (an umbrella symbol) published under a Codal symbol, before the workbooks name them.</summary>
    private static (Guid? FundId, string? FundSymbol) FundsOf(string codalSymbol, IReadOnlyList<CodalFund> inScope)
    {
        var funds = inScope.Where(fund => string.Equals(fund.EffectiveCodalSymbol?.Trim(), codalSymbol, StringComparison.Ordinal)).ToArray();
        return funds.Length switch
        {
            0 => (null, null),
            1 => (funds[0].Fund.FundId, funds[0].Fund.Symbol),
            _ => (null, string.Join("، ", funds.Select(fund => fund.Fund.Symbol)))
        };
    }

    /// <summary>The row for one workbook, and the Codal failure when the download failed (the caller counts it and may stop).</summary>
    private async Task<(CodalFetchItem Item, CodalSourceException? Failure)> ImportAsync(
        CodalFetchRun run,
        CodalPortfolioLetter letter,
        CodalAttachment attachment,
        CodalFundMatch match,
        CancellationToken cancellationToken)
    {
        CodalFetchItem Item(CodalFetchOutcome outcome, string? message, Guid? reportId = null, int? revision = null, int? unresolved = null) =>
            new(Guid.NewGuid(), run.Id, letter.TracingNo, attachment.AttachmentId, letter.CodalSymbol, attachment.Description,
                letter.PeriodEndJalali, letter.IsCorrection, match.Fund?.FundId, match.Fund?.Symbol ?? match.NamedSymbol, outcome, message,
                reportId, revision, unresolved, letter.LetterUrl, clock.GetUtcNow());

        switch (match.Resolution)
        {
            case CodalFundResolution.NotRegistered:
                return (Item(CodalFetchOutcome.FundNotRegistered,
                    $"صندوقی با نماد «{match.NamedSymbol}» ثبت نشده است؛ پس از ثبت صندوق، اجرای بعدی این فایل را می‌گیرد."), null);
            case CodalFundResolution.NotDetected:
                return (Item(CodalFetchOutcome.FundNotDetected, match.NamedSymbol is null
                    ? "شرح پیوست نماد صندوق را ندارد و اطلاعیه چند فایل دارد."
                    : $"نماد «{match.NamedSymbol}» به بیش از یک صندوق می‌خورد."), null);
        }

        CodalDownloadedFile file;
        try
        {
            file = await source.DownloadAsync(attachment, cancellationToken);
        }
        catch (CodalSourceException exception)
        {
            return (Item(CodalFetchOutcome.DownloadFailed, Reason(exception)), exception);
        }

        var fileName = Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? file.FileName
            : $"codal-{letter.TracingNo}-{attachment.AttachmentId}.xlsx";
        var previewed = await preview.ExecuteAsync(file.Content, fileName, WorkbookContentType, run.RequestedBy, cancellationToken);
        if (previewed.Preview is not { } p) return (Item(CodalFetchOutcome.ImportRefused, previewed.Message), null);
        if (p.AlreadyImported is { } stored)
            return (Item(CodalFetchOutcome.AlreadyImported, "همین فایل قبلاً ثبت شده است.", stored.ReportId, stored.Revision), null);
        if (!p.CanConfirm) return (Item(CodalFetchOutcome.ImportRefused, "گزارش خطای مانع ثبت دارد."), null);

        var confirmed = await confirm.ExecuteAsync(new FundImportConfirmRequest(p.PreviewId, match.Fund!.FundId, null, [],
            ReplaceExisting: letter.IsCorrection, run.RequestedBy, $"codal-fetch:{run.Id:N}"), cancellationToken);
        return (confirmed.Failure switch
        {
            FundImportFailure.None => Item(confirmed.Outcome switch
                {
                    FundImportOutcome.Replaced => CodalFetchOutcome.Replaced,
                    FundImportOutcome.AlreadyImported => CodalFetchOutcome.AlreadyImported,
                    _ => CodalFetchOutcome.Imported
                }, null, confirmed.ReportId, confirmed.Revision, confirmed.UnresolvedCount),
            FundImportFailure.MonthExists => Item(CodalFetchOutcome.MonthExists,
                $"گزارش {letter.PeriodEndJalali} این صندوق ثبت شده است و این اطلاعیه اصلاحیه نیست."),
            _ => Item(CodalFetchOutcome.ImportRefused, confirmed.Message)
        }, null);
    }

    private async Task<CodalFetchRunStatus> StopAsync(CodalFetchRun run, CodalFetchRunStatus status, string? message, int letters, int attachments, CancellationToken cancellationToken)
    {
        await store.FinishAsync(run.Id, status, message, clock.GetUtcNow(), letters, attachments, cancellationToken);
        return status;
    }

    public static string Key(long tracingNo, string attachmentId) => $"{tracingNo}:{attachmentId}";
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
