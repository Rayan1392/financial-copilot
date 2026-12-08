using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

public enum CodalAssignFailure
{
    None,
    ItemNotFound,
    FundNotFound,
    /// <summary>The row is not a review row («صندوق تشخیص داده نشد» / «صندوق ثبت نشده») or was settled meanwhile.</summary>
    NotAssignable,
    /// <summary>Codal did not give the file now; the row is unchanged and can be tried again.</summary>
    SourceFailed
}

public sealed record CodalAssignResult(CodalAssignFailure Failure, CodalFetchItem? Item, string? Message);

/// <summary>
/// BUG-127 (OQ-440: existing funds only): the admin chooses the fund of a review row of a Codal run. The workbook is
/// downloaded again (one request), previewed and confirmed for that fund like the run would have (a correction replaces the
/// month), and the row records the outcome with «ثبت دستی توسط ادمین». A settled row becomes a done workbook: later runs
/// do not process it again.
/// </summary>
public sealed class CodalFetchAssignUseCase(
    ICodalFundDisclosureSource source,
    ICodalFetchStore store,
    IPreviewFundPortfolioImportUseCase preview,
    IConfirmFundPortfolioImportUseCase confirm)
{
    public const string ManualNote = "ثبت دستی توسط ادمین";

    public static bool IsAssignable(CodalFetchItem item) =>
        item.Outcome is CodalFetchOutcome.FundNotDetected or CodalFetchOutcome.FundNotRegistered && item.AttachmentId.Length > 0;

    public async Task<CodalAssignResult> AssignAsync(Guid itemId, Guid fundId, string actorId, CancellationToken cancellationToken)
    {
        var item = await store.GetItemAsync(itemId, cancellationToken);
        if (item is null) return new(CodalAssignFailure.ItemNotFound, null, "ردیف پیدا نشد.");
        if (!IsAssignable(item))
            return new(CodalAssignFailure.NotAssignable, item, "فقط ردیف‌های «نیازمند بررسی» را می‌توان دستی ثبت کرد.");
        var settled = await store.GetSettledKeysAsync([item.TracingNo], cancellationToken);
        if (settled.Contains(CodalFetchRunner.Key(item.TracingNo, item.AttachmentId)))
            return new(CodalAssignFailure.NotAssignable, item, "این پیوست قبلاً ثبت شده است.");
        var fund = (await store.GetFundsAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Fund.FundId == fundId);
        if (fund is null) return new(CodalAssignFailure.FundNotFound, item, "صندوق پیدا نشد.");

        CodalDownloadedFile file;
        try
        {
            file = await source.DownloadAsync(new CodalAttachment(item.AttachmentId, item.AttachmentDescription, true), cancellationToken);
        }
        catch (CodalSourceException exception)
        {
            return new(CodalAssignFailure.SourceFailed, item, $"کدال فایل را نداد؛ کمی بعد دوباره امتحان کنید. ({CodalFetchRunner.Reason(exception)})");
        }

        var symbol = fund.Fund.Symbol ?? fund.EffectiveCodalSymbol;
        CodalFetchItem Done(CodalFetchOutcome outcome, string? message, Guid? reportId = null, int? revision = null, int? unresolved = null) =>
            item with
            {
                FundId = fundId, FundSymbol = symbol, Outcome = outcome,
                Message = message is null ? ManualNote : $"{ManualNote}: {message}",
                ReportId = reportId, Revision = revision, UnresolvedCount = unresolved
            };

        var (fileName, contentType) = CodalFetchRunner.ImportName(file, item.TracingNo, item.AttachmentId);
        var previewed = await preview.ExecuteAsync(file.Content, fileName, contentType, actorId, cancellationToken);
        CodalFetchItem updated;
        if (previewed.Preview is not { } p) updated = Done(CodalFetchOutcome.ImportRefused, previewed.Message);
        else if (p.AlreadyImported is { } stored)
            updated = Done(CodalFetchOutcome.AlreadyImported, "همین فایل قبلاً ثبت شده است.", stored.ReportId, stored.Revision);
        else if (!p.CanConfirm) updated = Done(CodalFetchOutcome.ImportRefused, "گزارش خطای مانع ثبت دارد.");
        else
        {
            var confirmed = await confirm.ExecuteAsync(new FundImportConfirmRequest(p.PreviewId, fundId, null, [],
                ReplaceExisting: item.IsCorrection, actorId, $"codal-assign:{item.Id:N}"), cancellationToken);
            updated = confirmed.Failure switch
            {
                FundImportFailure.None => Done(confirmed.Outcome switch
                {
                    FundImportOutcome.Replaced => CodalFetchOutcome.Replaced,
                    FundImportOutcome.AlreadyImported => CodalFetchOutcome.AlreadyImported,
                    _ => CodalFetchOutcome.Imported
                }, null, confirmed.ReportId, confirmed.Revision, confirmed.UnresolvedCount),
                FundImportFailure.MonthExists => Done(CodalFetchOutcome.MonthExists,
                    $"گزارش {item.PeriodEndJalali} این صندوق ثبت شده است و این اطلاعیه اصلاحیه نیست."),
                _ => Done(CodalFetchOutcome.ImportRefused, confirmed.Message)
            };
        }

        if (!await store.UpdateUnsettledItemAsync(updated, cancellationToken))
            return new(CodalAssignFailure.NotAssignable, item, "این ردیف هم‌زمان ثبت شد.");
        return new(CodalAssignFailure.None, updated, null);
    }
}
