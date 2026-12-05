using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-110: multi-sheet holdings tables («سهام», «سهام1», «سهام2»), carry rows, unit rows, unlabeled totals and the
/// «گواهی سپرده کالایی» sheet. Golden dataset: the official «ارزش پرداز آریان (تکپاد)» workbook for the month ending
/// 1405/08/30. Every expected value of the golden tests is read by the test from the workbook's own cells, never typed in.
/// </summary>
public sealed class FundPortfolioMultiSheet110Tests
{
    private const string EquityTitle = "1-1- سرمایه گذاری در سهام و حق تقدم سهام";
    private static readonly string[] EquitySheets = ["سهام", "سهام1", "سهام2"];

    // ---- Golden: Tekpad Aban 1405 ----

    [Fact]
    public void Golden_ReadsEveryEquityPage_OnceAndWithoutCarryOrTotalRows()
    {
        var disclosure = Read();
        var expected = WorkbookEquityRows();

        Assert.False(disclosure.IsBlocked, Issues(disclosure));
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        Assert.Equal(expected.Count, equity.Length);
        Assert.Equal(EquitySheets, equity.Select(line => line.SheetName).Distinct());
        Assert.Equal(expected.Select(row => row.Name), equity.Select(line => line.RawName));
        Assert.DoesNotContain(equity, line => FundDisclosureRowLabel.Classify(line.RawName) != FundDisclosureRowKind.Item);
        Assert.Equal(equity.Length, equity.Select(line => (line.SheetIndex, line.SourceRow)).Distinct().Count());
    }

    [Fact]
    public void Golden_SumsEqualTheWorkbooksGrandTotalRow_AndNoCompletenessIssueIsRaised()
    {
        var disclosure = Read();
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        var total = GrandTotal("سهام2");

        Assert.Equal(total.Value, equity.Sum(line => line.EndingValue ?? 0m));
        Assert.Equal(total.Purchase, equity.Sum(line => line.PurchaseCost ?? 0m));
        Assert.Equal(total.Sale, equity.Sum(line => line.SaleProceeds ?? 0m));
        Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "EXTRA_EQUITY_SHEET");
        // The workbook's own inconsistency stays visible: start + buy − sell ≠ end for exactly the rows where the file says so.
        var unreconciled = WorkbookEquityRows().Where(row => row.Begin + row.CapitalIncrease + row.Bought - row.Sold != row.End).Select(row => row.Name);
        Assert.Equal(unreconciled, disclosure.Issues.Where(issue => issue.Code == "ROW_NOT_RECONCILED")
            .Select(issue => equity.Single(line => $"A{line.SourceRow}" == issue.Address && line.SheetName == issue.SheetName).RawName));
    }

    [Fact]
    public void Golden_CommodityCertificatesAndDeposits_AreReadFromTheirOwnSheets()
    {
        var disclosure = Read();
        var commodities = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.CommodityCertificates).ToArray();
        var cells = Cells("گواهی سپرده کالا");
        var commodityRows = NamedRows(cells).ToArray();

        Assert.Equal(commodityRows.Length, commodities.Length);
        Assert.All(commodities, line => Assert.Equal(FundEquitySecurityType.CommodityCertificate, line.Kind));
        Assert.Equal(LastNumber(cells, "W"), commodities.Sum(line => line.EndingValue ?? 0m));

        var deposits = Cells("سپرده بانکی");
        Assert.Equal(NamedRows(deposits).Count(), disclosure.Deposits.Count);
        Assert.Equal(LastNumber(deposits, "I"), disclosure.Deposits.Sum(deposit => deposit.Ending ?? 0m));
    }

    [Fact]
    public void Golden_Card_MatchesTheWorkbook()
    {
        var card = GoldenCard();
        var rows = WorkbookEquityRows();
        var held = rows.Where(row => row.End > 0).ToArray();
        var commodityWeight = NamedRows(Cells("گواهی سپرده کالا")).Sum(row => Number(Cells("گواهی سپرده کالا"), "Y", row) ?? 0m);
        var depositWeight = NamedRows(Cells("سپرده بانکی")).Sum(row => Number(Cells("سپرده بانکی"), "K", row) ?? 0m);

        Assert.Equal(held.Length, card.HoldingsCount);
        Assert.Equal(rows.Count(row => row.Begin == 0 && row.End > 0), card.Counts.NewEntries);
        Assert.Equal(rows.Count(row => row.Begin > 0 && row.End == 0), card.Counts.FullExits);
        Assert.Equal(rows.Count(row => row.CapitalIncrease > 0 && row.Bought == 0 && row.Sold == 0), card.Counts.CorporateActionOnly);
        Assert.Equal(Math.Round(held.OrderByDescending(row => row.Weight).Take(10).Sum(row => row.Weight), 6), card.TopTenWeight);
        Assert.Equal(Math.Round(rows.Sum(row => row.Weight), 6), card.Mix.Equity);
        Assert.Equal(Math.Round(commodityWeight, 6), card.Mix.CommodityCertificates);
        Assert.Equal(Math.Round(depositWeight, 6), card.Mix.Deposits);
        Assert.Equal(rows.MaxBy(row => row.PurchaseCost)!.Name, card.TopPurchases[0].Name);
        Assert.Equal(rows.MaxBy(row => row.SaleProceeds)!.Name, card.TopSales[0].Name);
        Assert.Equal(NamedRows(Cells("گواهی سپرده کالا")).Count(), card.CommodityCertificates!.Count);
        Assert.DoesNotContain(card.Holdings, item => item.Kind == nameof(FundEquitySecurityType.CommodityCertificate));
        Assert.False(card.IsIncomplete);
        Assert.Contains("گواهی سپرده کالایی", FundPortfolioTextComposer.Compose(card), StringComparison.Ordinal);
    }

    [Fact]
    public void Regression_SingleSheetFixturesReadAsBefore()
    {
        // Ebtekar (BUG-107 golden), Atlas and Ahrom: one equity sheet each; nothing about them changes.
        foreach (var (file, lines) in new[] { ("ebtekar-1405-08.xlsx", 46), ("atlas-1405-08.xlsx", 103), ("ahrom-1405-08.xlsx", 113) })
        {
            var disclosure = new MonthlyDisclosureWorkbookReader().Read(Fixture(file), file);
            Assert.False(disclosure.IsBlocked, Issues(disclosure));
            Assert.Equal(lines, disclosure.Lines.Count);
            Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
        }
    }

    // ---- Synthetic workbooks ----

    [Fact]
    public void ThreePages_WithCarryRows_AreReadOnce_AndTheChainChecks()
    {
        var disclosure = ReadSynthetic(
            Page("سهام", [Steel, Drug], carryOut: [Steel, Drug]),
            Page("سهام1", [Cement], carryIn: [Steel, Drug], carryOut: [Steel, Drug, Cement]),
            Page("سهام2", [Bank], carryIn: [Steel, Drug, Cement], unlabeledTotal: [Steel, Drug, Cement, Bank]));

        Assert.False(disclosure.IsBlocked, Issues(disclosure));
        Assert.Equal(["فولاد", "دارو", "سیمان", "بانک"], disclosure.Lines.Select(line => line.RawName));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Severity >= FundDisclosureIssueSeverity.Error);
    }

    [Fact]
    public void BrokenCarryChain_RaisesAnError()
    {
        var disclosure = ReadSynthetic(
            Page("سهام", [Steel, Drug], carryOut: [Steel, Drug]),
            Page("سهام1", [Cement], carryIn: [Steel], unlabeledTotal: [Steel, Drug, Cement]));

        var issue = Assert.Single(disclosure.Issues, item => item.Code == FundDisclosureIssueCodes.CarryChainMismatch);
        Assert.Equal(FundDisclosureIssueSeverity.Error, issue.Severity);
        Assert.Equal("سهام1", issue.SheetName);
    }

    [Fact]
    public void MissingRow_AgainstTheGrandTotal_RaisesAnErrorForValuePurchasesAndSales()
    {
        // The total includes a line the table does not list.
        var disclosure = ReadSynthetic(Page("سهام", [Steel, Drug], labeledTotal: [Steel, Drug, Cement]));

        var mismatches = disclosure.Issues.Where(item => item.Code == FundDisclosureIssueCodes.SectionTotalMismatch).ToArray();
        Assert.NotEmpty(mismatches);
        Assert.All(mismatches, item => Assert.Equal(FundDisclosureIssueSeverity.Error, item.Severity));
        Assert.False(disclosure.IsBlocked);
    }

    [Fact]
    public void PerPageTotals_WithoutCarryRows_AreAccepted()
    {
        var disclosure = ReadSynthetic(
            Page("سهام", [Steel, Drug], labeledTotal: [Steel, Drug]),
            Page("سهام1", [Cement, Bank], labeledTotal: [Cement, Bank]));

        Assert.Equal(4, disclosure.Lines.Count);
        Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
    }

    [Fact]
    public void UnitRow_DoesNotReplaceTheColumnLabels()
    {
        var disclosure = ReadSynthetic(Page("سهام", [Steel, Drug], labeledTotal: [Steel, Drug], unitRow: true));

        Assert.False(disclosure.IsBlocked, Issues(disclosure));
        Assert.Equal(2, disclosure.Lines.Count);
        Assert.Equal(7350m, disclosure.Lines[0].EndingValue);
    }

    [Fact]
    public void ContinuationPage_WithoutAHeader_TakesThePreviousPagesColumns()
    {
        var disclosure = ReadSynthetic(
            Page("سهام", [Steel, Drug], carryOut: [Steel, Drug]),
            Page("ادامه", [Cement], carryIn: [Steel, Drug], unlabeledTotal: [Steel, Drug, Cement], header: false));

        Assert.False(disclosure.IsBlocked, Issues(disclosure));
        Assert.Equal(["فولاد", "دارو", "سیمان"], disclosure.Lines.Select(line => line.RawName));
        Assert.DoesNotContain(disclosure.Issues, issue => FundDisclosureIssueCodes.Completeness.Contains(issue.Code));
    }

    [Fact]
    public void UnnamedSubtotal_InsideTheTable_DoesNotEndIt()
    {
        var subtotal = new object?[12];
        subtotal[10] = Steel[10];
        var disclosure = ReadSynthetic(Page("سهام", [Steel, subtotal, Drug], labeledTotal: [Steel, Drug], names: ["فولاد", null, "دارو"]));

        Assert.Equal(["فولاد", "دارو"], disclosure.Lines.Select(line => line.RawName));
    }

    [Fact]
    public void Card_IsIncomplete_WhenTheReportCarriesACompletenessCode()
    {
        var source = new FundPortfolioCardSource(Guid.NewGuid(), new DateOnly(2026, 11, 21), "1405/08/30", "1405/07/30",
            DateTimeOffset.UnixEpoch, 1_000_000m,
            [new("فولاد", "فولاد", FundEquitySecurityType.OrdinaryEquity, null, 10, 0, null, 0, null, 10, 100, 0.1m)], [], 0,
            [FundDisclosureIssueCodes.SectionTotalMismatch]);
        var card = FundPortfolioCardBuilder.Build(Tekpad, source, [new FundPortfolioMonthRef(source.ReportId, source.PeriodEndDate, source.PeriodEndJalali)],
            new Dictionary<string, FundSecurityMapping>(), new Dictionary<Guid, FundInstrumentRef>());

        Assert.True(card.IsIncomplete);
        Assert.Contains(FundPortfolioTextComposer.IncompleteNote, FundPortfolioTextComposer.Compose(card), StringComparison.Ordinal);
    }

    // ---- helpers ----

    private static readonly FundIdentity Tekpad = new(Guid.Parse("44444444-4444-4444-4444-444444444444"), "ارزش پرداز آریان", null, "تکپاد", null, []);

    // [begin qty, begin cost, begin value, bought qty, buy cost, sold qty, proceeds, end qty, price, end cost, end value, weight]
    private static readonly object?[] Steel = [1000, 5000, 6000, 100, 600, 50, 320, 1050, 7, 5300, 7350, 0.01];
    private static readonly object?[] Drug = [400, 2000, 2400, 0, 0, 0, 0, 400, 6, 2000, 2400, 0.003];
    private static readonly object?[] Cement = [0, 0, 0, 300, 900, 0, 0, 300, 4, 900, 1200, 0.002];
    private static readonly object?[] Bank = [500, 1000, 1500, 0, 0, 500, 1600, 0, 0, 0, 0, 0];

    private static readonly Dictionary<object?[], string> Names = new(ReferenceEqualityComparer.Instance)
    {
        [Steel] = "فولاد", [Drug] = "دارو", [Cement] = "سیمان", [Bank] = "بانک"
    };

    private static (string Name, IReadOnlyList<IReadOnlyList<object?>> Rows) Page(
        string name,
        object?[][] rows,
        object?[][]? carryIn = null,
        object?[][]? carryOut = null,
        object?[][]? labeledTotal = null,
        object?[][]? unlabeledTotal = null,
        bool unitRow = false,
        bool header = true,
        string?[]? names = null)
    {
        var data = new List<IReadOnlyList<object?>>();
        if (header)
        {
            data.Add(["صندوق سرمایه گذاری نمونه"]);
            data.Add(["صورت وضعیت پرتفوی"]);
            data.Add(["برای ماه منتهی به 1405/08/30"]);
            data.Add([EquityTitle]);
            data.Add([null, "1405/07/30", null, null, "تغییرات طی دوره", null, null, null, "1405/08/30"]);
            data.Add([null, null, null, null, "خرید طی دوره", null, "فروش طی دوره"]);
            data.Add(["نام شرکت", "تعداد", "بهای تمام شده", "خالص ارزش فروش", "تعداد", "بهای تمام شده", "تعداد", "مبلغ فروش",
                "تعداد", "قیمت بازار هر سهم", "بهای تمام شده", "خالص ارزش فروش", "درصد به کل دارایی ها"]);
            if (unitRow) data.Add([null, null, "ریال", "ریال", null, "ریال", null, "ریال", null, "ریال", "ریال", "ریال", "درصد"]);
        }
        else
        {
            data.Add(["ادامهٔ جدول"]);
        }

        if (carryIn is not null) data.Add(Sum("جمع نقل از صفحه قبل", carryIn));
        for (var index = 0; index < rows.Length; index++)
            data.Add(new object?[] { names is null ? Names[rows[index]] : names[index] }.Concat(rows[index]).ToArray());
        if (carryOut is not null) data.Add(Sum("‫جمع نقل به صفحه بعد", carryOut));
        if (labeledTotal is not null) data.Add(Sum("جمع", labeledTotal));
        if (unlabeledTotal is not null) data.Add(Sum(null, unlabeledTotal));
        return (name, data);
    }

    /// <summary>A carry or total row: the label, then Σ of the amount columns (quantities left empty).</summary>
    private static object?[] Sum(string? label, object?[][] rows)
    {
        decimal Column(int index) => rows.Sum(row => Convert.ToDecimal(row[index] ?? 0, System.Globalization.CultureInfo.InvariantCulture));
        return [label, null, Column(1), Column(2), null, Column(4), null, Column(6), null, null, Column(9), Column(10), Column(11)];
    }

    private static FundMonthlyDisclosure ReadSynthetic(params (string Name, IReadOnlyList<IReadOnlyList<object?>> Rows)[] sheets) =>
        new MonthlyDisclosureWorkbookReader().Read(FundDisclosureWorkbookBuilder.Build(sheets), "synthetic.xlsx");

    private static byte[] Fixture(string file) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", file));

    private static FundMonthlyDisclosure Read() => new MonthlyDisclosureWorkbookReader().Read(Fixture("tekpad-1405-08.xlsx"), "tekpad.xlsx");

    private static string Issues(FundMonthlyDisclosure disclosure) =>
        string.Join(" | ", disclosure.Issues.Select(issue => issue.Code + ":" + issue.Message));

    private static FundPortfolioCard GoldenCard()
    {
        var disclosure = Read();
        var source = new FundPortfolioCardSource(
            Guid.NewGuid(), disclosure.PeriodEndDate!.Value, disclosure.PeriodEndJalali, disclosure.PeriodStartJalali,
            DateTimeOffset.UnixEpoch, disclosure.TotalAssets,
            disclosure.Lines.Select(line => new FundPortfolioStoredLine(
                line.RawName, line.NormalizedName, line.Kind, null, line.BeginningQuantity, line.PurchasedQuantity,
                line.PurchaseCost, line.SoldQuantity, line.SaleProceeds, line.EndingQuantity, line.EndingValue, line.EndingWeight,
                line.CapitalIncreaseQuantity)).ToArray(),
            disclosure.Deposits.Select(deposit => deposit.EndingWeight).ToArray(),
            0);
        return FundPortfolioCardBuilder.Build(Tekpad, source, [new FundPortfolioMonthRef(source.ReportId, source.PeriodEndDate, source.PeriodEndJalali)],
            new Dictionary<string, FundSecurityMapping>(), new Dictionary<Guid, FundInstrumentRef>());
    }

    // ---- raw workbook cells (independent of the reader) ----

    private sealed record WorkbookRow(string Name, decimal Begin, decimal CapitalIncrease, decimal Bought, decimal PurchaseCost,
        decimal Sold, decimal SaleProceeds, decimal End, decimal Weight);

    /// <summary>The equity rows of the three pages: column A holds a name that is not a carry or total label.</summary>
    private static IReadOnlyList<WorkbookRow> WorkbookEquityRows() =>
        EquitySheets.SelectMany(sheet =>
        {
            var cells = Cells(sheet);
            return NamedRows(cells).Select(row => new WorkbookRow(
                cells[("A", row)].Trim(), Number(cells, "C", row) ?? 0m, Number(cells, "I", row) ?? 0m, Number(cells, "K", row) ?? 0m,
                Number(cells, "M", row) ?? 0m, Number(cells, "O", row) ?? 0m, Number(cells, "Q", row) ?? 0m, Number(cells, "S", row) ?? 0m,
                Number(cells, "AA", row) ?? 0m));
        }).ToArray();

    private static IEnumerable<int> NamedRows(IReadOnlyDictionary<(string Column, int Row), string> cells)
    {
        // Data rows start after the unit row («ریال»); a row is a holding when column A has a name and the row has amounts.
        var unitRow = cells.Where(pair => pair.Value.Trim() == "ریال").Max(pair => pair.Key.Row);
        return cells.Keys.Where(key => key.Column == "A" && key.Row > unitRow).Select(key => key.Row).Order()
            .Where(row => !FundSecurityName.Normalize(cells[("A", row)]).StartsWith("جمع", StringComparison.Ordinal) &&
                          cells.Keys.Count(key => key.Row == row && key.Column != "A") >= 2);
    }

    private static (decimal Value, decimal Purchase, decimal Sale) GrandTotal(string sheet)
    {
        var cells = Cells(sheet);
        return (LastNumber(cells, "Y"), LastNumber(cells, "M"), LastNumber(cells, "Q"));
    }

    /// <summary>The number in the lowest row of a column: the page's total row.</summary>
    private static decimal LastNumber(IReadOnlyDictionary<(string Column, int Row), string> cells, string column) =>
        cells.Where(pair => pair.Key.Column == column && decimal.TryParse(pair.Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            .MaxBy(pair => pair.Key.Row).Value is { } text
            ? decimal.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
            : 0m;

    private static decimal? Number(IReadOnlyDictionary<(string Column, int Row), string> cells, string column, int row) =>
        cells.TryGetValue((column, row), out var text) &&
        decimal.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static IReadOnlyDictionary<(string Column, int Row), string> Cells(string sheetName)
    {
        using var package = XlsxWorkbookPackage.Open(Fixture("tekpad-1405-08.xlsx"),
            new FundPortfolioWorkbookLimits(10 * 1024 * 1024, 100 * 1024 * 1024, 60, 2_000, 200, 4_000, 400_000));
        var index = package.Sheets.Single(sheet => sheet.Name == sheetName).Index;
        return package.ReadCells(index).Where(cell => !string.IsNullOrWhiteSpace(cell.Value) && !cell.IsError)
            .ToDictionary(cell => (new string(cell.Address.TakeWhile(char.IsLetter).ToArray()), cell.Row), cell => cell.Value!);
    }
}
