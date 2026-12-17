using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-116: Codal workbooks of non-equity funds (commodity, gold, silver, fixed income, project, real estate) and old
/// .xls files, month ending 1405/08/30. Fixtures are the real files downloaded from Codal on 2026-12-06
/// (Fixtures/FundPortfolio/codal-1405-08). The equity regression snapshots were taken on develop 9b97b94 before the change.
/// </summary>
public sealed class FundPortfolioNonEquityWorkbooks116Tests
{
    private static readonly MonthlyDisclosureWorkbookReader Reader = new();

    /// <summary>Equity funds read correctly before BUG-116, with the snapshot of their output then.</summary>
    public static TheoryData<string> EquityRegressionFiles() => new()
    {
        "codal-1405-08/darya.xlsx", "codal-1405-08/rakhsh.xlsx", "codal-1405-08/salam.xlsx",
        "ahrom-1405-08.xlsx", "atlas-1405-08.xlsx", "ebtekar-1405-08.xlsx", "tekpad-1405-08.xlsx"
    };

    /// <summary>
    /// FR-12 / AC-07: the equity part of the output (period, equity lines with every amount, equity issues) is the
    /// snapshot of develop before BUG-116. Set FUND_PORTFOLIO_UPDATE_SNAPSHOTS=1 to rewrite a snapshot deliberately.
    /// </summary>
    [Theory]
    [MemberData(nameof(EquityRegressionFiles))]
    public void EquityFunds_ReadExactlyAsBefore(string file)
    {
        var actual = EquitySnapshot(Reader.Read(Fixture(file), Path.GetFileName(file)));
        var snapshotPath = Path.Combine(SourceFixtureDirectory(), "snapshots-116", Path.GetFileNameWithoutExtension(file) + ".equity.json");
        if (Environment.GetEnvironmentVariable("FUND_PORTFOLIO_UPDATE_SNAPSHOTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(snapshotPath)!);
            File.WriteAllText(snapshotPath, actual, new UTF8Encoding(false));
        }

        Assert.True(File.Exists(snapshotPath), $"snapshot missing: {snapshotPath}");
        Assert.Equal(File.ReadAllText(snapshotPath), actual);
    }

    /// <summary>
    /// AC-02 (opt-in): every Codal sample in FUND_PORTFOLIO_CODAL_SAMPLES previews without a Blocking issue and with a
    /// period in Aban 1405. The folder holds the 36 files of 2026-12-06; the test does nothing when the variable is unset.
    /// </summary>
    [Fact]
    public void AllCodalSamples_PreviewWithoutBlockingIssue_InAban1405()
    {
        var folder = Environment.GetEnvironmentVariable("FUND_PORTFOLIO_CODAL_SAMPLES");
        if (string.IsNullOrWhiteSpace(folder)) return;
        var failures = new List<string>();
        var report = new StringBuilder();
        foreach (var path in Directory.EnumerateFiles(folder).Where(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ||
                                                                         path.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)).Order())
        {
            var name = Path.GetFileName(path);
            try
            {
                var disclosure = Reader.Read(File.ReadAllBytes(path), name);
                report.AppendLine(Summary(name, disclosure));
                if (Environment.GetEnvironmentVariable("FUND_PORTFOLIO_SAMPLES_EQUITY_DIR") is { Length: > 0 } equityDirectory)
                    File.WriteAllText(Path.Combine(equityDirectory, name + ".equity.json"), EquitySnapshot(disclosure), new UTF8Encoding(false));
                if (disclosure.IsBlocked || disclosure.PeriodEndJalali?.StartsWith("1405/08/", StringComparison.Ordinal) != true)
                    failures.Add($"{name}: {disclosure.PeriodEndJalali ?? "—"} {Codes(disclosure, FundDisclosureIssueSeverity.Blocking)}");
            }
            catch (Exception exception)
            {
                report.AppendLine($"{name}: EXCEPTION {exception.GetType().Name}: {exception.Message}");
                failures.Add($"{name}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        if (Environment.GetEnvironmentVariable("FUND_PORTFOLIO_SAMPLES_REPORT") is { Length: > 0 } reportPath)
            File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    // ---- AC-01: one real Codal file per failure category previews without a blocking issue, in Aban 1405 ----

    public static TheoryData<string> CategoryFiles() => new()
    {
        "silver.xlsx", "vbazar.xlsx", "andookhteh.xlsx", "guarantee.xlsx", "narin.xlsx", "noora.xlsx", "fara-algorithm.xlsx",
        "sadaf.xlsx", "hoorsan.xls", "dara-yekom.xlsx"
    };

    [Theory]
    [MemberData(nameof(CategoryFiles))]
    public void CategoryFixture_PreviewsWithoutBlockingIssue_ForAban1405(string file)
    {
        var disclosure = Read(file);

        Assert.False(disclosure.IsBlocked, Issues(disclosure));
        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Message.Contains("Sheet '", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptyEquityTable_IsAWarning_AndTheCommodityCertificateIsRead()
    {
        var disclosure = Read("silver.xlsx");

        var empty = Assert.Single(disclosure.Issues, issue => issue.Code == FundDisclosureIssueCodes.HoldingsTableEmpty && issue.SheetName == " سهام");
        Assert.Equal(FundDisclosureIssueSeverity.Warning, empty.Severity);
        var silver = Assert.Single(disclosure.Lines);
        Assert.Equal(FundDisclosureSection.CommodityCertificates, silver.Section);
        // «گواهی سپرده کالا» row 9 of the Codal file: 14,123,028 units worth 55,401,710,405,898 rial at month end.
        Assert.Equal(14_123_028m, silver.EndingQuantity);
        Assert.Equal(55_401_710_405_898m, silver.EndingValue);
        Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
    }

    [Fact]
    public void ChangeColumnsNamedForTheMonth_AreReadLikeTheDuringPeriodTitle()
    {
        var disclosure = Read("vbazar.xlsx");

        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        Assert.Equal(48, equity.Length);
        Assert.Contains(equity, line => line.PurchasedQuantity > 0);
        Assert.Contains(equity, line => line.SoldQuantity > 0);
        Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
    }

    [Fact]
    public void FundWithoutHoldingsSheets_IsReadFromItsDeposits_WithAWarning()
    {
        var disclosure = Read("andookhteh.xlsx");

        Assert.Empty(disclosure.Lines);
        Assert.Equal(2, disclosure.Deposits.Count);
        Assert.Equal(FundDisclosureIssueSeverity.Warning, Assert.Single(disclosure.Issues, issue => issue.Code == "EQUITY_SHEET_NOT_FOUND").Severity);
    }

    [Fact]
    public void PeriodWrittenAsBeTarikhWithTheMonthsName_IsRead()
    {
        // ' سهام' A3: «به تاریخ 30 آبان 1405».
        Assert.Equal(new DateOnly(2026, 11, 21), Read("guarantee.xlsx").PeriodEndDate);
    }

    [Fact]
    public void DateRowWithDayPastTheMonthsEnd_StillLocatesTheTable()
    {
        // Narin's equity date row says 1405/08/31; Aban has 30 days.
        var disclosure = Read("narin.xlsx");

        Assert.Equal(33, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
        Assert.Equal("1405/07/30", disclosure.PeriodStartJalali);
    }

    [Fact]
    public void NewFund_DateRowWithOnlyTheEndDate_IsAccepted()
    {
        var disclosure = Read("noora.xlsx");

        Assert.Equal(32, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
        Assert.All(disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity), line => Assert.Equal(0m, line.BeginningQuantity));
    }

    [Fact]
    public void HiddenStaleSheets_NeverGiveThePeriodOrHoldings()
    {
        // Fara Algorithm keeps hidden copies of its 1403/12/30 sheets («سهام», «واحدهای صندوق», «اوراق»).
        var disclosure = Read("fara-algorithm.xlsx");

        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        Assert.Equal("1405/07/30", disclosure.PeriodStartJalali);
        Assert.Contains(disclosure.Issues, issue => issue.Code == FundDisclosureIssueCodes.HiddenSheetsIgnored && issue.Severity == FundDisclosureIssueSeverity.Info);
        Assert.Contains(disclosure.Sheets, sheet => sheet.Name == "سهام" && sheet.Role == "Hidden");
        Assert.All(disclosure.Lines, line => Assert.Equal(" سهام", line.SheetName));
    }

    [Fact]
    public void DaraYekom_PeriodComesFromThePortfolioSheets_NotFromTheHelperSheet()
    {
        var disclosure = Read("dara-yekom.xlsx");

        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        Assert.Contains(disclosure.Issues, issue => issue.Code == "COVER_PERIOD_CONFLICT" && issue.Severity == FundDisclosureIssueSeverity.Warning);
    }

    [Fact]
    public void SheetFormattedAcrossThousandsOfColumns_IsReadByItsRealCells()
    {
        // Sadaf's «درآمد سود سهام» is recorded to column XEY; only its real cells count.
        var disclosure = Read("sadaf.xlsx");

        Assert.Equal(45, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
        // Its commodity sheet names the change columns «افزایش» and «کاهش» like deposits; it is still read as commodities.
        Assert.Equal(55_331_433_284m, disclosure.Lines.Where(line => line.Section == FundDisclosureSection.CommodityCertificates).Sum(line => line.EndingValue));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == FundDisclosureIssueCodes.SheetSkippedLimit);
    }

    [Fact]
    public void SheetOverTheColumnLimit_IsSkippedAlone()
    {
        using var package = XlsxWorkbookPackage.Open(Fixture("codal-1405-08/sadaf.xlsx"), new FundPortfolioWorkbookLimits(MaxColumnsPerSheet: 12));
        var wide = package.Sheets.First(sheet => sheet.Name == " سهام").Index;

        var exception = Assert.Throws<WorkbookSheetLimitException>(() => package.ReadCells(wide));
        Assert.Equal(WorkbookSheetLimit.Columns, exception.Limit);
        Assert.NotEmpty(package.ReadCells(package.Sheets.First(sheet => sheet.Name == "Sheet1").Index));
    }

    [Fact]
    public void OldXlsWorkbook_IsReadByItsContent_WithTheSameCellsAsExcelShows()
    {
        var content = Fixture("codal-1405-08/hoorsan.xls");
        var disclosure = Reader.Read(content, "named-anything.bin");

        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        // «سرمایه‌گذاری در سپرده بانکی» rows 9–10 as Excel shows them.
        Assert.Equal([(9, 14_787_518m), (10, 1_222_952_078_891m)], disclosure.Deposits.Select(deposit => (deposit.SourceRow, deposit.Ending ?? 0m)));
        Assert.Equal(".xls", FundWorkbookFormat.Extension(content));
        Assert.Equal(".xlsx", FundWorkbookFormat.Extension(Fixture("codal-1405-08/silver.xlsx")));
        Assert.Null(FundWorkbookFormat.Extension("<html>"u8));
    }

    [Fact]
    public void UnreadableFile_GetsAPersianReason()
    {
        var exception = Assert.Throws<InvalidDataException>(() => Reader.Read("<html></html>"u8.ToArray(), "x.xlsx"));

        Assert.Equal(FundWorkbookFormat.NotAWorkbookMessage, exception.Message);
    }

    [Fact]
    public void ConsistencyChecks_StillRunOnTheSectionsThatExist()
    {
        var disclosure = Read("vbazar.xlsx");

        var flagged = disclosure.Issues.Where(issue => issue.Code == "ROW_NOT_RECONCILED").Select(issue => (issue.SheetName, issue.Address)).ToHashSet();
        Assert.All(disclosure.Lines.Where(line => !flagged.Contains((line.SheetName, $"A{line.SourceRow}"))),
            line => Assert.Equal(0m, line.ReconciliationDifference));
        Assert.All(disclosure.Lines.Where(line => flagged.Contains((line.SheetName, $"A{line.SourceRow}"))),
            line => Assert.NotEqual(0m, line.ReconciliationDifference));
    }

    // ---- Codal: «&#39;» on the attachments page and .xls downloads ----

    [Fact]
    public void CodalAttachmentsPage_WithHtmlEncodedQuotes_ListsTheWorkbook()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "codal-1405-08", "attachment-page-sample.html"));

        var attachment = Assert.Single(CodalAttachmentPageParser.Parse(html));
        Assert.Equal("byOOObOOOHyltPyi2QdPrcFqpmNA%3d%3d", attachment.AttachmentId);
        Assert.True(attachment.IsWorkbook);
    }

    [Fact]
    public async Task CodalDownload_AcceptsAnOldXls_AndNamesItByItsContent()
    {
        var content = Fixture("codal-1405-08/hoorsan.xls");
        var options = Microsoft.Extensions.Options.Options.Create(new CodalFundPortfolioOptions { DelayBetweenRequestsMilliseconds = 0, ThrottleCooldownSeconds = 0 });
        var client = new CodalFundDisclosureClient(
            new FinancialCopilot.Infrastructure.Financial.Codal.CodalGateway(new HttpClient(new BytesHandler(content)),
                new FinancialCopilot.Infrastructure.Financial.Codal.CodalRequestGate(TimeProvider.System), options, TimeProvider.System,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<FinancialCopilot.Infrastructure.Financial.Codal.CodalGateway>.Instance),
            options);

        var file = await client.DownloadAsync(new CodalAttachment("abcd", "x", true), CancellationToken.None);

        Assert.Equal(content, file.Content);
        Assert.Equal("abcd.xls", file.FileName);
    }

    private sealed class BytesHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    // ---- helpers ----

    private static FundMonthlyDisclosure Read(string file) => Reader.Read(Fixture("codal-1405-08/" + file), file);

    private static string Issues(FundMonthlyDisclosure disclosure) =>
        string.Join(" | ", disclosure.Issues.Select(issue => $"{issue.Severity}:{issue.Code}:{issue.Message}"));

    internal static string Summary(string name, FundMonthlyDisclosure disclosure)
    {
        var sections = string.Join(", ", disclosure.Lines.GroupBy(line => line.Section)
            .Select(group => $"{group.Key}:{group.Count()}/{group.Sum(line => line.EndingValue ?? 0m).ToString("N0", CultureInfo.InvariantCulture)}"));
        var issues = string.Join("; ", disclosure.Issues.Where(issue => issue.Severity >= FundDisclosureIssueSeverity.Warning)
            .Select(issue => $"{issue.Severity}:{issue.Code}@{issue.SheetName}"));
        var roles = Environment.GetEnvironmentVariable("FUND_PORTFOLIO_SAMPLES_ROLES") == "1"
            ? " | sheets " + string.Join(", ", disclosure.Sheets.Select(sheet => $"{sheet.Name.Trim()}={sheet.Role}"))
            : string.Empty;
        return $"{name}: period {disclosure.PeriodEndJalali ?? "—"} start {disclosure.PeriodStartJalali ?? "—"} | {sections} | deposits {disclosure.Deposits.Count} | {issues}{roles}";
    }

    private static string Codes(FundMonthlyDisclosure disclosure, FundDisclosureIssueSeverity severity) =>
        string.Join(", ", disclosure.Issues.Where(issue => issue.Severity == severity).Select(issue => $"{issue.Code}@{issue.SheetName}: {issue.Message}"));

    private static string EquitySnapshot(FundMonthlyDisclosure disclosure)
    {
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        var equitySheets = equity.Select(line => line.SheetName).ToHashSet(StringComparer.Ordinal);
        var snapshot = new
        {
            disclosure.FundNameInReport,
            disclosure.PeriodEndJalali,
            disclosure.PeriodStartJalali,
            Blocked = disclosure.IsBlocked,
            Lines = equity.Select(line => new
            {
                line.Kind, line.RawName, line.NormalizedName, line.SheetName, line.SourceRow,
                line.BeginningQuantity, line.BeginningCost, line.BeginningValue, line.PurchasedQuantity, line.PurchaseCost,
                line.SoldQuantity, line.SaleProceeds, line.EndingQuantity, line.EndingPrice, line.EndingCost, line.EndingValue,
                line.EndingWeight, line.CapitalIncreaseQuantity
            }),
            Issues = disclosure.Issues.Where(issue => issue.SheetName is not null && equitySheets.Contains(issue.SheetName))
                .Select(issue => new { issue.Severity, issue.Code, issue.SheetName, issue.Address, issue.Message })
        };
        return JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    internal static byte[] Fixture(string file) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", file));

    /// <summary>The source folder of the fixtures, so a snapshot update lands in the repository.</summary>
    private static string SourceFixtureDirectory([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Fixtures", "FundPortfolio");
}
