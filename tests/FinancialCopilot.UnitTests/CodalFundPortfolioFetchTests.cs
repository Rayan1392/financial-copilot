using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 179 «codal-fetch»: title and fund rules, the Codal parsers, and one run against fakes.</summary>
public sealed partial class CodalFundPortfolioFetchTests
{
    private static FundIdentity Fund(string symbol, params string[] aliases) =>
        new(Guid.NewGuid(), "صندوق سرمایه گذاری بخشی صنایع سورنا", null, symbol, Guid.NewGuid(), aliases);

    private static CodalPortfolioLetter Letter(long tracingNo, string symbol, string period = "1405/08/30", bool correction = false, string published = "1405/09/04 17:34:08") =>
        new(tracingNo, symbol, "company", "t", period, correction, published, "/Reports/Attachment.aspx?LetterSerial=x", "https://www.codal.ir/l");

    // ---- Title ----

    [Theory]
    [InlineData("صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به  ۱۴۰۵/۰۸/۳۰", "1405/08/30", false)]
    [InlineData("صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به ۱۴۰۵/۰۷/۳۰(اصلاحیه)", "1405/07/30", true)]
    [InlineData("صورت وضعيت پرتفوي ماهانه منتهي به 1405/8/30", "1405/08/30", false)]
    public void Title_OfAPortfolioLetter_GivesThePeriodEndAndTheCorrectionFlag(string title, string period, bool correction)
    {
        Assert.True(CodalPortfolioTitle.TryParse(title, out var end, out var isCorrection));
        Assert.Equal(period, end);
        Assert.Equal(correction, isCorrection);
    }

    [Theory]
    [InlineData("گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به  ۱۴۰۵/۰۸/۳۰")]
    [InlineData("اطلاعیه نرخ بازدهی واحدهای عادی صندوق")]
    [InlineData("صورت وضعیت پورتفوی بدون تاریخ")]
    public void Title_OfAnotherLetter_IsNotAPortfolio(string title) =>
        Assert.False(CodalPortfolioTitle.TryParse(title, out _, out _));

    // ---- Fund of a workbook ----

    [Theory]
    [InlineData("صورت وضعيت پرتفوي صندوق سرمايه‌گذاري دوره يک ماهه منتهي به 1405/08/30- نماد سورنافود", "سورنافود")]
    [InlineData("صورت وضعيت پرتفوي صندوق سرمايه‌گذاري دوره يک ماهه منتهي به 1405/08/30- نماد رويين", "رویین")]
    [InlineData("گزارش صورت وضعيت پرتفوي ماهانه منتهي به 30 آبان 1405 صندوق سرمايه گذاري کالايي کهکشان فيروزه(نقرابي)", "نقرابی")]
    [InlineData("صورت وضعيت پرتفو ماهانه منتهي به 30 آبان 1405 (طعام)", "طعام")]
    public void NamedSymbol_IsReadFromTheDescription_WithArabicLettersAsPersian(string description, string symbol) =>
        Assert.Equal(symbol, CodalAttachmentFundResolver.NamedSymbol(description));

    [Theory]
    [InlineData("صورت وضعيت پرتفوي صندوق سرمايه‌گذاري ثروت داريوش منتهي به 1405/08/30")]
    [InlineData("صورت وضعیت پرتفوی (اصلاحیه)")]
    [InlineData("صورت وضعیت پرتفوی (1405/08/30)")]
    public void NamedSymbol_IsNullWhenTheDescriptionNamesNone(string description) =>
        Assert.Null(CodalAttachmentFundResolver.NamedSymbol(description));

    [Fact]
    public void UmbrellaLetter_RoutesEachWorkbookToItsSubFund_AndNeverByReportName()
    {
        var food = new CodalFund(Fund("سورنافود"), "رویین");
        var royin = new CodalFund(Fund("رویین"), null);
        var funds = new[] { food, royin };
        var letter = Letter(1, "رویین");

        var first = CodalAttachmentFundResolver.Resolve(new CodalAttachment("a", "… منتهي به 1405/08/30- نماد سورنافود", true), letter, 3, funds);
        var second = CodalAttachmentFundResolver.Resolve(new CodalAttachment("b", "… منتهي به 1405/08/30- نماد امگا", true), letter, 3, funds);
        var third = CodalAttachmentFundResolver.Resolve(new CodalAttachment("c", "… منتهي به 1405/08/30", true), letter, 3, funds);

        Assert.Equal(food.Fund.FundId, first.Fund!.FundId);
        Assert.Equal(CodalFundResolution.NotRegistered, second.Resolution);
        Assert.Equal("امگا", second.NamedSymbol);
        Assert.Equal(CodalFundResolution.NotDetected, third.Resolution);
    }

    [Fact]
    public void SingleWorkbookLetter_UsesTheLetterSymbol_OrTheOnlyFundUnderThatCodalSymbol()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        var food = new CodalFund(Fund("سورنافود"), "رویین");
        var plain = new CodalAttachment("a", "صورت وضعيت پرتفوي منتهي به 1405/08/30", true);

        Assert.Equal(dariush.Fund.FundId, CodalAttachmentFundResolver.Resolve(plain, Letter(1, "داريوش"), 1, [dariush, food]).Fund!.FundId);
        Assert.Equal(food.Fund.FundId, CodalAttachmentFundResolver.Resolve(plain, Letter(2, "رویین"), 1, [dariush, food]).Fund!.FundId);
        Assert.Equal(CodalFundResolution.NotRegistered, CodalAttachmentFundResolver.Resolve(plain, Letter(3, "ویستا"), 1, [dariush, food]).Resolution);
    }

    // ---- Codal parsers (sanitised shapes of the responses verified 2026-12-04) ----

    private const string SearchJson = """
        {"Total":2,"Page":1,"Letters":[
          {"TracingNo":1645889,"Symbol":"رویین","CompanyName":"بخشی صنایع سورنا","Title":"صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به  ۱۴۰۵/۰۸/۳۰","LetterCode":"","PublishDateTime":"۱۴۰۵/۰۹/۰۴ ۱۷:۳۴:۰۸","AttachmentUrl":"/Reports/Attachment.aspx?LetterSerial=KLH%3d%3d","Url":"/Reports/Attachment.aspx?LetterSerial=KLH%3d%3d"},
          {"TracingNo":1633094,"Symbol":"رویین","CompanyName":"بخشی صنایع سورنا","Title":"اطلاعیه نرخ بازدهی","LetterCode":"","PublishDateTime":"۱۴۰۵/۰۸/۲۰ ۱۶:۰۵:۲۲","AttachmentUrl":"","Url":""}
        ],"IsAttacker":false}
        """;

    [Fact]
    public void SearchParser_ReadsLetters_AndStopsOnIsAttacker()
    {
        var result = CodalSearchParser.Parse(SearchJson);
        Assert.Equal(1, result.PageCount);
        Assert.Equal(1645889, result.Letters[0].TracingNo);

        var blocked = Assert.Throws<CodalSourceException>(() => CodalSearchParser.Parse("""{"Total":0,"Page":0,"Letters":[],"IsAttacker":true}"""));
        Assert.Equal(CodalSourceFailure.Blocked, blocked.Failure);
        var xml = Assert.Throws<CodalSourceException>(() => CodalSearchParser.Parse("<SearchReportListDto/>"));
        Assert.Equal(CodalSourceFailure.UnexpectedResponse, xml.Failure);
    }

    private const string AttachmentHtml = """
        <table id="dgAttachmentList"><tbody>
        <tr class="GridHeader"><td>&nbsp;</td><td>شرح</td><td>تاریخ افزوده شدن</td></tr>
        <tr class="GridItem" onmouseover="GridRowSelect(dgAttachmentList, 0);" onclick="window.open('DownloadFile.aspx?id=2QNbZHqu4PuMbYSd49KJmw%3d%3d');" style="height:21px;">
          <td><img id="x" src="../Images/xls.gif" />&nbsp;</td><td align="right">صورت وضعيت پرتفوي صندوق سرمايه&#8204;گذاري دوره يک ماهه منتهي به 1405/08/30- نماد سورنافود</td><td>1405/09/04 17:30</td></tr>
        <tr class="GridItem" onclick="window.open('DownloadFile.aspx?id=vNMyW5LMDOqJszoQYWyI7g%3d%3d');">
          <td><img src="../Images/pdf.gif" /></td><td>گزارش حسابرس</td><td>1405/09/04 17:31</td></tr>
        </tbody></table>
        """;

    [Fact]
    public void AttachmentPageParser_ReadsIdsDescriptionsAndWorkbookIcons()
    {
        var files = CodalAttachmentPageParser.Parse(AttachmentHtml);

        Assert.Equal(2, files.Count);
        Assert.Equal("2QNbZHqu4PuMbYSd49KJmw%3d%3d", files[0].AttachmentId);
        Assert.True(files[0].IsWorkbook);
        Assert.EndsWith("نماد سورنافود", files[0].Description);
        Assert.False(files[1].IsWorkbook);
        Assert.Throws<CodalSourceException>(() => CodalAttachmentPageParser.Parse("<html>challenge</html>"));
    }

    [Fact]
    public void FileName_FromCodalsLatin1Header_IsReadAsUtf8()
    {
        var header = "attachment;filename=\"" + System.Text.Encoding.Latin1.GetString(System.Text.Encoding.UTF8.GetBytes("1405-08 پرتفوی آبان اهرم.xlsx")) + "\"";
        Assert.Equal("1405-08 پرتفوی آبان اهرم.xlsx", CodalFileName.FromContentDisposition(header));
    }

    // ---- A run against fakes ----

    private sealed class FakeSource : ICodalFundDisclosureSource
    {
        public Dictionary<string, List<CodalPortfolioLetter>> Letters { get; } = new();
        public Dictionary<long, List<CodalAttachment>> Attachments { get; } = new();
        public List<string> Downloads { get; } = [];
        /// <summary>BUG-127: real workbook bytes by attachment id (else the id's own bytes).</summary>
        public Dictionary<string, byte[]> Files { get; } = new();
        public CodalSourceException? FailSearch { get; set; }
        public Dictionary<string, CodalSourceException> FailSearchOf { get; } = new();
        public Dictionary<long, CodalSourceException> FailAttachmentsOf { get; } = new();
        public Dictionary<string, CodalSourceException> FailDownloadOf { get; } = new();
        public List<long> AttachmentCalls { get; } = [];
        /// <summary>Explicit pages of the market-wide list; when empty, one page of all <see cref="Letters"/>, newest (highest TracingNo) first.</summary>
        public List<List<CodalPortfolioLetter>> Pages { get; } = [];
        public Dictionary<int, CodalSourceException> FailListPage { get; } = new();
        public List<int> ListCalls { get; } = [];

        public Task<CodalLetterPage> ListPortfolioLettersAsync(int page, CancellationToken ct)
        {
            ListCalls.Add(page);
            if (FailSearch is { } blocked) throw blocked;
            if (FailListPage.TryGetValue(page, out var failure)) throw failure;
            var pages = Pages.Count > 0 ? Pages : [Letters.Values.SelectMany(list => list).OrderByDescending(letter => letter.TracingNo).ToList()];
            return Task.FromResult(new CodalLetterPage(page <= pages.Count ? pages[page - 1] : [], pages.Count));
        }

        public Task<IReadOnlyList<CodalPortfolioLetter>> FindPortfolioLettersAsync(string codalSymbol, int from, CancellationToken ct) =>
            (FailSearch ?? FailSearchOf.GetValueOrDefault(codalSymbol)) is { } failure ? throw failure
            : Task.FromResult<IReadOnlyList<CodalPortfolioLetter>>(Letters.TryGetValue(codalSymbol, out var list) ? list : []);

        public Task<IReadOnlyList<CodalAttachment>> GetAttachmentsAsync(CodalPortfolioLetter letter, CancellationToken ct)
        {
            AttachmentCalls.Add(letter.TracingNo);
            return FailAttachmentsOf.TryGetValue(letter.TracingNo, out var failure) ? throw failure
                : Task.FromResult<IReadOnlyList<CodalAttachment>>(Attachments.TryGetValue(letter.TracingNo, out var list) ? list : []);
        }

        public Task<CodalDownloadedFile> DownloadAsync(CodalAttachment attachment, CancellationToken ct)
        {
            if (FailDownloadOf.TryGetValue(attachment.AttachmentId, out var failure)) throw failure;
            Downloads.Add(attachment.AttachmentId);
            return Task.FromResult(new CodalDownloadedFile(Files.TryGetValue(attachment.AttachmentId, out var bytes)
                ? bytes : System.Text.Encoding.UTF8.GetBytes(attachment.AttachmentId), "f.xlsx", "x"));
        }
    }

    private sealed class FakeStore : ICodalFetchStore
    {
        public List<CodalFund> Funds { get; } = [];
        public List<CodalFetchItem> Items { get; } = [];
        public CodalFetchRunStatus? Finished { get; private set; }
        public string? FinishMessage { get; private set; }

        public List<CodalFetchRun> Queued { get; } = [];
        public CodalFetchRun? Active { get; set; }

        public Task<(CodalFetchRun Run, bool Created)> QueueAsync(CodalFetchRun run, CancellationToken ct)
        {
            if (Active is { } active) return Task.FromResult((active, false));
            Queued.Add(run);
            return Task.FromResult((run, true));
        }
        public Task<DateTimeOffset?> GetLastRunCreatedAtAsync(string requestedBy, CancellationToken ct) =>
            Task.FromResult(Queued.Where(run => run.RequestedBy == requestedBy).Select(run => (DateTimeOffset?)run.CreatedAtUtc).Max());
        public Task<CodalFetchRun?> ClaimQueuedAsync(string owner, DateTimeOffset now, TimeSpan lease, CancellationToken ct) => Task.FromResult<CodalFetchRun?>(null);
        public Task RenewLeaseAsync(Guid runId, DateTimeOffset expiresAtUtc, int l, int a, CancellationToken ct) => Task.CompletedTask;
        public List<CodalFetchProgress> Progress { get; } = [];
        public Task MarkProgressAsync(Guid runId, CodalFetchProgress progress, CancellationToken ct) { Progress.Add(progress); return Task.CompletedTask; }
        public Task FinishAsync(Guid runId, CodalFetchRunStatus status, string? message, DateTimeOffset now, int l, int a, CancellationToken ct)
        {
            Finished = status;
            FinishMessage = message;
            return Task.CompletedTask;
        }
        public Task<int> AbandonExpiredAsync(DateTimeOffset now, CancellationToken ct) => Task.FromResult(0);
        public Task AddItemAsync(CodalFetchItem item, CancellationToken ct) { Items.Add(item); return Task.CompletedTask; }
        public Task<IReadOnlySet<string>> GetSettledKeysAsync(IReadOnlyCollection<long> tracingNos, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(Items.Where(item => CodalFetchOutcomes.IsSettled(item.Outcome))
                .Select(item => CodalFetchRunner.Key(item.TracingNo, item.AttachmentId)).ToHashSet());
        public Task<CodalFetchRunView?> GetRunAsync(Guid runId, CancellationToken ct) => Task.FromResult<CodalFetchRunView?>(null);
        public Task<CodalFetchRunView?> GetLatestRunAsync(CancellationToken ct) => Task.FromResult<CodalFetchRunView?>(null);
        public Task<IReadOnlyList<CodalFund>> GetFundsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<CodalFund>>(Funds.ToList());
        public Task<bool> SetCodalSymbolAsync(Guid fundId, string? codalSymbol, DateTimeOffset now, CancellationToken ct)
        {
            var index = Funds.FindIndex(fund => fund.Fund.FundId == fundId);
            if (index >= 0) Funds[index] = Funds[index] with { CodalSymbol = codalSymbol };
            return Task.FromResult(index >= 0);
        }

        /// <summary>Active reports (fund, period end) the run should find stored.</summary>
        public HashSet<(Guid, DateOnly)> ActivePeriods { get; } = [];
        public List<CodalStopPoint> StopPoints { get; } = [];

        public Task<CodalLetterHistory> GetLetterHistoryAsync(IReadOnlyCollection<Guid> fundIds, IReadOnlyCollection<DateOnly> periodEnds,
            IReadOnlyCollection<long> tracingNos, CancellationToken ct)
        {
            var settled = Items.Where(item => CodalFetchOutcomes.IsSettled(item.Outcome) && item.FundId is not null && tracingNos.Contains(item.TracingNo))
                .Select(item => (item.TracingNo, item.FundId!.Value)).ToHashSet();
            var settledKeys = Items.Where(item => CodalFetchOutcomes.IsSettled(item.Outcome)).Select(item => (item.TracingNo, item.AttachmentId)).ToHashSet();
            var waiting = Items.Where(item => item.Outcome == CodalFetchOutcome.FundNotRegistered && tracingNos.Contains(item.TracingNo) &&
                                              !settledKeys.Contains((item.TracingNo, item.AttachmentId))).Select(item => item.TracingNo).ToHashSet();
            return Task.FromResult(new CodalLetterHistory(ActivePeriods.Where(pair => fundIds.Contains(pair.Item1) && periodEnds.Contains(pair.Item2)).ToHashSet(),
                settled, waiting));
        }

        public Task<CodalFetchItem?> GetItemAsync(Guid itemId, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(item => item.Id == itemId));
        public Task<bool> UpdateUnsettledItemAsync(CodalFetchItem item, CancellationToken ct)
        {
            var index = Items.FindIndex(row => row.Id == item.Id);
            if (index < 0 || CodalFetchOutcomes.IsSettled(Items[index].Outcome)) return Task.FromResult(false);
            Items[index] = item;
            return Task.FromResult(true);
        }

        public Task<CodalStopPoint?> GetStopPointAsync(CancellationToken ct) => Task.FromResult(StopPoints.LastOrDefault());
        public Task SetStopPointAsync(Guid runId, CodalStopPoint stopPoint, CancellationToken ct) { StopPoints.Add(stopPoint); return Task.CompletedTask; }
    }

    /// <summary>The import seen from the run: a file is new once; a month is stored once per fund unless replaced.</summary>
    private sealed class FakeImport : IPreviewFundPortfolioImportUseCase, IConfirmFundPortfolioImportUseCase
    {
        private readonly Dictionary<Guid, string> previews = new();
        public HashSet<string> Files { get; } = new();
        public HashSet<Guid> FundsWithMonth { get; } = new();
        public List<FundImportConfirmRequest> Confirms { get; } = [];
        /// <summary>Called when a confirm registers a fund from Codal (the store then lists it).</summary>
        public Action<CodalFund>? Registered { get; set; }

        public Task<FundImportPreviewResult> ExecuteAsync(byte[] content, string name, string type, string actor, CancellationToken ct)
        {
            var key = System.Text.Encoding.UTF8.GetString(content);
            var id = Guid.NewGuid();
            previews[id] = key;
            var already = Files.Contains(key) ? new StoredFundReportRef(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 21), "1405/08/30", 1, true, key) : null;
            return Task.FromResult(new FundImportPreviewResult(new FundImportPreview(id, DateTimeOffset.UtcNow, name, content.Length, key, null, "1405/08/30",
                new DateOnly(2026, 11, 21), null, null, null, already, null, false, new(0, 0, 0, 0, 0, 0, 0, 0, 0), new(0, 0, 0, 0, 0), [], [], [], [], already is null),
                FundImportFailure.None));
        }

        public Task<FundImportConfirmResult> ExecuteAsync(FundImportConfirmRequest request, CancellationToken ct)
        {
            Confirms.Add(request);
            if (request.FundId is null && request.CodalFund is { } codal)
            {
                var registered = new CodalFund(Fund(codal.Symbol), null);
                Registered?.Invoke(registered);
                request = request with { FundId = registered.Fund.FundId };
            }
            var fund = request.FundId!.Value;
            if (FundsWithMonth.Contains(fund) && !request.ReplaceExisting)
                return Task.FromResult(FundImportConfirmResult.Fail(FundImportFailure.MonthExists, "exists"));
            var replaced = FundsWithMonth.Contains(fund);
            FundsWithMonth.Add(fund);
            Files.Add(previews[request.PreviewId]);
            return Task.FromResult(new FundImportConfirmResult(replaced ? FundImportOutcome.Replaced : FundImportOutcome.Imported, Guid.NewGuid(), fund,
                replaced ? 2 : 1, 10, 2, FundImportFailure.None));
        }
    }

    private readonly FakeSource source = new();
    private readonly FakeStore store = new();
    private readonly FakeImport import = new();

    public CodalFundPortfolioFetchTests() => import.Registered = fund => store.Funds.Add(fund);

    private static readonly DateOnly Aban30 = CodalJalali.ToDate("1405/08/30")!.Value;
    private static readonly CodalFetchSettings Settings = CodalFetchSettings.Default with { Enabled = true };

    private readonly List<FundInstrumentRef> fundUnits = [];

    private CodalFetchRunner Runner(CodalFetchSettings? settings = null) =>
        new(source, store, import, import, settings ?? Settings, TimeProvider.System, new FakeUnits(fundUnits),
            new FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal.WorkbookTextReader());

    private sealed class FakeUnits(List<FundInstrumentRef> units) : ICodalFundUnitCatalog
    {
        public Task<IReadOnlyList<FundInstrumentRef>> GetFundUnitsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FundInstrumentRef>>(units.ToList());
    }

    private static CodalFetchRun Run(Guid? fundId = null) =>
        new(Guid.NewGuid(), CodalFetchRunStatus.Running, "admin", fundId, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, "w", null, null, 0, 0);

    private (CodalFund Food, CodalFund Royin) UmbrellaSetup()
    {
        var food = new CodalFund(Fund("سورنافود"), "رویین");
        var royin = new CodalFund(Fund("رویین"), null);
        store.Funds.AddRange([food, royin]);
        source.Letters["رویین"] = [Letter(10, "رویین")];
        source.Attachments[10] =
        [
            new CodalAttachment("food", "… منتهي به 1405/08/30- نماد سورنافود", true),
            new CodalAttachment("omega", "… منتهي به 1405/08/30- نماد امگا", true),
            new CodalAttachment("royin", "… منتهي به 1405/08/30- نماد رويين", true),
            new CodalAttachment("pdf", "گزارش", false)
        ];
        return (food, royin);
    }

    [Fact]
    public async Task Run_ImportsEachSubFundForItself_RegistersTheUnknownOne_AndASecondRunAsksNothing()
    {
        var (food, royin) = UmbrellaSetup();

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);
        var firstConfirms = import.Confirms.Count;
        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Succeeded, status);
        Assert.Equal(3, firstConfirms);
        Assert.Contains(import.Confirms, request => request.FundId == food.Fund.FundId && !request.ReplaceExisting);
        Assert.Contains(import.Confirms, request => request.FundId == royin.Fund.FundId);
        // Change «codal-fetch-skip-stored» (owner's answer (a)): the sub-fund Sapio did not have is registered from Codal,
        // under the umbrella's Codal symbol and without the umbrella's company name.
        var omega = Assert.Single(import.Confirms, request => request.CodalFund is not null).CodalFund!;
        Assert.Equal("امگا", omega.Symbol);
        Assert.Null(omega.CompanyName);
        Assert.Equal("رویین", store.Funds.Single(fund => fund.Fund.Symbol == "امگا").CodalSymbol);
        Assert.Equal(CodalFetchOutcome.Imported, store.Items.Single(item => item.AttachmentId == "omega").Outcome);
        Assert.Equal(3, import.Confirms.Count); // the second run skips the letter: every fund under «رویین» has it
        Assert.Equal([10L], source.AttachmentCalls);
        Assert.Equal(["food", "omega", "royin"], source.Downloads.Order());
        Assert.Contains(store.Items, item => item.TracingNo == 10 && item.Outcome == CodalFetchOutcome.AlreadyStored);
        Assert.DoesNotContain("pdf", source.Downloads);
    }

    [Fact]
    public async Task OneFundRun_TouchesOnlyThatFundsWorkbook()
    {
        var (food, _) = UmbrellaSetup();

        await Runner().ExecuteAsync(Run(food.Fund.FundId), CancellationToken.None);

        Assert.Single(import.Confirms);
        Assert.Equal(food.Fund.FundId, import.Confirms[0].FundId);
        Assert.Single(store.Items);
    }

    [Fact]
    public async Task StoredMonth_IsSkipped_ButACorrectionReplacesIt()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        store.Funds.Add(dariush);
        import.FundsWithMonth.Add(dariush.Fund.FundId);
        store.ActivePeriods.Add((dariush.Fund.FundId, Aban30));
        source.Letters["داریوش"] = [Letter(20, "داریوش"), Letter(21, "داریوش", correction: true)];
        source.Attachments[20] = [new CodalAttachment("orig", "صورت وضعيت پرتفوي منتهي به 1405/08/30", true)];
        source.Attachments[21] = [new CodalAttachment("fix", "صورت وضعيت پرتفوي منتهي به 1405/08/30", true)];

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        // Change «codal-fetch-skip-stored»: the stored month is not even opened.
        Assert.Equal(CodalFetchOutcome.AlreadyStored, store.Items.Single(item => item.TracingNo == 20).Outcome);
        Assert.Equal([21L], source.AttachmentCalls);
        Assert.Equal(["fix"], source.Downloads);
        Assert.Equal(CodalFetchOutcome.Replaced, store.Items.Single(item => item.AttachmentId == "fix").Outcome);
        Assert.True(import.Confirms.Single(request => request.ReplaceExisting).FundId == dariush.Fund.FundId);
    }

    [Fact]
    public async Task SameFileAlreadyStored_IsAlreadyImported_WithoutAConfirm()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        store.Funds.Add(dariush);
        import.Files.Add("same");
        source.Letters["داریوش"] = [Letter(30, "داریوش")];
        source.Attachments[30] = [new CodalAttachment("same", "پرتفوی", true)];

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchOutcome.AlreadyImported, store.Items.Single().Outcome);
        Assert.Empty(import.Confirms);
    }

    [Fact]
    public async Task OneFundRun_ReportsTheSymbolAndMonthItIsReading_AndEndsWithAllSymbolsDone()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        var vista = new CodalFund(Fund("ویستا"), null);
        store.Funds.AddRange([vista, dariush]);
        source.Letters["داریوش"] = [Letter(40, "داریوش", "1405/07/30"), Letter(41, "داریوش", "1405/08/30")];
        source.Attachments[40] = [new CodalAttachment("d7", "پرتفوی", true)];
        source.Attachments[41] = [new CodalAttachment("d8", "پرتفوی", true)];

        await Runner().ExecuteAsync(Run(dariush.Fund.FundId), CancellationToken.None);

        Assert.Equal(
        [
            new CodalFetchProgress("داریوش", null, 1, 0),
            new CodalFetchProgress("داریوش", "1405/07/30", 1, 0),
            new CodalFetchProgress("داریوش", "1405/08/30", 1, 0),
            new CodalFetchProgress(null, null, 1, 1)
        ], store.Progress);
    }

    [Fact]
    public async Task BlockedByCodal_StopsTheRunAsFailed_WithTheReason()
    {
        store.Funds.Add(new CodalFund(Fund("داریوش"), null));
        source.FailSearch = new CodalSourceException(CodalSourceFailure.Blocked, "IsAttacker");

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Failed, status);
        Assert.Equal(CodalFetchRunStatus.Failed, store.Finished);
        Assert.Contains("ضدربات", store.FinishMessage);
    }

    [Fact]
    public async Task AttachmentCap_StopsTheRun_AndTheNextRunContinues()
    {
        UmbrellaSetup();

        var first = await Runner(Settings with { MaxAttachmentsPerRun = 1 }).ExecuteAsync(Run(), CancellationToken.None);
        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Failed, first);
        Assert.Equal(3, import.Confirms.Count); // the second run takes the rest, and registers «امگا»
    }

    [Fact]
    public async Task Start_IsRefusedWhenSwitchedOff_OrOutOfRange()
    {
        var off = new CodalFetchAdminUseCases(store, CodalFetchSettings.Default, TimeProvider.System);
        var on = new CodalFetchAdminUseCases(store, Settings, TimeProvider.System);

        Assert.Equal(CodalFetchStartFailure.Disabled, (await off.StartAsync(null, 1, "a", CancellationToken.None)).Failure);
        Assert.Equal(CodalFetchStartFailure.InvalidRange, (await on.StartAsync(null, 13, "a", CancellationToken.None)).Failure);
        Assert.Equal(CodalFetchStartFailure.FundNotFound, (await on.StartAsync(Guid.NewGuid(), 1, "a", CancellationToken.None)).Failure);
        Assert.NotNull((await on.StartAsync(null, 3, "a", CancellationToken.None)).Run);
    }

    // ---- Change «codal-fetch-schedule» ----

    private static readonly CodalScheduleSettings Daily = new(true, 5, 25, 10);

    /// <summary>A Tehran wall-clock time on a Jalali date.</summary>
    private static DateTimeOffset Tehran(int year, int month, int day, int hour, int minute = 0) =>
        new(new System.Globalization.PersianCalendar().ToDateTime(year, month, day, hour, minute, 0, 0), TimeSpan.FromMinutes(210));

    [Theory]
    [InlineData(4, 12, false)]  // before the window
    [InlineData(5, 9, false)]   // first day, before 10:00
    [InlineData(5, 10, true)]   // first day, 10:00
    [InlineData(25, 23, true)]  // last day
    [InlineData(26, 12, false)] // after the window
    public void Schedule_IsDueOnlyInsideTheDaysAndFromTheHour(int day, int hour, bool due) =>
        Assert.Equal(due, CodalFetchSchedule.IsDue(Daily, Tehran(1405, 9, day, hour), null));

    [Fact]
    public void Schedule_RunsOncePerTehranDay_AndIsOffWhenDisabled()
    {
        var now = Tehran(1405, 9, 12, 15);
        Assert.False(CodalFetchSchedule.IsDue(Daily, now, Tehran(1405, 9, 12, 10, 5)));
        Assert.True(CodalFetchSchedule.IsDue(Daily, now, Tehran(1405, 9, 11, 23, 50)));
        // 00:10 Tehran is still the previous UTC day; the Tehran date decides.
        Assert.False(CodalFetchSchedule.IsDue(Daily with { HourTehran = 0 }, Tehran(1405, 9, 12, 0, 30), Tehran(1405, 9, 12, 0, 10)));
        Assert.False(CodalFetchSchedule.IsDue(Daily with { Enabled = false }, now, null));
    }

    private CodalFetchCycle Cycle(DateTimeOffset now, CodalScheduleSettings schedule, bool enabled = true) =>
        new(store, Runner(), Settings with { Enabled = enabled, Schedule = schedule }, new FixedClock(now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }

    [Fact]
    public async Task ScheduledRun_IsQueuedOnceADay_ForAllFunds_AndWaitsForAnActiveManualRun()
    {
        var manual = Run();
        store.Active = manual;
        Assert.Null(await Cycle(Tehran(1405, 9, 12, 10), Daily).QueueScheduledIfDueAsync(CancellationToken.None));

        store.Active = null;
        var queued = await Cycle(Tehran(1405, 9, 12, 11), Daily).QueueScheduledIfDueAsync(CancellationToken.None);
        var again = await Cycle(Tehran(1405, 9, 12, 18), Daily).QueueScheduledIfDueAsync(CancellationToken.None);
        var nextDay = await Cycle(Tehran(1405, 9, 13, 10), Daily).QueueScheduledIfDueAsync(CancellationToken.None);

        Assert.NotNull(queued);
        Assert.Equal(CodalFetchSchedule.Requester, queued.RequestedBy);
        Assert.Null(queued.FundId);
        Assert.Equal(1, queued.MonthsBack);
        Assert.Null(again);
        Assert.NotNull(nextDay);
        Assert.Equal(2, store.Queued.Count);
    }

    [Fact]
    public async Task ScheduledRun_NeedsFetchingSwitchedOn()
    {
        Assert.Null(await Cycle(Tehran(1405, 9, 12, 11), Daily, enabled: false).QueueScheduledIfDueAsync(CancellationToken.None));
        Assert.Empty(store.Queued);
    }

    // ---- BUG-104: one bad symbol, letter or file does not end the run ----

    private static CodalSourceException Malformed() =>
        new(CodalSourceFailure.UnexpectedResponse, "attachments page without the attachment list");

    private CodalFund DariushWithLetters(params long[] tracingNos)
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        store.Funds.Add(dariush);
        source.Letters["داریوش"] = tracingNos.Select(no => Letter(no, "داریوش", period: $"1405/0{no % 10}/30")).ToList();
        foreach (var no in tracingNos)
            source.Attachments[no] = [new CodalAttachment($"f{no}", "صورت وضعيت پرتفوي منتهي به 1405/08/30", true)];
        return dariush;
    }

    [Fact]
    public async Task MalformedAttachmentsPage_IsRecordedWithFundMonthAndLetter_AndTheRunGoesOnToPartialSuccess()
    {
        var dariush = DariushWithLetters(31, 32, 33);
        source.FailAttachmentsOf[32] = Malformed();

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.PartialSuccess, status);
        Assert.Equal(CodalFetchRunStatus.PartialSuccess, store.Finished);
        Assert.Contains("1 مورد", store.FinishMessage);
        var failed = store.Items.Single(item => item.Outcome == CodalFetchOutcome.AttachmentsUnavailable);
        Assert.Equal(32, failed.TracingNo);
        Assert.Equal("1405/02/30", failed.PeriodEndJalali);
        Assert.Equal(dariush.Fund.FundId, failed.FundId);
        Assert.Equal("داریوش", failed.FundSymbol);
        Assert.Equal("https://www.codal.ir/l", failed.LetterUrl);
        Assert.Contains("شکل مورد انتظار", failed.Message);
        Assert.Equal(["f31", "f33"], source.Downloads.Order()); // the letters after it were fetched
        Assert.False(CodalFetchOutcomes.IsSettled(failed.Outcome));
    }

    [Fact]
    public async Task FailedItems_AreRetriedByTheNextRun_AndStoredFilesAreNotStoredAgain()
    {
        DariushWithLetters(31, 32);
        source.FailAttachmentsOf[32] = Malformed();
        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        source.FailAttachmentsOf.Clear();
        var second = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Succeeded, second);
        Assert.Equal(["f31", "f32"], source.Downloads.Order());
        Assert.Equal(2, import.Confirms.Count);
    }

    [Fact]
    public async Task FailedListPage_AndFailedDownload_AreRecorded_AndTheOtherPagesAreFetched()
    {
        DariushWithLetters(41, 42);
        source.Pages.AddRange([[Letter(99, "رویین")], source.Letters["داریوش"].OrderByDescending(letter => letter.TracingNo).ToList()]);
        source.FailListPage[1] = new CodalSourceException(CodalSourceFailure.Unavailable, "search.codal.ir: TaskCanceledException after 3 attempts");
        source.FailDownloadOf["f41"] = new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "HTTP 404 from www.codal.ir/Reports/DownloadFile.aspx");

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.PartialSuccess, status);
        var page = store.Items.Single(item => item.Outcome == CodalFetchOutcome.LettersUnavailable);
        Assert.Equal(CodalFetchRunner.ListSymbol, page.CodalSymbol);
        Assert.Contains("صفحهٔ 1", page.AttachmentDescription);
        Assert.Contains("پاسخ نداد", page.Message);
        var download = store.Items.Single(item => item.Outcome == CodalFetchOutcome.DownloadFailed);
        Assert.Equal("f41", download.AttachmentId);
        Assert.Equal(["f42"], source.Downloads);
        Assert.Empty(store.StopPoints); // what page 1 held is unknown: the next run walks the same pages again
    }

    [Fact]
    public async Task ThreeFailuresInARow_StopTheRun()
    {
        DariushWithLetters(51, 52, 53, 54);
        foreach (var no in new long[] { 52, 53, 54 }) source.FailAttachmentsOf[no] = Malformed(); // newest first: 54, 53, 52

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Failed, status);
        Assert.Contains("پشت‌سرهم", store.FinishMessage);
        Assert.Equal(3, store.Items.Count);
        Assert.Empty(source.Downloads);
    }

    [Fact]
    public async Task ASuccessBetweenFailures_ResetsTheBreaker()
    {
        DariushWithLetters(61, 62, 63, 64, 65);
        foreach (var no in new long[] { 61, 62, 64, 65 }) source.FailAttachmentsOf[no] = Malformed();

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.PartialSuccess, status);
        Assert.Equal(4, store.Items.Count(item => item.Outcome == CodalFetchOutcome.AttachmentsUnavailable));
    }

    [Fact]
    public async Task BlockOnALetter_StopsTheRun_AndNamesTheLetterItStoppedOn()
    {
        DariushWithLetters(71, 72, 73);
        source.FailAttachmentsOf[72] = new CodalSourceException(CodalSourceFailure.Blocked, "verification page from www.codal.ir/Reports/Attachment.aspx after 2 cool-downs");

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Failed, status);
        Assert.Contains("ضدربات", store.FinishMessage);
        Assert.Equal(72, store.Items.Single(item => item.Outcome == CodalFetchOutcome.AttachmentsUnavailable).TracingNo);
        Assert.Equal(["f73"], source.Downloads); // newest first: kept, and nothing after the block
    }

    // ---- Change «codal-fetch-skip-stored»: Codal's portfolio list, and no request for what is stored ----

    [Theory]
    [InlineData("۱۴۰۵/۰۹/۱۱ ۱۵:۳۰:۰۱", "1405/09/11 15:30:01")]
    [InlineData("1405/9/1 8:05", "1405/09/01 08:05:00")]
    [InlineData("1405/09/11", "1405/09/11 00:00:00")]
    public void PublishKey_SortsByTime_WithLatinDigits(string text, string key) => Assert.Equal(key, CodalJalali.PublishKey(text));

    [Fact]
    public void ToDate_ReadsAJalaliPeriodEnd() => Assert.Equal(new DateOnly(2026, 11, 21), CodalJalali.ToDate("1405/08/30"));

    private static CodalLetterHistory History(
        IEnumerable<(Guid, DateOnly)>? active = null, IEnumerable<(long, Guid)>? settled = null, IEnumerable<long>? waiting = null) =>
        new((active ?? []).ToHashSet(), (settled ?? []).ToHashSet(), (waiting ?? []).ToHashSet());

    [Fact]
    public void SkipPolicy_SkipsAStoredPeriod_OpensAMissingOne_AndAnUnknownSymbol()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        var letter = Letter(1, "داريوش"); // Arabic «ي» in Codal's symbol

        Assert.Equal(CodalLetterDecision.Skip, CodalLetterSkipPolicy.Decide(letter, [dariush], History(active: [(dariush.Fund.FundId, Aban30)])));
        Assert.Equal(CodalLetterDecision.Fetch, CodalLetterSkipPolicy.Decide(letter, [dariush], History()));
        Assert.Equal(CodalLetterDecision.Fetch, CodalLetterSkipPolicy.Decide(letter, [], History()));
        Assert.Equal([dariush], CodalLetterSkipPolicy.FundsOf("داريوش", [dariush, new CodalFund(Fund("ویستا"), null)]));
    }

    [Fact]
    public void SkipPolicy_ReadsACorrectionOnce_AndAnUmbrellaUntilEveryFundHasIt()
    {
        var (food, royin) = (new CodalFund(Fund("سورنافود"), "رویین"), new CodalFund(Fund("رویین"), null));
        var correction = Letter(2, "رویین", correction: true);
        var stored = History(active: [(food.Fund.FundId, Aban30), (royin.Fund.FundId, Aban30)]);

        Assert.Equal(CodalLetterDecision.Fetch, CodalLetterSkipPolicy.Decide(correction, [food, royin], stored));
        Assert.Equal(CodalLetterDecision.Skip, CodalLetterSkipPolicy.Decide(correction, [food, royin],
            History(settled: [(2L, food.Fund.FundId), (2L, royin.Fund.FundId)])));
        Assert.Equal(CodalLetterDecision.Fetch, CodalLetterSkipPolicy.Decide(Letter(3, "رویین"), [food, royin],
            History(active: [(food.Fund.FundId, Aban30)])));
        Assert.Equal(CodalLetterDecision.Fetch, CodalLetterSkipPolicy.Decide(Letter(3, "رویین"), [food, royin],
            History(active: [(food.Fund.FundId, Aban30), (royin.Fund.FundId, Aban30)], waiting: [3L])));
    }

    [Fact]
    public async Task EverythingStored_SendsNoRequestBeyondTheList_AndSaysHowManyWereSkipped()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        store.Funds.Add(dariush);
        store.ActivePeriods.Add((dariush.Fund.FundId, Aban30));
        source.Letters["داریوش"] = [Letter(80, "داریوش")];
        source.Attachments[80] = [new CodalAttachment("f80", "پرتفوی", true)];

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Succeeded, status);
        Assert.Empty(source.AttachmentCalls);
        Assert.Empty(source.Downloads);
        Assert.Equal([1], source.ListCalls);
        var skipped = Assert.Single(store.Items);
        Assert.Equal(CodalFetchOutcome.AlreadyStored, skipped.Outcome);
        Assert.Equal(dariush.Fund.FundId, skipped.FundId);
        Assert.False(CodalFetchOutcomes.IsSettled(skipped.Outcome));
        Assert.Contains("1 اطلاعیه از قبل", store.FinishMessage);
    }

    [Fact]
    public async Task HandledCorrection_IsNotReadAgain()
    {
        var dariush = new CodalFund(Fund("داریوش"), null);
        store.Funds.Add(dariush);
        store.ActivePeriods.Add((dariush.Fund.FundId, Aban30));
        import.FundsWithMonth.Add(dariush.Fund.FundId);
        source.Letters["داریوش"] = [Letter(81, "داریوش", correction: true)];
        source.Attachments[81] = [new CodalAttachment("fix", "پرتفوی", true)];

        await Runner().ExecuteAsync(Run(), CancellationToken.None);
        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal([81L], source.AttachmentCalls);
        Assert.Equal(["fix"], source.Downloads);
        Assert.Equal(CodalFetchOutcome.AlreadyStored, store.Items.Last().Outcome);
    }

    private void TwoPagesOfDariush()
    {
        store.Funds.Add(new CodalFund(Fund("داریوش"), null));
        source.Pages.AddRange(
        [
            [Letter(92, "داریوش", "1405/08/30", published: "1405/09/10 10:00:00"), Letter(91, "داریوش", "1405/08/29", published: "1405/09/09 10:00:00")],
            [Letter(90, "داریوش", "1405/08/28", published: "1405/09/08 10:00:00")]
        ]);
        foreach (var no in new long[] { 90, 91, 92 }) source.Attachments[no] = [new CodalAttachment($"f{no}", "پرتفوی", true)];
    }

    [Fact]
    public async Task NextRun_StopsAtThePreviousRunsStopPoint()
    {
        TwoPagesOfDariush();
        await Runner().ExecuteAsync(Run(), CancellationToken.None);
        Assert.Equal([1, 2], source.ListCalls);
        Assert.Equal("1405/09/10 10:00:00", store.StopPoints.Single().PublishedKey);

        source.ListCalls.Clear();
        source.Pages[0].Insert(0, Letter(93, "داریوش", "1405/08/27", published: "1405/09/11 09:00:00"));
        source.Attachments[93] = [new CodalAttachment("f93", "پرتفوی", true)];
        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal([1], source.ListCalls); // page 2 is older than the stop point
        Assert.Equal(["f90", "f91", "f92", "f93"], source.Downloads.Order());
        Assert.Equal("1405/09/11 09:00:00", store.StopPoints.Last().PublishedKey);
    }

    [Fact]
    public async Task NextRun_WalksBackToTheOldestFailedLetter()
    {
        TwoPagesOfDariush();
        source.FailAttachmentsOf[90] = Malformed();
        await Runner().ExecuteAsync(Run(), CancellationToken.None);
        Assert.Equal("1405/09/08 10:00:00", store.StopPoints.Single().PublishedKey);

        source.FailAttachmentsOf.Clear();
        source.ListCalls.Clear();
        var second = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Succeeded, second);
        Assert.Equal([1, 2], source.ListCalls);
        Assert.Equal(["f90", "f91", "f92"], source.Downloads.Order());
    }

    [Fact]
    public async Task AWiderWindow_IgnoresAStopPointThatDoesNotCoverIt()
    {
        TwoPagesOfDariush();
        store.StopPoints.Add(new CodalStopPoint("1405/09/10 10:00:00", CodalJalali.MonthKey(1405, 9)));

        await Runner().ExecuteAsync(Run(), CancellationToken.None); // the window starts in 1405/08

        Assert.Equal([1, 2], source.ListCalls);
    }

    [Fact]
    public async Task ListParser_KeepsOnlyPortfolioLetters_NewestFirst()
    {
        // Not asserted against the live site: a sanitised copy of the verified LetterType=8 answer (2026-12-04).
        var json = """
            {"Total":42365,"Page":2119,"IsAttacker":false,"Letters":[
             {"TracingNo":1650439,"Symbol":"عقیق سهام","CompanyName":"صندوق سرمایه گذاری مشترک عقیق","Title":"صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به ۱۴۰۵/۰۹/۰۶","PublishDateTime":"۱۴۰۵/۰۹/۱۱ ۱۵:۳۰:۰۱","AttachmentUrl":"/Reports/Attachment.aspx?LetterSerial=a","Url":"/Reports/Attachment.aspx?LetterSerial=a"},
             {"TracingNo":1650084,"Symbol":"رشدی کیان","CompanyName":"آوای سهام کیان","Title":"صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به ۱۴۰۵/۰۸/۳۰(اصلاحیه)","PublishDateTime":"۱۴۰۵/۰۹/۱۱ ۰۹:۱۵:۵۴","AttachmentUrl":"/Reports/Attachment.aspx?LetterSerial=b","Url":"/Reports/Attachment.aspx?LetterSerial=b"},
             {"TracingNo":1650001,"Symbol":"عقیق سهام","CompanyName":"x","Title":"اطلاعات و صورت‌های مالی","PublishDateTime":"۱۴۰۵/۰۹/۱۰ ۰۹:۰۰:۰۰","AttachmentUrl":null,"Url":"/x"}]}
            """;
        var handler = new ScriptedHandler(json);

        var page = await Client(handler).ListPortfolioLettersAsync(1, CancellationToken.None);

        Assert.Equal(2119, page.PageCount);
        Assert.Equal([1650439L, 1650084L], page.Letters.Select(letter => letter.TracingNo));
        Assert.Equal("1405/09/06", page.Letters[0].PeriodEndJalali);
        Assert.True(page.Letters[1].IsCorrection);
        Assert.Equal("آوای سهام کیان", page.Letters[1].CompanyName);
    }

    // ---- BUG-104: Codal's verification page ----

    private const string VerificationHtml = """
        <!DOCTYPE html><html lang="fa" dir="rtl"><head><meta charset="utf-8" /><title> تأیید کاربر </title></head>
        <body><div class="modal"><h1>تأیید کاربر</h1></div></body></html>
        """;

    [Fact]
    public void AttachmentPageParser_CallsTheVerificationPageThrottled_AndAnyOtherPageUnexpected()
    {
        Assert.Equal(CodalSourceFailure.Throttled, Assert.Throws<CodalSourceException>(() => CodalAttachmentPageParser.Parse(VerificationHtml)).Failure);
        Assert.Equal(CodalSourceFailure.Throttled, Assert.Throws<CodalSourceException>(() => CodalAttachmentPageParser.Parse(VerificationHtml.Replace("تأیید", "تایید"))).Failure);
        Assert.Equal(CodalSourceFailure.UnexpectedResponse, Assert.Throws<CodalSourceException>(() => CodalAttachmentPageParser.Parse("<html><title>خطا</title></html>")).Failure);
    }

    private sealed class ScriptedHandler(params string[] bodies) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = bodies[Math.Min(Calls++, bodies.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "text/html")
            });
        }
    }

    private static CodalFundDisclosureClient Client(ScriptedHandler handler, int maxThrottleRetries = 2)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new CodalFundPortfolioOptions
        {
            DelayBetweenRequestsMilliseconds = 0, ThrottleCooldownSeconds = 0, MaxThrottleRetries = maxThrottleRetries
        });
        return new CodalFundDisclosureClient(
            new FinancialCopilot.Infrastructure.Financial.Codal.CodalGateway(new HttpClient(handler),
                new FinancialCopilot.Infrastructure.Financial.Codal.CodalRequestGate(TimeProvider.System), options, TimeProvider.System,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<FinancialCopilot.Infrastructure.Financial.Codal.CodalGateway>.Instance),
            options);
    }

    [Fact]
    public async Task Client_WaitsOutTheVerificationPage_AndReadsTheList()
    {
        var handler = new ScriptedHandler(VerificationHtml, AttachmentHtml);

        var files = await Client(handler).GetAttachmentsAsync(Letter(1, "رویین"), CancellationToken.None);

        Assert.Equal(2, files.Count);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task Client_ReportsABlock_WhenTheVerificationPageOutlastsTheCoolDowns()
    {
        var handler = new ScriptedHandler(VerificationHtml);

        var failure = await Assert.ThrowsAsync<CodalSourceException>(() => Client(handler).GetAttachmentsAsync(Letter(1, "رویین"), CancellationToken.None));

        Assert.Equal(CodalSourceFailure.Blocked, failure.Failure);
        Assert.Equal(3, handler.Calls);
    }

    [Fact]
    public async Task Client_CallsAVerificationPageInsteadOfAFileThrottled_NotAnOldXls()
    {
        var failure = await Assert.ThrowsAsync<CodalSourceException>(() =>
            Client(new ScriptedHandler(VerificationHtml), maxThrottleRetries: 0).DownloadAsync(new CodalAttachment("abcd", "x", true), CancellationToken.None));
        var oldXls = await Assert.ThrowsAsync<CodalSourceException>(() =>
            Client(new ScriptedHandler("ÐÏ\u0011à not a zip")).DownloadAsync(new CodalAttachment("abcd", "x", true), CancellationToken.None));

        Assert.Equal(CodalSourceFailure.Blocked, failure.Failure);
        Assert.Equal(CodalSourceFailure.InvalidFile, oldXls.Failure);
    }
}
