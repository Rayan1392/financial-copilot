using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 179 T4: preview and confirm of the monthly import, with an in-memory store.</summary>
public sealed class FundPortfolioImportUseCases179Tests
{
    private static readonly Guid FundInstrument = Guid.NewGuid();
    private static readonly Guid FoladInstrument = Guid.NewGuid();
    private const string Actor = "admin-1";

    private readonly InMemoryStore store = new();
    private readonly FakeCatalog catalog = new(
        new FundInstrumentRef(FundInstrument, "اهرم", "صندوق اهرمی مفید", "IRTKMOFD0001"),
        new FundInstrumentRef(FoladInstrument, "فولاد", "فولاد مبارکه اصفهان", "IRO1FOLD0001"));
    private readonly ManualClock clock = new(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
    private readonly CountingNotifier notifier = new();
    private readonly FakeReader reader = new();

    private PreviewFundPortfolioImportUseCase Preview => new(reader, store, catalog, clock);
    private ConfirmFundPortfolioImportUseCase Confirm => new(reader, store, catalog, notifier, clock);

    private static byte[] File(int seed) => [80, 75, (byte)seed];

    private static FundDisclosureLine Line(string name, decimal begin, decimal bought, decimal sold, decimal end, int row = 10, decimal? cost = 1_000m) =>
        new(FundDisclosureSection.Equity, FundInstrumentKindRule.Classify(FundDisclosureSection.Equity, FundSecurityName.Normalize(name)),
            name, FundSecurityName.Normalize(name), "سهام", 1, row, begin, null, null, bought, bought > 0 ? cost : null, sold, null,
            end, 10m, null, end * 10m, 0.01m);

    private static FundMonthlyDisclosure Disclosure(string periodEnd, DateOnly date, params FundDisclosureLine[] lines) =>
        new("صندوق سرمایه گذاری اهرمی مفید", periodEnd, date, null, null, 1_000_000m, FundTotalAssetsSource.FormulaDenominator,
            [new FundDisclosureSheet(1, "سهام", "Equity")], lines, [], []);

    private async Task<FundImportPreview> PreviewAsync(byte[] file, FundMonthlyDisclosure disclosure)
    {
        reader.Next = disclosure;
        var result = await Preview.ExecuteAsync(file, "report.xlsx", "application/octet-stream", Actor, CancellationToken.None);
        Assert.Equal(FundImportFailure.None, result.Failure);
        return result.Preview!;
    }

    private Task<FundImportConfirmResult> ConfirmAsync(Guid previewId, Guid? fundId = null, bool replace = false, params FundImportMappingChoice[] mappings) =>
        Confirm.ExecuteAsync(new FundImportConfirmRequest(previewId, fundId,
            fundId is null ? new FundImportNewFund(FundInstrument, "صندوق اهرمی مفید", ["اهرم"]) : null,
            mappings, replace, Actor, "corr"), CancellationToken.None);

    private static readonly DateOnly Aban = new(2026, 11, 21);
    private static readonly DateOnly Mehr = new(2026, 10, 22);

    [Fact]
    public async Task Preview_OfTheRealWorkbook_ProposesNoFundAndCanConfirm()
    {
        var bytes = System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx"));
        var result = await new PreviewFundPortfolioImportUseCase(new MonthlyDisclosureWorkbookReader(), store, catalog, clock)
            .ExecuteAsync(bytes, "ahrom.xlsx", "", Actor, CancellationToken.None);

        Assert.True(result.Preview!.CanConfirm);
        Assert.Null(result.Preview.ProposedFund);
        Assert.Equal(6, result.Preview.Changes.NewEntries);
        Assert.Contains(result.Preview.Checks, check => check.Code == "PREVIOUS_MONTH" && check.Status == "info");
        Assert.Single(store.Files);
    }

    [Fact]
    public async Task Preview_RejectsANonXlsxName()
    {
        var result = await Preview.ExecuteAsync(File(1), "report.xls", "", Actor, CancellationToken.None);
        Assert.Equal(FundImportFailure.InvalidFile, result.Failure);
    }

    [Fact]
    public async Task Confirm_ImportsANewFund_AndReplayingTheSamePreviewDoesNotImportTwice()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 50, 0, 150)));

        var first = await ConfirmAsync(preview.PreviewId);
        var again = await ConfirmAsync(preview.PreviewId);

        Assert.Equal(FundImportOutcome.Imported, first.Outcome);
        Assert.Equal(1, first.Revision);
        Assert.Equal(0, first.UnresolvedCount); // the catalog matched «فولاد مبارکه اصفهان»
        Assert.Equal(first.ReportId, again.ReportId);
        Assert.Single(store.Reports);
        Assert.Equal(1, notifier.Calls);
        Assert.Equal(FoladInstrument, store.Reports[0].Commit.ResolvedInstruments["فولاد مبارکه اصفهان"]);
    }

    [Fact]
    public async Task SameFileAgain_IsAlreadyImported()
    {
        var disclosure = Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 50, 0, 150));
        await ConfirmAsync((await PreviewAsync(File(1), disclosure)).PreviewId);

        var second = await PreviewAsync(File(1), disclosure);
        var result = await ConfirmAsync(second.PreviewId, store.Funds[0].FundId);

        Assert.NotNull(second.AlreadyImported);
        Assert.False(second.CanConfirm);
        Assert.Equal(FundImportOutcome.AlreadyImported, result.Outcome);
        Assert.Single(store.Reports);
    }

    [Fact]
    public async Task SameMonthOtherFile_NeedsReplace_ThenIsRevisionTwo()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 50, 0, 150)))).PreviewId);
        var fundId = store.Funds[0].FundId;
        var corrected = await PreviewAsync(File(2), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 60, 0, 160)));

        var refused = await ConfirmAsync(corrected.PreviewId, fundId);
        var replaced = await ConfirmAsync(corrected.PreviewId, fundId, replace: true);

        Assert.NotNull(corrected.ExistingMonth);
        Assert.Equal(FundImportFailure.MonthExists, refused.Failure);
        Assert.Equal(FundImportOutcome.Replaced, replaced.Outcome);
        Assert.Equal(2, replaced.Revision);
        Assert.Single(store.Reports, report => report.Active);
    }

    [Fact]
    public async Task AdminMapping_IsReusedByTheNextPreview_AndAPartlyPaidLineLinksToItsMainName()
    {
        // Written without parentheses: the fake catalog runs the real matcher, whose base-name step (BUG-095) would match «… (50% تادیه)».
        var disclosure = Disclosure("1405/08/30", Aban,
            Line("سرمایه گذاری نامعلوم", 0, 10, 0, 10, row: 11),
            Line("فولاد مبارکه اصفهان 50% تادیه", 0, 5, 0, 5, row: 12));
        var preview = await PreviewAsync(File(1), disclosure);
        Assert.Equal(2, preview.Unresolved.Count);

        await ConfirmAsync(preview.PreviewId, mappings:
        [
            new FundImportMappingChoice("سرمایه گذاری نامعلوم", FoladInstrument, null),
            new FundImportMappingChoice("فولاد مبارکه اصفهان 50% تادیه", null, "فولاد مبارکه اصفهان")
        ]);
        var next = await PreviewAsync(File(2), Disclosure("1405/09/30", new DateOnly(2026, 12, 21), disclosure.Lines.ToArray()));

        Assert.Empty(next.Unresolved);
        Assert.Equal("n:فولاد مبارکه اصفهان", store.Mappings["فولاد مبارکه اصفهان 50% تادیه"].Key);
    }

    [Fact]
    public async Task PreviousMonthCheck_WarnsWhenThisBeginningDiffersFromTheStoredEnding()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/07/30", Mehr, Line("فولاد مبارکه اصفهان", 0, 100, 0, 100)))).PreviewId);
        var next = await PreviewAsync(File(2), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 90, 0, 0, 90)));

        Assert.True(next.PreviousMonthOnFile);
        Assert.Contains(next.Issues, issue => issue.Code == "PREVIOUS_MONTH_MISMATCH");
        Assert.Contains(next.Checks, check => check.Code == "PREVIOUS_MONTH" && check.Status == "warning");
    }

    [Fact]
    public async Task ExpiredPreview_IsRefused_AndCleanedUpByTheNextPreview()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));
        clock.Advance(PreviewFundPortfolioImportUseCase.PreviewLifetime + TimeSpan.FromSeconds(1));

        var result = await ConfirmAsync(preview.PreviewId);
        await PreviewAsync(File(2), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));

        Assert.Equal(FundImportFailure.PreviewExpired, result.Failure);
        Assert.DoesNotContain(store.Previews.Values, item => item.Id == preview.PreviewId);
    }

    [Fact]
    public async Task OtherAdminsPreview_IsRefused()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));
        var result = await Confirm.ExecuteAsync(new FundImportConfirmRequest(preview.PreviewId, null,
            new FundImportNewFund(FundInstrument, null, []), [], false, "someone-else", "corr"), CancellationToken.None);
        Assert.Equal(FundImportFailure.PreviewNotYours, result.Failure);
    }

    [Fact]
    public async Task BlockedReport_CannotBeConfirmed()
    {
        var blocked = Disclosure("1405/08/30", Aban) with
        {
            Issues = [new FundDisclosureIssue(FundDisclosureIssueSeverity.Blocking, "EQUITY_SHEET_NOT_FOUND", "x")]
        };
        var preview = await PreviewAsync(File(1), blocked);

        Assert.False(preview.CanConfirm);
        Assert.Equal(FundImportFailure.ReportBlocked, (await ConfirmAsync(preview.PreviewId)).Failure);
    }

    [Fact]
    public async Task AliasOfAnotherFund_IsRefused()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 1, 0, 0, 1)))).PreviewId);
        var other = Guid.NewGuid();
        catalog.Add(new FundInstrumentRef(other, "موج", "صندوق موج", "IRTKMOJ00001"));
        var preview = await PreviewAsync(File(2), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 1, 0, 0, 1)) with { FundNameInReport = "صندوق موج" });

        var result = await Confirm.ExecuteAsync(new FundImportConfirmRequest(preview.PreviewId, null,
            new FundImportNewFund(other, null, ["اهرم"]), [], false, Actor, "corr"), CancellationToken.None);

        Assert.Equal(FundImportFailure.AliasTaken, result.Failure);
    }

    // ---- Change codal-fetch-skip-stored: a fund registered from Codal ----

    private Task<FundImportConfirmResult> ConfirmFromCodalAsync(Guid previewId, string symbol, string? companyName) =>
        Confirm.ExecuteAsync(new FundImportConfirmRequest(previewId, null, null, [], false, Actor, "corr",
            new FundImportCodalFund(symbol, companyName)), CancellationToken.None);

    [Fact]
    public async Task CodalFund_InTheCatalog_IsRegisteredAndLinkedToItsFundUnit()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));

        var result = await ConfirmFromCodalAsync(preview.PreviewId, "اهرم", "صندوق سرمایه گذاری اهرمی مفید");

        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        var fund = Assert.Single(store.Funds);
        Assert.Equal(result.FundId, fund.FundId);
        Assert.Equal("اهرم", fund.Symbol);
        Assert.Equal(FundInstrument, fund.TradingInstrumentId);
        Assert.Equal("صندوق سرمایه گذاری اهرمی مفید", fund.OfficialName);
    }

    [Fact]
    public async Task CodalFund_NotInTheCatalog_IsRegisteredWithoutAMarketInstrument()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));

        var result = await ConfirmFromCodalAsync(preview.PreviewId, "عقیق سهام", "صندوق سرمایه گذاری مشترک عقیق");

        // Change unlisted-funds: no exchange symbol; the Codal symbol is where its letters are found.
        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        var fund = Assert.Single(store.Funds);
        Assert.Null(fund.Symbol);
        Assert.Equal("عقیق سهام", fund.CodalSymbol);
        Assert.Null(fund.TradingInstrumentId);
        Assert.True(fund.IsUnlisted);
        Assert.Empty(fund.Aliases);
    }

    [Fact]
    public async Task CodalFund_AlreadyRegistered_IsUsedAsItIs()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/07/30", Mehr, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)))).PreviewId);
        var preview = await PreviewAsync(File(2), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));

        var result = await ConfirmFromCodalAsync(preview.PreviewId, "اهرم", null);

        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        Assert.Equal(store.Funds.Single().FundId, result.FundId);
    }

    // ---- Change fund-selection-by-symbol (BUG-101) ----

    private GetFundImportFundContextUseCase FundContext => new(reader, store, catalog, clock);

    /// <summary>Two funds of one family whose reports carry the same name: «اهرم» (first) and «اهرم۲».</summary>
    private async Task<(Guid First, Guid Second)> TwoFundsWithOneReportNameAsync()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)))).PreviewId);
        var secondInstrument = Guid.NewGuid();
        catalog.Add(new FundInstrumentRef(secondInstrument, "اهرم۲", "صندوق اهرمی مفید ۲", "IRTKMOF20001"));
        var preview = await PreviewAsync(File(2), Disclosure("1405/07/30", Mehr, Line("فولاد مبارکه اصفهان", 0, 50, 0, 50)));
        var second = await Confirm.ExecuteAsync(new FundImportConfirmRequest(preview.PreviewId, null,
            new FundImportNewFund(secondInstrument, null, []), [], false, Actor, "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.Imported, second.Outcome);
        return (store.Funds[0].FundId, second.FundId!.Value);
    }

    [Fact]
    public async Task SameReportNameForTwoFunds_ProposesNoFund_AndListsBoth()
    {
        var (first, second) = await TwoFundsWithOneReportNameAsync();

        var preview = await PreviewAsync(File(3), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 50, 0, 0, 50)));

        Assert.Null(preview.ProposedFund);
        Assert.Null(preview.ExistingMonth); // no «replace» offered for the first fund's Aban report
        Assert.False(preview.PreviousMonthOnFile);
        Assert.Equal(new[] { first, second }.Order(), preview.FundCandidates!.Select(fund => fund.FundId).Order());
    }

    [Fact]
    public async Task ChosenFund_GetsItsOwnContext_AndIsImportedWithoutReplacingTheOtherFundsMonth()
    {
        var (first, second) = await TwoFundsWithOneReportNameAsync();
        var preview = await PreviewAsync(File(3), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 50, 0, 0, 50)));

        var forFirst = (await FundContext.ExecuteAsync(preview.PreviewId, first, Actor, CancellationToken.None)).Context!;
        var forSecond = (await FundContext.ExecuteAsync(preview.PreviewId, second, Actor, CancellationToken.None)).Context!;
        var forNew = (await FundContext.ExecuteAsync(preview.PreviewId, null, Actor, CancellationToken.None)).Context!;
        var result = await ConfirmAsync(preview.PreviewId, second);

        Assert.NotNull(forFirst.ExistingMonth);
        Assert.Null(forSecond.ExistingMonth);
        Assert.True(forSecond.PreviousMonthOnFile); // the second fund's Mehr report, 50 at its end
        Assert.Contains(forSecond.Checks, check => check.Code == "PREVIOUS_MONTH" && check.Status == "ok");
        Assert.Null(forNew.ExistingMonth);
        Assert.Contains(forNew.Checks, check => check.Code == "PREVIOUS_MONTH" && check.Status == "info");
        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        Assert.Equal(second, result.FundId);
        Assert.Equal(2, store.Reports.Count(report => report.Active && report.Commit.Disclosure.PeriodEndDate == Aban));
    }

    [Fact]
    public async Task FundContext_RefusesAnUnknownFund_AnotherAdmin_AndAnExpiredPreview()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)));

        var unknown = await FundContext.ExecuteAsync(preview.PreviewId, Guid.NewGuid(), Actor, CancellationToken.None);
        var notYours = await FundContext.ExecuteAsync(preview.PreviewId, null, "someone-else", CancellationToken.None);
        clock.Advance(PreviewFundPortfolioImportUseCase.PreviewLifetime + TimeSpan.FromSeconds(1));
        var expired = await FundContext.ExecuteAsync(preview.PreviewId, null, Actor, CancellationToken.None);

        Assert.Equal(FundImportFailure.FundNotFound, unknown.Failure);
        Assert.Equal(FundImportFailure.PreviewNotYours, notYours.Failure);
        Assert.Equal(FundImportFailure.PreviewExpired, expired.Failure);
    }

    // ---- Change delete-report ----

    [Fact]
    public async Task DeleteReport_RemovesTheReportAndTellsTheCaches_AndAnUnknownReportIsNotFound()
    {
        var imported = await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 0, 10, 0, 10)))).PreviewId);
        var admin = new FundAdminUseCases(store, catalog, notifier, clock);
        var callsBefore = notifier.Calls;

        var otherFund = await admin.DeleteReportAsync(Guid.NewGuid(), imported.ReportId!.Value, Actor, "corr", CancellationToken.None);
        var deleted = await admin.DeleteReportAsync(imported.FundId!.Value, imported.ReportId.Value, Actor, "corr", CancellationToken.None);
        var again = await admin.DeleteReportAsync(imported.FundId.Value, imported.ReportId.Value, Actor, "corr", CancellationToken.None);

        Assert.Null(otherFund);
        Assert.Equal(("1405/08/30", 1, true), (deleted!.PeriodEndJalali, deleted.LineCount, deleted.WasActive));
        Assert.Null(again);
        Assert.Empty(store.Reports);
        Assert.Equal(callsBefore + 1, notifier.Calls);
    }

    // ---- BUG-095: «نماد بورسی ندارد» ----

    [Fact]
    public async Task ACommodityLine_ComesWithNoListedSymbol_AndAnOrdinaryLineDoesNot()
    {
        var preview = await PreviewAsync(File(1), Disclosure("1405/08/30", Aban,
            Line("شمش طلا", 0, 10, 0, 10, row: 11),
            Line("سرمایه گذاری نامعلوم", 0, 10, 0, 10, row: 12)));

        Assert.True(preview.Unresolved.Single(line => line.RawName == "شمش طلا").NoListedSymbolByDefault);
        Assert.False(preview.Unresolved.Single(line => line.RawName == "سرمایه گذاری نامعلوم").NoListedSymbolByDefault);
    }

    [Fact]
    public async Task NoListedSymbol_IsSaved_AndTheNextPreviewDoesNotAskAgain()
    {
        var disclosure = Disclosure("1405/08/30", Aban, Line("شمش طلا", 0, 10, 0, 10, row: 11));
        var preview = await PreviewAsync(File(1), disclosure);

        var result = await ConfirmAsync(preview.PreviewId, mappings: [new FundImportMappingChoice("شمش طلا", null, null, NoListedSymbol: true)]);
        var next = await PreviewAsync(File(2), Disclosure("1405/09/30", new DateOnly(2026, 12, 21), disclosure.Lines.ToArray()));

        Assert.Equal(0, result.UnresolvedCount);
        var saved = store.Mappings["شمش طلا"];
        Assert.True(saved.NoListedSymbol);
        Assert.Null(saved.TradingInstrumentId);
        Assert.Equal("n:شمش طلا", saved.Key);
        Assert.Empty(next.Unresolved);
    }

    private sealed class FakeReader : IFundMonthlyDisclosureReader
    {
        public FundMonthlyDisclosure? Next { get; set; }
        private readonly Dictionary<string, FundMonthlyDisclosure> byFile = new();

        public FundMonthlyDisclosure Read(byte[] workbook, string originalFileName)
        {
            var key = Convert.ToHexString(workbook);
            if (Next is not null) { byFile[key] = Next; Next = null; }
            return byFile.TryGetValue(key, out var disclosure) ? disclosure : throw new InvalidDataException("unknown file");
        }
    }

    private sealed class FakeCatalog(params FundInstrumentRef[] instruments) : IFundSecurityCatalog
    {
        private readonly List<FundInstrumentRef> all = [.. instruments];

        public void Add(FundInstrumentRef instrument) => all.Add(instrument);

        public Task<FundSecurityResolver> GetResolverAsync(IReadOnlyList<FundIdentity> funds, CancellationToken cancellationToken) =>
            Task.FromResult(new FundSecurityResolver(
                new FundSecurityMatchIndex(all.Select(item => new FundCatalogEntry(item, null, "NO", true))), funds));

        public Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundInstrumentRef>>(all.Where(item => item.Symbol.Contains(query)).Take(limit).ToArray());

        public Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FundInstrumentRef>>(all.Where(item => ids.Contains(item.TradingInstrumentId)).ToDictionary(item => item.TradingInstrumentId));
    }

    private sealed class CountingNotifier : IFundPortfolioChangeNotifier
    {
        public int Calls { get; private set; }
        public void FundsChanged() => Calls++;
    }

    // ---- Change unlisted-funds: a fund with no exchange symbol ----

    private const string PishroReportName = "صندوق سرمایه گذاری مشترک پیشرو مفید";

    private static FundMonthlyDisclosure UnlistedDisclosure(string periodEnd, DateOnly date, string reportName = PishroReportName) =>
        Disclosure(periodEnd, date, Line("فولاد مبارکه اصفهان", 100, 0, 0, 100)) with { FundNameInReport = reportName };

    private Task<FundImportConfirmResult> ConfirmUnlistedAsync(Guid previewId, string? name = null, string? codalSymbol = null, params string[] aliases) =>
        Confirm.ExecuteAsync(new FundImportConfirmRequest(previewId, null, null, [], false, Actor, "corr",
            UnlistedFund: new FundImportUnlistedFund(name, codalSymbol, null, aliases)), CancellationToken.None);

    [Fact]
    public async Task UnlistedFund_IsRegisteredWithoutSymbol_AndTheNextMonthFindsIt()
    {
        var first = await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr));
        Assert.Equal("پیشرو مفید", first.SuggestedShortName);

        var created = await ConfirmUnlistedAsync(first.PreviewId, null, "پیشرو سهام", "پیشرو مفید");

        Assert.Equal(FundImportOutcome.Imported, created.Outcome);
        var fund = Assert.Single(store.Funds);
        Assert.Equal(PishroReportName, fund.NameInReports);
        Assert.Null(fund.Symbol);
        Assert.Null(fund.TradingInstrumentId);
        Assert.Equal("پیشرو سهام", fund.CodalSymbol);
        Assert.Equal(["پیشرو مفید"], fund.Aliases);

        // Month 2 writes the name with Arabic «ي» and a ZWNJ: still the same fund.
        var second = await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban, "صندوق سرمايه‌گذاري مشترک پيشرو مفيد"));
        Assert.Equal(fund.FundId, second.ProposedFund?.FundId);
        var result = await ConfirmAsync(second.PreviewId, second.ProposedFund!.FundId);
        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        Assert.Single(store.Funds);
    }

    [Fact]
    public async Task UnlistedFund_IsFoundByItsCodalSymbolOrAlias_WhenTheReportUsesIt()
    {
        await ConfirmUnlistedAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr))).PreviewId, null, "پیشرو سهام", "پیشرو مفید");

        var byCodal = await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban, "پیشرو سهام"));
        var byAlias = await PreviewAsync(File(3), UnlistedDisclosure("1405/08/30", Aban, "پیشرو مفید"));

        Assert.Equal(store.Funds[0].FundId, byCodal.ProposedFund?.FundId);
        Assert.Equal(store.Funds[0].FundId, byAlias.ProposedFund?.FundId);
    }

    [Theory]
    [InlineData("صندوق سرمايه گذاري مشترك پيشرو مفيد", null)] // ي/ك
    [InlineData("صندوق سرمایه‌گذاری مشترک پیشرو  مفید", null)] // ZWNJ and two spaces
    [InlineData("صندوق دیگر", "پیشرو سهام")] // same Codal symbol
    [InlineData("پیشرو مفید", null)] // the other fund's alias
    public async Task DuplicateUnlistedFund_IsRefused_AndNamesTheExistingFund(string name, string? codalSymbol)
    {
        await ConfirmUnlistedAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr))).PreviewId, null, "پیشرو سهام", "پیشرو مفید");
        var existing = store.Funds.Single();
        var preview = await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban, "صندوق دیگر"));

        var result = await ConfirmUnlistedAsync(preview.PreviewId, name, codalSymbol);

        Assert.Equal(FundImportFailure.FundExists, result.Failure);
        Assert.Equal(existing.FundId, result.FundId);
        Assert.Contains("از قبل با نام", result.Message);
        Assert.Single(store.Funds);
    }

    [Fact]
    public async Task UnlistedFund_AliasOfAnotherFund_IsRefused()
    {
        await ConfirmAsync((await PreviewAsync(File(1), Disclosure("1405/08/30", Aban, Line("فولاد مبارکه اصفهان", 1, 0, 0, 1)))).PreviewId);
        var preview = await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban));

        var result = await ConfirmUnlistedAsync(preview.PreviewId, null, null, "اهرم");

        Assert.Equal(FundImportFailure.FundExists, result.Failure); // «اهرم» is the other fund's symbol
        Assert.Single(store.Funds);
    }

    [Fact]
    public async Task TwoUnlistedFunds_Coexist()
    {
        await ConfirmUnlistedAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/08/30", Aban))).PreviewId);
        var other = await ConfirmUnlistedAsync((await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban, "صندوق سرمایه گذاری مشترک آگاه"))).PreviewId);

        Assert.Equal(FundImportOutcome.Imported, other.Outcome);
        Assert.Equal(2, store.Funds.Count);
        Assert.All(store.Funds, fund => Assert.Null(fund.Symbol));
    }

    [Fact]
    public async Task NewFundAndUnlistedFundTogether_AreRefused()
    {
        var preview = await PreviewAsync(File(1), UnlistedDisclosure("1405/08/30", Aban));
        var result = await Confirm.ExecuteAsync(new FundImportConfirmRequest(preview.PreviewId, null,
            new FundImportNewFund(FundInstrument, null, []), [], false, Actor, "corr",
            UnlistedFund: new FundImportUnlistedFund(null, null, null, [])), CancellationToken.None);

        Assert.Equal(FundImportFailure.FundRequired, result.Failure);
        Assert.Empty(store.Funds);
    }

    [Fact]
    public async Task UnlistedFund_FromCodalThenByHand_IsOneFund()
    {
        await ConfirmFromCodalAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr))).PreviewId, "پیشرو سهام", null);
        var codal = store.Funds.Single();

        var preview = await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban));
        var refused = await ConfirmUnlistedAsync(preview.PreviewId, null, "پیشرو سهام");

        Assert.Equal(codal.FundId, preview.ProposedFund?.FundId); // proposed, so the admin need not create it
        Assert.Equal(FundImportFailure.FundExists, refused.Failure);
        Assert.Equal(codal.FundId, refused.FundId);
    }

    [Fact]
    public async Task UnlistedFund_ByHandThenFromCodal_IsOneFund()
    {
        await ConfirmUnlistedAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr))).PreviewId);
        var manual = store.Funds.Single();

        var result = await ConfirmFromCodalAsync((await PreviewAsync(File(2), UnlistedDisclosure("1405/08/30", Aban))).PreviewId, "پیشرو سهام", null);

        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        Assert.Equal(manual.FundId, result.FundId);
        Assert.Single(store.Funds);
    }

    [Fact]
    public async Task UnlistedFund_FromCodalTwice_IsFoundByItsCodalSymbol()
    {
        await ConfirmFromCodalAsync((await PreviewAsync(File(1), UnlistedDisclosure("1405/07/30", Mehr))).PreviewId, "پیشرو سهام", null);
        var renamed = UnlistedDisclosure("1405/08/30", Aban, "نامی دیگر در گزارش");

        var result = await ConfirmFromCodalAsync((await PreviewAsync(File(2), renamed)).PreviewId, "پیشرو سهام", null);

        Assert.Equal(store.Funds.Single().FundId, result.FundId);
    }

    [Fact]
    public async Task UmbrellaSubFund_WithoutCatalogUnit_KeepsItsNamedSymbolAsAlias()
    {
        var preview = await PreviewAsync(File(1), UnlistedDisclosure("1405/08/30", Aban, "صندوق سورنا غذایی"));

        var result = await Confirm.ExecuteAsync(new FundImportConfirmRequest(preview.PreviewId, null, null, [], false, Actor, "corr",
            new FundImportCodalFund("سورنافود", null, "رویین")), CancellationToken.None);

        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        var fund = Assert.Single(store.Funds);
        Assert.Null(fund.Symbol);
        Assert.Equal("رویین", fund.CodalSymbol);
        Assert.Equal(["سورنافود"], fund.Aliases);
        var match = FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalAttachmentFundResolver.Resolve(
            new FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalAttachment("1", "صورت وضعیت پورتفوی - نماد سورنافود", true),
            new FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch.CodalPortfolioLetter(1, "رویین", "x", "صورت وضعیت پورتفوی", "1405/08/30", false, "1405/09/05", null, null),
            3, [new(fund, fund.CodalSymbol)]);
        Assert.Equal(fund.FundId, match.Fund?.FundId);
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public void Advance(TimeSpan by) => current += by;
        public override DateTimeOffset GetUtcNow() => current;
    }

    private sealed class StoredReport(FundPortfolioImportCommit commit)
    {
        public FundPortfolioImportCommit Commit { get; } = commit;
        public bool Active { get; set; } = true;
        public StoredFundReportRef Ref => new(Commit.ReportId, Commit.Fund.FundId, Commit.Disclosure.PeriodEndDate!.Value,
            Commit.Disclosure.PeriodEndJalali, Commit.Revision, Active, Commit.FileSha256);
    }

    private sealed class InMemoryStore : IFundPortfolioImportStore
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public Dictionary<Guid, FundPortfolioImportPreviewRecord> Previews { get; } = new();
        public List<FundIdentity> Funds { get; } = [];
        public List<StoredReport> Reports { get; } = [];
        public Dictionary<string, FundSecurityMapping> Mappings { get; } = new(StringComparer.Ordinal);

        public Task SaveWorkbookFileAsync(string sha, byte[] content, string name, string type, DateTimeOffset now, CancellationToken ct)
        {
            Files.TryAdd(sha, content);
            return Task.CompletedTask;
        }

        public Task<byte[]?> GetWorkbookFileAsync(string sha, CancellationToken ct) => Task.FromResult(Files.GetValueOrDefault(sha));

        public Task CreatePreviewAsync(FundPortfolioImportPreviewRecord preview, CancellationToken ct)
        {
            Previews[preview.Id] = preview;
            return Task.CompletedTask;
        }

        public Task<FundPortfolioImportPreviewRecord?> GetPreviewAsync(Guid id, CancellationToken ct) => Task.FromResult(Previews.GetValueOrDefault(id));

        public Task MarkPreviewConfirmedAsync(Guid id, Guid reportId, string outcome, CancellationToken ct)
        {
            Previews[id] = Previews[id] with { Status = FundImportPreviewStatus.Confirmed, ConfirmedReportId = reportId, ConfirmedOutcome = outcome };
            return Task.CompletedTask;
        }

        public Task<int> DeleteExpiredPreviewsAsync(DateTimeOffset now, CancellationToken ct)
        {
            var expired = Previews.Values.Where(item => item.Status == FundImportPreviewStatus.Open && item.ExpiresAtUtc <= now).Select(item => item.Id).ToArray();
            foreach (var id in expired) Previews.Remove(id);
            return Task.FromResult(expired.Length);
        }

        public Task<IReadOnlyList<FundIdentity>> GetFundsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<FundIdentity>>(Funds.ToArray());
        public Task<FundIdentity?> GetFundAsync(Guid id, CancellationToken ct) => Task.FromResult(Funds.FirstOrDefault(fund => fund.FundId == id));

        public Task UpdateFundIdentityAsync(FundIdentity identity, DateTimeOffset now, CancellationToken ct)
        {
            Funds[Funds.FindIndex(fund => fund.FundId == identity.FundId)] = identity;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyDictionary<string, FundSecurityMapping>> GetMappingsAsync(IReadOnlyCollection<string> names, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, FundSecurityMapping>>(Mappings.Where(pair => names.Contains(pair.Key)).ToDictionary(StringComparer.Ordinal));

        public Task<StoredFundReportRef?> FindReportByFileAsync(string sha, CancellationToken ct) =>
            Task.FromResult(Reports.FirstOrDefault(report => report.Commit.FileSha256 == sha)?.Ref);

        public Task<StoredFundReportRef?> GetActiveReportAsync(Guid fundId, DateOnly end, CancellationToken ct) =>
            Task.FromResult(Reports.FirstOrDefault(report => report.Active && report.Ref.FundId == fundId && report.Ref.PeriodEndDate == end)?.Ref);

        public Task<int> GetLatestRevisionAsync(Guid fundId, DateOnly end, CancellationToken ct) =>
            Task.FromResult(Reports.Where(report => report.Ref.FundId == fundId && report.Ref.PeriodEndDate == end).Select(report => report.Commit.Revision).DefaultIfEmpty(0).Max());

        public Task<(StoredFundReportRef Report, IReadOnlyList<FundStoredPosition> Positions)?> GetPreviousMonthAsync(Guid fundId, DateOnly end, CancellationToken ct)
        {
            var report = Reports.Where(item => item.Active && item.Ref.FundId == fundId && item.Ref.PeriodEndDate < end)
                .OrderByDescending(item => item.Ref.PeriodEndDate).FirstOrDefault();
            return Task.FromResult<(StoredFundReportRef, IReadOnlyList<FundStoredPosition>)?>(report is null ? null : (report.Ref,
                report.Commit.Disclosure.Lines.Select(line => new FundStoredPosition(line.NormalizedName,
                    report.Commit.ResolvedInstruments.TryGetValue(line.NormalizedName, out var id) ? id : null, line.EndingQuantity)).ToArray()));
        }

        public Task CommitImportAsync(FundPortfolioImportCommit commit, CancellationToken ct)
        {
            if (commit.IsNewFund) Funds.Add(commit.Fund);
            if (commit.SupersedesReportId is { } old) Reports.Single(report => report.Commit.ReportId == old).Active = false;
            Reports.Add(new StoredReport(commit));
            foreach (var mapping in commit.NewMappings) Mappings[mapping.NormalizedName] = mapping;
            Previews[commit.PreviewId] = Previews[commit.PreviewId] with
            {
                Status = FundImportPreviewStatus.Confirmed, ConfirmedReportId = commit.ReportId,
                ConfirmedOutcome = commit.SupersedesReportId is null ? "Imported" : "Replaced"
            };
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FundAdminSummary>> ListFundSummariesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FundAdminReport>> ListReportsAsync(Guid fundId, CancellationToken ct) => throw new NotSupportedException();

        public Task<FundDeletedReport?> DeleteReportAsync(Guid fundId, Guid reportId, string actorId, string correlationId, DateTimeOffset now, CancellationToken ct)
        {
            var report = Reports.FirstOrDefault(item => item.Commit.ReportId == reportId && item.Commit.Fund.FundId == fundId);
            if (report is null) return Task.FromResult<FundDeletedReport?>(null);
            Reports.Remove(report);
            return Task.FromResult<FundDeletedReport?>(new FundDeletedReport(reportId, fundId, report.Ref.PeriodEndDate, report.Ref.PeriodEndJalali,
                report.Commit.Revision, report.Active, report.Commit.OriginalFileName, report.Commit.Disclosure.Lines.Count));
        }
    }
}
