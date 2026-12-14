using System.Security.Cryptography;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

public enum FundImportFailure
{
    None,
    InvalidFile,
    PreviewNotFound,
    PreviewExpired,
    PreviewNotYours,
    ReportBlocked,
    FundRequired,
    FundNotFound,
    InstrumentNotFound,
    InvalidAlias,
    AliasTaken,
    SymbolTaken,
    MonthExists,
    ReportNotFound,
    BackfillRunning,
    /// <summary>Change «unlisted-funds»: a fund with this name, Codal symbol or alias is registered; the result names it.</summary>
    FundExists
}

public sealed record FundImportCheck(string Code, string Status, string Message, int? Count = null);

/// <summary>
/// A name the preview could not match. <c>NoListedSymbolByDefault</c> (BUG-095): a commodity line («شمش…»,
/// «گواهی سپرده…») is offered with «نماد بورسی ندارد» already chosen. <c>UnmappedByAdmin</c> (Feature 206): an admin
/// took this name's mapping off on «نگاشت صندوق‌ها».
/// </summary>
public sealed record FundImportUnresolvedLine(
    string RawName,
    string NormalizedName,
    FundEquitySecurityType Kind,
    FundHoldingChangeKind Change,
    decimal? EndingWeight,
    decimal? EndingValue,
    bool NoListedSymbolByDefault = false,
    bool UnmappedByAdmin = false);

public sealed record FundImportSectionCounts(
    int EquityRows,
    int HeldAtMonthEnd,
    int Shares,
    int Rights,
    int Options,
    int CommodityCertificates,
    int FundUnits,
    int FixedIncome,
    int Deposits);

public sealed record FundImportChangeCounts(int NewEntries, int FullExits, int Increases, int Decreases, int Unchanged);

public sealed record FundImportPreview(
    Guid PreviewId,
    DateTimeOffset ExpiresAtUtc,
    string OriginalFileName,
    long SizeBytes,
    string FileSha256,
    string? FundNameInReport,
    string? PeriodEndJalali,
    DateOnly? PeriodEndDate,
    decimal? TotalAssets,
    string? TotalAssetsSource,
    FundIdentity? ProposedFund,
    StoredFundReportRef? AlreadyImported,
    StoredFundReportRef? ExistingMonth,
    bool PreviousMonthOnFile,
    FundImportSectionCounts Sections,
    FundImportChangeCounts Changes,
    IReadOnlyList<FundImportCheck> Checks,
    IReadOnlyList<FundDisclosureIssue> Issues,
    IReadOnlyList<FundImportUnresolvedLine> Unresolved,
    IReadOnlyList<string> Sheets,
    bool CanConfirm,
    IReadOnlyList<FundIdentity>? FundCandidates = null,
    string? SuggestedShortName = null);

/// <summary>
/// Change fund-selection-by-symbol: what the preview says about one chosen fund, or about a new fund
/// (<c>FundId</c> null): its report for the same month and the previous-month comparison.
/// </summary>
public sealed record FundImportFundContext(
    Guid? FundId,
    StoredFundReportRef? ExistingMonth,
    bool PreviousMonthOnFile,
    IReadOnlyList<FundImportCheck> Checks,
    IReadOnlyList<FundDisclosureIssue> Issues);

public sealed record FundImportFundContextResult(FundImportFundContext? Context, FundImportFailure Failure, string? Message = null);

public sealed record FundImportPreviewResult(FundImportPreview? Preview, FundImportFailure Failure, string? Message = null);

public sealed record FundImportNewFund(Guid TradingInstrumentId, string? OfficialName, IReadOnlyList<string> Aliases);

/// <summary>
/// Change «codal-fetch-skip-stored»: a fund the Codal fetch found on Codal and registers itself (owner's answer (a),
/// 2026-12-04): its symbol (from the letter, or a sub-fund's from the workbook description) and Codal's company name.
/// Linked to the catalog's fund unit when exactly one has that symbol; otherwise registered without a market instrument.
/// </summary>
/// <param name="LetterCodalSymbol">
/// Change «unlisted-funds»: the Codal symbol of the letter (an umbrella's symbol for a sub-fund); null: <c>Symbol</c>.
/// </param>
public sealed record FundImportCodalFund(string Symbol, string? CompanyName, string? LetterCodalSymbol = null);

/// <summary>The admin's choice for one name: a symbol, a link to another name, or no listed symbol (BUG-095).</summary>
public sealed record FundImportMappingChoice(string Name, Guid? TradingInstrumentId, string? LinkedName, bool NoListedSymbol = false);

public sealed record FundImportConfirmRequest(
    Guid PreviewId,
    Guid? FundId,
    FundImportNewFund? NewFund,
    IReadOnlyList<FundImportMappingChoice> Mappings,
    bool ReplaceExisting,
    string ActorId,
    string CorrelationId,
    FundImportCodalFund? CodalFund = null,
    FundImportUnlistedFund? UnlistedFund = null);

public enum FundImportOutcome
{
    Imported,
    AlreadyImported,
    Replaced
}

public sealed record FundImportConfirmResult(
    FundImportOutcome? Outcome,
    Guid? ReportId,
    Guid? FundId,
    int? Revision,
    int LineCount,
    int UnresolvedCount,
    FundImportFailure Failure,
    string? Message = null)
{
    public static FundImportConfirmResult Fail(FundImportFailure failure, string message, Guid? fundId = null) =>
        new(null, null, fundId, null, 0, 0, failure, message);
}

/// <summary>
/// Feature 179: resolves the lines of a disclosure to a matching key. Order: the admin's saved mapping, then the matching
/// rules (<see cref="FundSecurityResolver"/>, change unresolved-backfill), else the line stays unresolved under its own name.
/// </summary>
/// <summary>
/// Change portfolio-accuracy (BUG-107): whether a stored line's instrument still fits the identity rules of
/// <see cref="FundSecurityNameRules.Clean"/> (the same rules <see cref="FundSecurityResolver"/> matches with). A
/// retired-symbol line («(نماد قدیمی حذف شده)») takes no catalog row by name; a rights line («ح.», «حق تقدم»,
/// «(تقدم)») takes only a rights row (ISIN «IRR…», or a symbol ending in «ح»). Used by the stored-report reprocess.
/// </summary>
public static class FundIdentityGuard
{
    public static bool MayTake(string normalizedName, FundInstrumentRef instrument)
    {
        var clean = FundSecurityNameRules.Clean(normalizedName);
        if (clean.IsRetiredSymbol) return false;
        return !clean.IsRights || IsRightsRow(instrument);
    }

    public static bool IsRightsRow(FundInstrumentRef instrument)
    {
        var symbol = FundSecurityName.Normalize(instrument.Symbol);
        return instrument.Isin.StartsWith("IRR", StringComparison.OrdinalIgnoreCase) || symbol.Length > 1 && symbol.EndsWith('ح');
    }
}

public static class FundLineResolution
{
    public static Task<(IReadOnlyDictionary<string, FundSecurityMapping> Mappings, IReadOnlyDictionary<string, Guid> Instruments)> ResolveAsync(
        FundMonthlyDisclosure disclosure,
        IFundPortfolioImportStore store,
        IFundSecurityCatalog catalog,
        CancellationToken cancellationToken) =>
        ResolveAsync(disclosure.Lines.Select(line => (line.NormalizedName, (FundEquitySecurityType?)line.Kind)), store, catalog, cancellationToken);

    public static Task<(IReadOnlyDictionary<string, FundSecurityMapping> Mappings, IReadOnlyDictionary<string, Guid> Instruments)> ResolveAsync(
        IEnumerable<string> normalizedNames,
        IFundPortfolioImportStore store,
        IFundSecurityCatalog catalog,
        CancellationToken cancellationToken) =>
        ResolveAsync(normalizedNames.Select(name => (name, (FundEquitySecurityType?)null)), store, catalog, cancellationToken);

    private static async Task<(IReadOnlyDictionary<string, FundSecurityMapping> Mappings, IReadOnlyDictionary<string, Guid> Instruments)> ResolveAsync(
        IEnumerable<(string Name, FundEquitySecurityType? Kind)> lines,
        IFundPortfolioImportStore store,
        IFundSecurityCatalog catalog,
        CancellationToken cancellationToken)
    {
        var kinds = new Dictionary<string, FundEquitySecurityType?>(StringComparer.Ordinal);
        foreach (var (name, kind) in lines)
            if (name.Length > 0 && (!kinds.TryGetValue(name, out var known) || known is null)) kinds[name] = kind;
        var names = kinds.Keys.ToArray();
        var mappings = await store.GetMappingsAsync(names, cancellationToken);
        var instruments = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var (name, mapping) in mappings)
            if (mapping.TradingInstrumentId is { } id) instruments[name] = id;

        var rest = names.Where(name => !mappings.ContainsKey(name)).Select(name => (name, kinds[name])).ToArray();
        foreach (var (name, id) in await MatchByRulesAsync(rest, store, catalog, cancellationToken))
            instruments[name] = id;

        return (mappings, instruments);
    }

    /// <summary>
    /// The matching rules alone (no saved decision): the instrument each name would get, for the names that match. Shared
    /// by the import and by «بازگشت به تطبیق خودکار» on «نگاشت صندوق‌ها» (Feature 206).
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, Guid>> MatchByRulesAsync(
        IReadOnlyCollection<(string Name, FundEquitySecurityType? Kind)> names,
        IFundPortfolioImportStore store,
        IFundSecurityCatalog catalog,
        CancellationToken cancellationToken)
    {
        var instruments = new Dictionary<string, Guid>(StringComparer.Ordinal);
        if (names.Count == 0) return instruments;
        var resolver = await catalog.GetResolverAsync(await store.GetFundsAsync(cancellationToken), cancellationToken);
        var unmatchedRights = new List<string>();
        foreach (var (name, kind) in names)
        {
            if (resolver.Resolve(name, kind).Instrument is { } instrument)
                instruments[name] = instrument.TradingInstrumentId;
            else if (FundSecurityResolver.IsRightsName(name, kind))
                unmatchedRights.Add(name);
        }

        foreach (var (name, rights) in await FundRightsByShareMapping.ResolveAsync(unmatchedRights, store, resolver, cancellationToken))
            instruments[name] = rights.Instrument!.TradingInstrumentId;
        return instruments;
    }

    public static string KeyOf(string normalizedName, IReadOnlyDictionary<string, FundSecurityMapping> mappings, IReadOnlyDictionary<string, Guid> instruments) =>
        mappings.TryGetValue(normalizedName, out var mapping) ? mapping.Key
        : instruments.TryGetValue(normalizedName, out var id) ? $"i:{id:N}"
        : $"n:{normalizedName}";

    /// <summary>An unmapped decision (Feature 206) keeps the name unresolved: it is shown to the admin again.</summary>
    public static bool IsResolved(string normalizedName, IReadOnlyDictionary<string, FundSecurityMapping> mappings, IReadOnlyDictionary<string, Guid> instruments) =>
        mappings.TryGetValue(normalizedName, out var mapping) ? mapping.Settles : instruments.ContainsKey(normalizedName);
}

public interface IPreviewFundPortfolioImportUseCase
{
    Task<FundImportPreviewResult> ExecuteAsync(byte[] content, string originalFileName, string contentType, string actorId, CancellationToken cancellationToken);
}

/// <summary>Change fund-selection-by-symbol: the preview's month and previous-month checks for the fund the admin chose.</summary>
public interface IGetFundImportFundContextUseCase
{
    Task<FundImportFundContextResult> ExecuteAsync(Guid previewId, Guid? fundId, string actorId, CancellationToken cancellationToken);
}

public interface IConfirmFundPortfolioImportUseCase
{
    Task<FundImportConfirmResult> ExecuteAsync(FundImportConfirmRequest request, CancellationToken cancellationToken);
}

public sealed class PreviewFundPortfolioImportUseCase(
    IFundMonthlyDisclosureReader reader,
    IFundPortfolioImportStore store,
    IFundSecurityCatalog catalog,
    TimeProvider clock) : IPreviewFundPortfolioImportUseCase
{
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(30);

    public async Task<FundImportPreviewResult> ExecuteAsync(
        byte[] content,
        string originalFileName,
        string contentType,
        string actorId,
        CancellationToken cancellationToken)
    {
        if (content.Length == 0 || content.LongLength > FundMonthlyDisclosureProfile.MaxFileBytes)
            return new(null, FundImportFailure.InvalidFile, "حجم فایل باید بین ۱ بایت و ۱۰ مگابایت باشد.");
        // BUG-116: no check of the file's name; the reader tells .xlsx and .xls apart by their content and refuses anything else.

        FundMonthlyDisclosure disclosure;
        try
        {
            disclosure = reader.Read(content, originalFileName);
        }
        catch (InvalidDataException exception)
        {
            return new(null, FundImportFailure.InvalidFile, exception.Message);
        }

        var now = clock.GetUtcNow();
        var sha = Convert.ToHexString(SHA256.HashData(content));
        await store.DeleteExpiredPreviewsAsync(now, cancellationToken);
        await store.SaveWorkbookFileAsync(sha, content, originalFileName, contentType, now, cancellationToken);

        // Change fund-selection-by-symbol: a fund is proposed only when its report name fits exactly one fund. Funds of
        // one family («سورنا ۱» to «سورنا ۳») often write the same name; then the admin picks the fund by symbol.
        var funds = await store.GetFundsAsync(cancellationToken);
        var candidates = FundMatching.FindAllByReportName(funds, disclosure.FundNameInReport);
        var proposed = candidates.Count == 1 ? candidates[0] : null;
        var alreadyImported = await store.FindReportByFileAsync(sha, cancellationToken);

        var (mappings, instruments) = await FundLineResolution.ResolveAsync(
            disclosure, store, catalog, cancellationToken);
        var context = await FundImportContextBuilder.BuildAsync(disclosure, proposed?.FundId, mappings, instruments, store, cancellationToken);

        var preview = new FundPortfolioImportPreviewRecord(Guid.NewGuid(), sha, originalFileName, content.LongLength, actorId,
            now, now + PreviewLifetime, FundImportPreviewStatus.Open, null, null);
        await store.CreatePreviewAsync(preview, cancellationToken);

        var unresolved = disclosure.Lines
            .Where(line => !FundLineResolution.IsResolved(line.NormalizedName, mappings, instruments))
            .GroupBy(line => line.NormalizedName, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderByDescending(line => line.EndingWeight ?? 0m)
            .ThenByDescending(line => line.BeginningValue ?? 0m)
            .Select(line => new FundImportUnresolvedLine(line.RawName, line.NormalizedName, line.Kind, line.Change, line.EndingWeight, line.EndingValue,
                NoListedSymbolByDefault: line.Kind == FundEquitySecurityType.CommodityCertificate,
                UnmappedByAdmin: mappings.TryGetValue(line.NormalizedName, out var decision) && decision.Unmapped))
            .ToArray();

        return new(new FundImportPreview(
            preview.Id, preview.ExpiresAtUtc, originalFileName, content.LongLength, sha,
            disclosure.FundNameInReport, disclosure.PeriodEndJalali, disclosure.PeriodEndDate,
            disclosure.TotalAssets, disclosure.TotalAssetsSource?.ToString(),
            proposed, alreadyImported, context.ExistingMonth, context.PreviousMonthOnFile,
            FundImportSummary.Sections(disclosure), FundImportSummary.Changes(disclosure),
            context.Checks, context.Issues, unresolved, disclosure.Sheets.Select(sheet => sheet.Name).ToArray(),
            CanConfirm: !disclosure.IsBlocked && alreadyImported is null,
            FundCandidates: candidates.Count > 1 ? candidates : [],
            SuggestedShortName: UnlistedFundRules.SuggestShortName(disclosure.FundNameInReport)), FundImportFailure.None);
    }
}

/// <summary>
/// Change fund-selection-by-symbol: recomputes the fund-dependent part of a preview (same-month report, previous-month
/// comparison and the checks built on it) for the fund the admin chose, from the workbook stored with the preview.
/// </summary>
public sealed class GetFundImportFundContextUseCase(
    IFundMonthlyDisclosureReader reader,
    IFundPortfolioImportStore store,
    IFundSecurityCatalog catalog,
    TimeProvider clock) : IGetFundImportFundContextUseCase
{
    public async Task<FundImportFundContextResult> ExecuteAsync(Guid previewId, Guid? fundId, string actorId, CancellationToken cancellationToken)
    {
        var preview = await store.GetPreviewAsync(previewId, cancellationToken);
        if (preview is null) return new(null, FundImportFailure.PreviewNotFound, "پیش‌نمایش پیدا نشد؛ فایل را دوباره بارگذاری کنید.");
        if (!string.Equals(preview.ActorId, actorId, StringComparison.Ordinal))
            return new(null, FundImportFailure.PreviewNotYours, "این پیش‌نمایش را کاربر دیگری ساخته است.");
        if (preview.ExpiresAtUtc <= clock.GetUtcNow())
            return new(null, FundImportFailure.PreviewExpired, "مهلت پیش‌نمایش (۳۰ دقیقه) تمام شده است؛ فایل را دوباره بارگذاری کنید.");
        if (fundId is { } id && (await store.GetFundsAsync(cancellationToken)).All(fund => fund.FundId != id))
            return new(null, FundImportFailure.FundNotFound, "صندوق انتخاب‌شده پیدا نشد.");

        var content = await store.GetWorkbookFileAsync(preview.FileSha256, cancellationToken);
        if (content is null) return new(null, FundImportFailure.PreviewNotFound, "فایل پیش‌نمایش پیدا نشد؛ دوباره بارگذاری کنید.");
        FundMonthlyDisclosure disclosure;
        try { disclosure = reader.Read(content, preview.OriginalFileName); }
        catch (InvalidDataException exception) { return new(null, FundImportFailure.InvalidFile, exception.Message); }

        var (mappings, instruments) = await FundLineResolution.ResolveAsync(
            disclosure, store, catalog, cancellationToken);
        return new(await FundImportContextBuilder.BuildAsync(disclosure, fundId, mappings, instruments, store, cancellationToken), FundImportFailure.None);
    }
}

/// <summary>The one place that computes the fund-dependent part of a preview (used by the preview and by a fund change).</summary>
public static class FundImportContextBuilder
{
    public static async Task<FundImportFundContext> BuildAsync(
        FundMonthlyDisclosure disclosure,
        Guid? fundId,
        IReadOnlyDictionary<string, FundSecurityMapping> mappings,
        IReadOnlyDictionary<string, Guid> instruments,
        IFundPortfolioImportStore store,
        CancellationToken cancellationToken)
    {
        var issues = disclosure.Issues.ToList();
        StoredFundReportRef? existingMonth = null;
        var previousOnFile = false;
        if (fundId is { } id && disclosure.PeriodEndDate is { } end)
        {
            existingMonth = await store.GetActiveReportAsync(id, end, cancellationToken);
            if (await store.GetPreviousMonthAsync(id, end, cancellationToken) is { } prior)
            {
                previousOnFile = true;
                issues.AddRange(await FundPreviousMonthCheck.CompareAsync(disclosure, prior.Report, prior.Positions, mappings, instruments, store, cancellationToken));
            }
        }

        return new(fundId, existingMonth, previousOnFile, FundImportSummary.Checks(disclosure, issues, previousOnFile), issues);
    }
}

public sealed class ConfirmFundPortfolioImportUseCase(
    IFundMonthlyDisclosureReader reader,
    IFundPortfolioImportStore store,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IConfirmFundPortfolioImportUseCase
{
    public async Task<FundImportConfirmResult> ExecuteAsync(FundImportConfirmRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var preview = await store.GetPreviewAsync(request.PreviewId, cancellationToken);
        if (preview is null) return FundImportConfirmResult.Fail(FundImportFailure.PreviewNotFound, "پیش‌نمایش پیدا نشد؛ فایل را دوباره بارگذاری کنید.");
        if (!string.Equals(preview.ActorId, request.ActorId, StringComparison.Ordinal))
            return FundImportConfirmResult.Fail(FundImportFailure.PreviewNotYours, "این پیش‌نمایش را کاربر دیگری ساخته است.");
        if (preview.Status == FundImportPreviewStatus.Confirmed && preview.ConfirmedReportId is { } confirmedId)
        {
            var confirmed = await store.FindReportByFileAsync(preview.FileSha256, cancellationToken);
            return new(Enum.TryParse<FundImportOutcome>(preview.ConfirmedOutcome, out var previous) ? previous : FundImportOutcome.Imported,
                confirmedId, confirmed?.FundId, confirmed?.Revision, 0, 0, FundImportFailure.None);
        }
        if (preview.ExpiresAtUtc <= now)
            return FundImportConfirmResult.Fail(FundImportFailure.PreviewExpired, "مهلت پیش‌نمایش (۳۰ دقیقه) تمام شده است؛ فایل را دوباره بارگذاری کنید.");

        var content = await store.GetWorkbookFileAsync(preview.FileSha256, cancellationToken);
        if (content is null) return FundImportConfirmResult.Fail(FundImportFailure.PreviewNotFound, "فایل پیش‌نمایش پیدا نشد؛ دوباره بارگذاری کنید.");
        FundMonthlyDisclosure disclosure;
        try { disclosure = reader.Read(content, preview.OriginalFileName); }
        catch (InvalidDataException exception) { return FundImportConfirmResult.Fail(FundImportFailure.InvalidFile, exception.Message); }
        if (disclosure.IsBlocked || disclosure.PeriodEndDate is not { } periodEnd)
            return FundImportConfirmResult.Fail(FundImportFailure.ReportBlocked, "گزارش خطای مانع ثبت دارد؛ جزئیات در پیش‌نمایش آمده است.");

        var existingFile = await store.FindReportByFileAsync(preview.FileSha256, cancellationToken);
        if (existingFile is not null)
        {
            await store.MarkPreviewConfirmedAsync(preview.Id, existingFile.ReportId, nameof(FundImportOutcome.AlreadyImported), cancellationToken);
            return new(FundImportOutcome.AlreadyImported, existingFile.ReportId, existingFile.FundId, existingFile.Revision, 0, 0, FundImportFailure.None,
                "این فایل قبلاً ثبت شده است.");
        }

        var funds = await store.GetFundsAsync(cancellationToken);
        var fundResult = await ResolveFundAsync(request, disclosure, funds, cancellationToken);
        if (fundResult.Failure != FundImportFailure.None)
            return FundImportConfirmResult.Fail(fundResult.Failure, fundResult.Message!, fundResult.Existing?.FundId);
        var (fund, isNewFund) = (fundResult.Fund!, fundResult.IsNew);

        var active = isNewFund ? null : await store.GetActiveReportAsync(fund.FundId, periodEnd, cancellationToken);
        if (active is not null && !request.ReplaceExisting)
            return FundImportConfirmResult.Fail(FundImportFailure.MonthExists,
                $"برای این صندوق گزارش {disclosure.PeriodEndJalali} ثبت شده است؛ برای جایگزینی آن را تأیید کنید.");
        var revision = isNewFund ? 1 : await store.GetLatestRevisionAsync(fund.FundId, periodEnd, cancellationToken) + 1;

        var mappingResult = await ApplyMappingChoicesAsync(request.Mappings, cancellationToken);
        if (mappingResult.Failure != FundImportFailure.None) return FundImportConfirmResult.Fail(mappingResult.Failure, mappingResult.Message!);

        var (savedMappings, instruments) = await FundLineResolution.ResolveAsync(
            disclosure, store, catalog, cancellationToken);
        var mappings = new Dictionary<string, FundSecurityMapping>(savedMappings, StringComparer.Ordinal);
        var resolvedInstruments = new Dictionary<string, Guid>(instruments, StringComparer.Ordinal);
        foreach (var choice in mappingResult.Mappings)
        {
            mappings[choice.NormalizedName] = choice;
            if (choice.TradingInstrumentId is { } id) resolvedInstruments[choice.NormalizedName] = id;
            else resolvedInstruments.Remove(choice.NormalizedName);
        }

        var issues = disclosure.Issues.ToList();
        if (!isNewFund && await store.GetPreviousMonthAsync(fund.FundId, periodEnd, cancellationToken) is { } prior)
            issues.AddRange(await FundPreviousMonthCheck.CompareAsync(disclosure, prior.Report, prior.Positions, mappings, resolvedInstruments, store, cancellationToken));

        var reportId = Guid.NewGuid();
        var commit = new FundPortfolioImportCommit(preview.Id, reportId, fund, isNewFund, disclosure, preview.FileSha256,
            preview.OriginalFileName, preview.SizeBytes, revision, active?.ReportId, request.ActorId, now, request.CorrelationId,
            resolvedInstruments, mappingResult.Mappings, issues);
        try
        {
            await store.CommitImportAsync(commit, cancellationToken);
        }
        catch (FundPortfolioImportConflictException exception)
        {
            return FundImportConfirmResult.Fail(FundImportFailure.MonthExists, exception.Message);
        }

        notifier.FundsChanged();
        var outcome = active is null ? FundImportOutcome.Imported : FundImportOutcome.Replaced;
        var unresolved = disclosure.Lines.Select(line => line.NormalizedName).Distinct(StringComparer.Ordinal)
            .Count(name => !FundLineResolution.IsResolved(name, mappings, resolvedInstruments));
        return new(outcome, reportId, fund.FundId, revision, disclosure.Lines.Count, unresolved, FundImportFailure.None);
    }

    private async Task<(FundIdentity? Fund, bool IsNew, FundImportFailure Failure, string? Message, FundIdentity? Existing)> ResolveFundAsync(
        FundImportConfirmRequest request,
        FundMonthlyDisclosure disclosure,
        IReadOnlyList<FundIdentity> funds,
        CancellationToken cancellationToken)
    {
        if (request.FundId is { } fundId)
        {
            var existing = funds.FirstOrDefault(fund => fund.FundId == fundId);
            return existing is null
                ? (null, false, FundImportFailure.FundNotFound, "صندوق انتخاب‌شده پیدا نشد.", null)
                : (existing, false, FundImportFailure.None, null, null);
        }

        if (request.NewFund is not null && request.UnlistedFund is not null)
            return (null, false, FundImportFailure.FundRequired, "یا نماد صندوق را انتخاب کنید یا «این صندوق نماد بورسی ندارد» را.", null);
        if (request.UnlistedFund is { } unlisted)
        {
            var registered = UnlistedFundRules.Register(unlisted, disclosure.FundNameInReport, funds);
            return (registered.Fund, registered.Fund is not null, registered.Failure, registered.Message, registered.Existing);
        }

        if (request.NewFund is null && request.CodalFund is { } codalFund)
            return await ResolveCodalFundAsync(codalFund, disclosure, funds, cancellationToken);
        if (request.NewFund is not { } newFund)
            return (null, false, FundImportFailure.FundRequired, "صندوق را انتخاب کنید یا نماد صندوق جدید را مشخص کنید.", null);
        var instruments = await catalog.GetManyAsync([newFund.TradingInstrumentId], cancellationToken);
        if (!instruments.TryGetValue(newFund.TradingInstrumentId, out var instrument))
            return (null, false, FundImportFailure.InstrumentNotFound, "نماد صندوق در کاتالوگ پیدا نشد.", null);
        if (funds.Any(fund => fund.TradingInstrumentId == instrument.TradingInstrumentId ||
                              string.Equals(fund.Symbol, instrument.Symbol, StringComparison.Ordinal)))
            return (null, false, FundImportFailure.SymbolTaken, $"صندوقی با نماد {instrument.Symbol} از قبل وجود دارد؛ آن را انتخاب کنید.", null);

        var aliasCheck = FundMatching.ValidateAliases(newFund.Aliases.Append(instrument.Symbol), funds, exceptFundId: null);
        if (aliasCheck.Failure != FundImportFailure.None) return (null, false, aliasCheck.Failure, aliasCheck.Message, null);
        var nameInReport = disclosure.FundNameInReport?.Trim();
        return (new FundIdentity(Guid.NewGuid(), string.IsNullOrWhiteSpace(nameInReport) ? instrument.Name : nameInReport,
            string.IsNullOrWhiteSpace(newFund.OfficialName) ? nameInReport : newFund.OfficialName.Trim(),
            instrument.Symbol, instrument.TradingInstrumentId, aliasCheck.Aliases), true, FundImportFailure.None, null, null);
    }

    /// <summary>
    /// Change «codal-fetch-skip-stored», unified by «unlisted-funds»: the fund named by Codal. An existing fund is used as it
    /// is when exactly one carries the symbol (own symbol, alias or Codal symbol) or, failing that, the report's name. A new
    /// fund is linked to the catalog's fund unit when exactly one free unit has that symbol; otherwise it is an unlisted
    /// fund: no exchange symbol, the letter's Codal symbol, and the symbol named in the attachment kept as an alias when it
    /// differs (an umbrella sub-fund is found by it on the next run).
    /// </summary>
    private async Task<(FundIdentity? Fund, bool IsNew, FundImportFailure Failure, string? Message, FundIdentity? Existing)> ResolveCodalFundAsync(
        FundImportCodalFund codalFund,
        FundMonthlyDisclosure disclosure,
        IReadOnlyList<FundIdentity> funds,
        CancellationToken cancellationToken)
    {
        var symbol = FundSecurityName.Normalize(codalFund.Symbol);
        var key = UnlistedFundRules.Key(symbol);
        if (key.Length == 0) return (null, false, FundImportFailure.FundRequired, "کدال نماد صندوق را نداد.", null);
        var letterSymbol = FundSecurityName.Normalize(codalFund.LetterCodalSymbol);
        if (letterSymbol.Length == 0) letterSymbol = symbol;
        var letterKey = UnlistedFundRules.Key(letterSymbol);
        var sameLetter = letterKey == key;

        // A sub-fund is never found by its umbrella's Codal symbol: several sub-funds share it.
        var existing = funds.Where(fund => UnlistedFundRules.Key(fund.Symbol) == key ||
                                           fund.Aliases.Any(alias => UnlistedFundRules.Key(alias) == key) ||
                                           (sameLetter && UnlistedFundRules.Key(fund.CodalSymbol) == key)).ToArray();
        if (existing.Length == 1) return (existing[0], false, FundImportFailure.None, null, null);
        if (existing.Length > 1) return (null, false, FundImportFailure.SymbolTaken, $"نماد «{symbol}» به بیش از یک صندوق می‌خورد.", null);

        var units = await catalog.SearchAsync(symbol, FundInstrumentSearchKind.Fund, 10, cancellationToken);
        var unit = units.Where(item => UnlistedFundRules.Key(item.Symbol) == key).ToArray() is [var only] ? only : null;
        if (unit is not null && funds.Any(fund => fund.TradingInstrumentId == unit.TradingInstrumentId)) unit = null;

        var nameInReport = disclosure.FundNameInReport?.Trim();
        var companyName = codalFund.CompanyName?.Trim();
        if (unit is null)
        {
            // The same unlisted fund uploaded by hand first: one record (its report name is one of its names).
            var byName = FundMatching.FindAllByReportName(funds, nameInReport).Where(fund => fund.IsUnlisted).ToArray();
            if (byName.Length == 1) return (byName[0], false, FundImportFailure.None, null, null);
            if (byName.Length > 1)
                return (null, false, FundImportFailure.SymbolTaken, $"نام «{nameInReport}» به بیش از یک صندوق بدون نماد می‌خورد.", null);
        }

        var name = !string.IsNullOrWhiteSpace(nameInReport) ? nameInReport
            : !string.IsNullOrWhiteSpace(companyName) ? companyName
            : unit?.Name ?? symbol;
        var officialName = string.IsNullOrWhiteSpace(companyName) ? nameInReport : companyName;
        if (unit is not null)
            return (new FundIdentity(Guid.NewGuid(), name, officialName, unit.Symbol, unit.TradingInstrumentId, []),
                true, FundImportFailure.None, null, null);

        var aliases = sameLetter || !FundAlias.TryCreate(symbol, out var alias) ? [] : new[] { alias!.Value };
        return (new FundIdentity(Guid.NewGuid(), name, officialName, null, null, aliases, letterSymbol),
            true, FundImportFailure.None, null, null);
    }

    private async Task<(IReadOnlyList<FundSecurityMapping> Mappings, FundImportFailure Failure, string? Message)> ApplyMappingChoicesAsync(
        IReadOnlyList<FundImportMappingChoice> choices,
        CancellationToken cancellationToken)
    {
        var ids = choices.Where(choice => choice.TradingInstrumentId is not null).Select(choice => choice.TradingInstrumentId!.Value).Distinct().ToArray();
        var instruments = ids.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(ids, cancellationToken);
        var result = new List<FundSecurityMapping>();
        foreach (var choice in choices)
        {
            var name = FundSecurityName.Normalize(choice.Name);
            if (name.Length == 0) continue;
            if (choice.NoListedSymbol)
            {
                result.Add(new FundSecurityMapping(name, null, null, null, NoListedSymbol: true));
                continue;
            }

            if (choice.TradingInstrumentId is { } id)
            {
                if (!instruments.TryGetValue(id, out var instrument))
                    return ([], FundImportFailure.InstrumentNotFound, $"نماد انتخاب‌شده برای «{choice.Name}» پیدا نشد.");
                result.Add(new FundSecurityMapping(name, id, instrument.Symbol, null));
                continue;
            }

            var linked = FundSecurityName.Normalize(choice.LinkedName);
            if (linked.Length > 0 && !string.Equals(linked, name, StringComparison.Ordinal))
                result.Add(new FundSecurityMapping(name, null, null, linked));
        }

        return (result, FundImportFailure.None, null);
    }
}

/// <summary>Feature 179 requirement 7: this month's beginning against the stored previous month's ending, per holding.</summary>
public static class FundPreviousMonthCheck
{
    public static async Task<IReadOnlyList<FundDisclosureIssue>> CompareAsync(
        FundMonthlyDisclosure disclosure,
        StoredFundReportRef previousReport,
        IReadOnlyList<FundStoredPosition> previousPositions,
        IReadOnlyDictionary<string, FundSecurityMapping> mappings,
        IReadOnlyDictionary<string, Guid> instruments,
        IFundPortfolioImportStore store,
        CancellationToken cancellationToken)
    {
        var previousNames = previousPositions.Select(position => position.NormalizedName).Where(name => !mappings.ContainsKey(name)).ToArray();
        var previousMappings = previousNames.Length == 0
            ? mappings
            : (await store.GetMappingsAsync(previousNames, cancellationToken)).Concat(mappings)
                .GroupBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Last().Value, StringComparer.Ordinal);

        string PreviousKey(FundStoredPosition position) =>
            previousMappings.TryGetValue(position.NormalizedName, out var mapping) ? mapping.Key
            : position.TradingInstrumentId is { } id ? $"i:{id:N}"
            : instruments.TryGetValue(position.NormalizedName, out var current) ? $"i:{current:N}"
            : $"n:{position.NormalizedName}";

        var before = previousPositions.GroupBy(PreviousKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (Quantity: group.Sum(position => position.EndingQuantity), Name: group.First().NormalizedName), StringComparer.Ordinal);
        var now = disclosure.Lines.GroupBy(line => FundLineResolution.KeyOf(line.NormalizedName, mappings, instruments), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (Quantity: group.Sum(line => line.BeginningQuantity), Name: group.First().RawName), StringComparer.Ordinal);

        var issues = new List<FundDisclosureIssue>();
        foreach (var key in before.Keys.Union(now.Keys, StringComparer.Ordinal))
        {
            var previous = before.TryGetValue(key, out var b) ? b.Quantity : 0m;
            var current = now.TryGetValue(key, out var c) ? c.Quantity : 0m;
            if (previous == current) continue;
            var name = now.TryGetValue(key, out var n) ? n.Name : before[key].Name;
            issues.Add(new FundDisclosureIssue(FundDisclosureIssueSeverity.Warning, "PREVIOUS_MONTH_MISMATCH",
                $"«{name}»: پایان {previousReport.PeriodEndJalali} {previous:N0} و ابتدای این گزارش {current:N0} است.",
                RawValue: name));
        }

        return issues;
    }
}

public static class FundMatching
{
    /// <summary>
    /// Every fund whose report name, official name or alias equals the name in the report, or (an unlisted fund) whose
    /// Codal symbol does.
    /// </summary>
    public static IReadOnlyList<FundIdentity> FindAllByReportName(IReadOnlyList<FundIdentity> funds, string? nameInReport)
    {
        var name = FundSecurityName.Normalize(nameInReport);
        if (name.Length == 0) return [];
        return funds.Where(fund =>
            string.Equals(FundSecurityName.Normalize(fund.NameInReports), name, StringComparison.Ordinal) ||
            string.Equals(FundSecurityName.Normalize(fund.OfficialName), name, StringComparison.Ordinal) ||
            fund.Aliases.Any(alias => string.Equals(alias, name, StringComparison.Ordinal)) ||
            // Change «unlisted-funds»: a report that names the fund by its Codal symbol.
            (fund.IsUnlisted && UnlistedFundRules.Key(fund.CodalSymbol) is { Length: > 0 } codal &&
             codal == UnlistedFundRules.Key(name))).ToArray();
    }

    public static (IReadOnlyList<string> Aliases, FundImportFailure Failure, string? Message) ValidateAliases(
        IEnumerable<string?> rawAliases,
        IReadOnlyList<FundIdentity> funds,
        Guid? exceptFundId)
    {
        var aliases = new List<string>();
        foreach (var raw in rawAliases)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (!FundAlias.TryCreate(raw, out var alias))
                return ([], FundImportFailure.InvalidAlias, $"نام «{raw}» معتبر نیست (۱ تا ۴۰ نویسه، نه فقط عدد).");
            if (!aliases.Contains(alias!.Value, StringComparer.Ordinal)) aliases.Add(alias.Value);
        }

        if (aliases.Count > 20) return ([], FundImportFailure.InvalidAlias, "حداکثر ۲۰ نام برای هر صندوق.");
        foreach (var alias in aliases)
        {
            var owner = funds.FirstOrDefault(fund => fund.FundId != exceptFundId &&
                (fund.Aliases.Contains(alias, StringComparer.Ordinal) || string.Equals(fund.Symbol, alias, StringComparison.Ordinal) ||
                 // Change «unlisted-funds»: chat finds an unlisted fund by its Codal symbol.
                 (fund.IsUnlisted && UnlistedFundRules.Key(fund.CodalSymbol) is { Length: > 0 } codal && codal == UnlistedFundRules.Key(alias))));
            if (owner is not null)
                return ([], FundImportFailure.AliasTaken, $"نام «{alias}» برای صندوق {UnlistedFundRules.DisplayName(owner)} ثبت شده است.");
        }

        return (aliases, FundImportFailure.None, null);
    }
}

public static class FundImportSummary
{
    public static FundImportSectionCounts Sections(FundMonthlyDisclosure disclosure)
    {
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        return new(equity.Length,
            disclosure.Lines.Count(line => line.EndingQuantity > 0),
            equity.Count(line => line.Kind == FundEquitySecurityType.OrdinaryEquity),
            equity.Count(line => line.Kind == FundEquitySecurityType.PreemptiveRight),
            equity.Count(line => line.Kind == FundEquitySecurityType.Option),
            // BUG-110: certificates of a «گواهی سپرده کالایی» sheet as well as those listed among the shares.
            disclosure.Lines.Count(line => line.Kind == FundEquitySecurityType.CommodityCertificate),
            disclosure.Lines.Count(line => line.Section == FundDisclosureSection.FundUnits),
            disclosure.Lines.Count(line => line.Section == FundDisclosureSection.FixedIncome),
            disclosure.Deposits.Count);
    }

    public static FundImportChangeCounts Changes(FundMonthlyDisclosure disclosure)
    {
        var changes = disclosure.Lines.Select(line => line.Change).ToArray();
        return new(changes.Count(change => change == FundHoldingChangeKind.NewEntry),
            changes.Count(change => change == FundHoldingChangeKind.FullExit),
            changes.Count(change => change == FundHoldingChangeKind.Increase),
            changes.Count(change => change == FundHoldingChangeKind.Decrease),
            changes.Count(change => change == FundHoldingChangeKind.Unchanged));
    }

    public static IReadOnlyList<FundImportCheck> Checks(FundMonthlyDisclosure disclosure, IReadOnlyList<FundDisclosureIssue> issues, bool previousMonthOnFile)
    {
        var checks = new List<FundImportCheck>();
        var unreconciled = disclosure.Lines.Count(line => line.ReconciliationDifference != 0);
        checks.Add(unreconciled == 0
            ? new("ROW_RECONCILIATION", "ok", $"اول دوره + خرید − فروش = پایان دوره در همهٔ {disclosure.Lines.Count} ردیف", disclosure.Lines.Count)
            : new("ROW_RECONCILIATION", "warning", $"{unreconciled} ردیف با «اول دوره + خرید − فروش = پایان دوره» نمی‌خواند", unreconciled));

        var totalIssues = issues.Count(issue => issue.Code == "SECTION_TOTAL_MISMATCH");
        checks.Add(totalIssues == 0
            ? new("SECTION_TOTALS", "ok", "جمع ردیف‌ها با سطر «جمع» هر بخش برابر است")
            : new("SECTION_TOTALS", "warning", $"{totalIssues} مورد اختلاف جمع ردیف‌ها با سطر «جمع»", totalIssues));

        var weight = disclosure.Lines.Sum(line => line.EndingWeight ?? 0m) + disclosure.Deposits.Sum(deposit => deposit.EndingWeight ?? 0m);
        checks.Add(weight <= 1.005m
            ? new("WEIGHT_SUM", "ok", $"مجموع وزن‌ها {weight * 100m:0.0}٪ از کل دارایی‌ها")
            : new("WEIGHT_SUM", "warning", $"مجموع وزن‌ها {weight * 100m:0.0}٪ و بیش از ۱۰۰٪ است"));

        checks.Add(disclosure.TotalAssets is null
            ? new("TOTAL_ASSETS", "warning", "کل دارایی‌ها از فایل به دست نیامد")
            : new("TOTAL_ASSETS", "ok", disclosure.TotalAssetsSource == FundTotalAssetsSource.FormulaDenominator
                ? "کل دارایی‌ها از مخرج فرمول ستون وزن"
                : "کل دارایی‌ها از ارزش ÷ وزن ردیف‌ها"));

        var bonus = disclosure.Lines.Where(line => line.IsBonusShares).Select(line => line.RawName).ToArray();
        if (bonus.Length > 0)
            checks.Add(new("BONUS_SHARES", "warning", $"خرید با بهای صفر (افزایش سرمایه، در خرید ماه شمرده نمی‌شود): {string.Join("، ", bonus)}", bonus.Length));

        var options = disclosure.Lines.Count(line => line.Kind == FundEquitySecurityType.Option);
        if (options > 0)
            checks.Add(new("OPTIONS_IN_EQUITY", "warning", $"{options} اختیار معامله در شیت سهام؛ با نوع «اختیار» ثبت می‌شود", options));

        var mismatches = issues.Count(issue => issue.Code == "PREVIOUS_MONTH_MISMATCH");
        checks.Add(!previousMonthOnFile
            ? new("PREVIOUS_MONTH", "info", "گزارش ماه قبل ثبت نشده؛ تغییرات از ستون‌های اول دوره، خرید و فروش همین فایل است")
            : mismatches == 0
                ? new("PREVIOUS_MONTH", "ok", "ابتدای این گزارش با پایان گزارش ماه قبل یکی است")
                : new("PREVIOUS_MONTH", "warning", $"{mismatches} نماد با پایان گزارش ماه قبل نمی‌خواند", mismatches));

        if (issues.Any(issue => issue.Code == FundDisclosureIssueCodes.ExternalLinksIgnored))
            checks.Add(new("EXTERNAL_LINKS", "info", FundDisclosureIssueCodes.ExternalLinksIgnoredMessage));

        var blocking = issues.Where(issue => issue.Severity == FundDisclosureIssueSeverity.Blocking).ToArray();
        foreach (var issue in blocking) checks.Add(new(issue.Code, "error", issue.Message));
        return checks;
    }
}
