using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-099: Codal portfolio workbooks that the Feature 179 reader rejected. Each test builds a small workbook with the
/// layout of the monthly template: fund name, «صورت وضعیت پرتفوی», period, numbered section title, a date row with
/// «تغییرات طی دوره», block titles, column labels, two lines and a total.
/// </summary>
public sealed class FundMonthlyDisclosureCodalVariants099Tests
{
    private const string EquityTitle = "1-1- سرمایه گذاری در سهام و حق تقدم سهام";
    private const string FundUnitsTitle = "1-2- سرمایه‌گذاری در واحدهای صندوق های سرمایه گذاری";
    private const string FixedIncomeTitle = "1-3- سرمایه گذاری در اوراق بهادار با درآمد ثابت یا علی الحساب";

    [Fact]
    public void PortfolioSpelledWithVav_IsReadLikePortfolio()
    {
        var disclosure = Read(
            Cover("صندوق سرمایه گذاری نمونه", "گزارش افشای پورتفوی ماهانه"),
            Holdings("سهام", "صندوق سرمایه گذاری نمونه", EquityTitle, statement: "صورت وضعیت پورتفوی"));

        AssertNotBlocked(disclosure);
        Assert.Equal(["Cover", "Equity"], disclosure.Sheets.Select(sheet => sheet.Role));
        Assert.Equal(2, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
    }

    [Theory]
    [InlineData("صندوق درآمد ثابت برلیان شهر")]
    [InlineData("قابل معامله در اوراق بهادار با درآمد ثابت تصمیم")]
    public void FixedIncomeFund_EquitySheetIsEquityByItsSectionTitle(string fundName)
    {
        var disclosure = Read(
            Holdings("سهام", fundName, EquityTitle),
            Holdings("اوراق", fundName, FixedIncomeTitle, names: ["مرابحه عام دولت 118", "اجاره دولتی 12"]));

        AssertNotBlocked(disclosure);
        Assert.Equal(["Equity", "FixedIncome"], disclosure.Sheets.Select(sheet => sheet.Role));
        Assert.Equal(2, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
        Assert.Equal(2, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.FixedIncome));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "EQUITY_SHEET_NOT_FOUND");
    }

    [Fact]
    public void FixedIncomeFund_WithoutNumberedTitle_IgnoresTheFundNameRow()
    {
        var disclosure = Read(Holdings("سهام", "صندوق درآمد ثابت برلیان شهر", "سرمایه گذاری در سهام و حق تقدم سهام"));

        AssertNotBlocked(disclosure);
        Assert.Equal("Equity", Assert.Single(disclosure.Sheets).Role);
        Assert.Equal(2, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity));
    }

    [Fact]
    public void ChangesHeaderWrittenOnlyAsDuringThePeriod_IsAccepted()
    {
        var disclosure = Read(Holdings("سهام", "صندوق سرمایه گذاری نمونه", EquityTitle, changesTitle: "طی دوره"));

        AssertNotBlocked(disclosure);
        Assert.Equal("Equity", Assert.Single(disclosure.Sheets).Role);
        var line = Assert.Single(disclosure.Lines, item => item.RawName == "فولاد مبارکه");
        Assert.Equal(1000m, line.BeginningQuantity);
        Assert.Equal(100m, line.PurchasedQuantity);
        Assert.Equal(50m, line.SoldQuantity);
        Assert.Equal(1050m, line.EndingQuantity);
    }

    [Fact]
    public void FundOfFunds_WithoutEquitySheet_IsOnlyWarned()
    {
        var disclosure = Read(Holdings("واحدهای صندوق", "صندوق صندوق‌های نمونه", FundUnitsTitle,
            names: ["صندوق طلای نمونه", "صندوق درآمد ثابت نمونه"]));

        AssertNotBlocked(disclosure);
        Assert.Equal("FundUnits", Assert.Single(disclosure.Sheets).Role);
        Assert.Equal(2, disclosure.Lines.Count(line => line.Section == FundDisclosureSection.FundUnits));
        var issue = Assert.Single(disclosure.Issues, item => item.Code == "EQUITY_SHEET_NOT_FOUND");
        Assert.Equal(FundDisclosureIssueSeverity.Warning, issue.Severity);
    }

    [Fact]
    public void WorkbookWithoutAnyHoldingsSheet_IsStillBlocked()
    {
        var disclosure = Read(Cover("صندوق سرمایه گذاری نمونه", "گزارش افشای پرتفوی ماهانه"));

        var issue = Assert.Single(disclosure.Issues, item => item.Code == "EQUITY_SHEET_NOT_FOUND");
        Assert.Equal(FundDisclosureIssueSeverity.Blocking, issue.Severity);
        Assert.True(disclosure.IsBlocked);
    }

    [Fact]
    public void DashCellsInDataRows_AreReadAsZero()
    {
        // The first line is all dashes, as for a holding that stays listed after it was sold (Tiam workbook).
        object[] dashes = ["-", "-", "-", "-", "-", "-", "-", "-", "-", "-", "-", "-"];
        object[] newEntry = ["-", "-", "-", 200, 1200, "-", "-", 200, 6, 1200, 1200, "-"];
        var disclosure = Read(Holdings("سهام", "صندوق سرمایه گذاری نمونه", EquityTitle, rows: [dashes, newEntry]));

        AssertNotBlocked(disclosure);
        var lines = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.Equal(0m, lines[0].EndingQuantity);
        Assert.Equal(0m, lines[0].EndingValue);
        Assert.Equal(0m, lines[1].BeginningQuantity);
        Assert.Equal(200m, lines[1].PurchasedQuantity);
        Assert.Equal(0m, lines[1].SoldQuantity);
        Assert.Equal(1200m, lines[1].EndingValue);
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "ROW_NOT_RECONCILED");
    }

    [Fact]
    public void CarryOverPlaceholderAndMarkedTotalRows_AreNotHoldings()
    {
        // BUG-109: these labels were stored as holdings. A carry-over row repeats the running totals; «ندارد» is all dashes.
        object[] steel = [1000, 5000, 6000, 100, 600, -50, 320, 1050, 7, 5300, 7350, 0.01];
        object?[] carry = [1000, 5000, 6000, 100, 600, -50, 320, 1050, null, 5300, 7350, 0.01];
        object[] none = ["-", "-", "-", "-", "-", "-", "-", "-", "-", "-", "-", "-"];
        object?[] subheading = [400, 2000, 2400, 0, 0, 0, 0, 400, null, 2000, 2400, 0.003];
        object[] drug = [400, 2000, 2400, 0, 0, 0, 0, 400, 6, 2000, 2400, 0.003];
        object?[] markedTotal = [null, null, null, null, null, null, null, null, null, null, 9750, null];
        object[] after = [10, 50, 60, 0, 0, 0, 0, 10, 6, 50, 60, 0.0001];
        var disclosure = Read(Holdings("سهام", "صندوق سرمایه گذاری نمونه", EquityTitle,
            names: ["فولاد مبارکه", "نقل به صفحه بعد", "ندارد", "واحدهای صندوق", "البرزدارو", "\u200Fجمع", "سهم بعد از جمع"],
            rows: [steel, carry, none, subheading, drug, markedTotal, after]));

        AssertNotBlocked(disclosure);
        Assert.Equal(["فولاد مبارکه", "البرزدارو"], disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).Select(line => line.RawName));
    }

    private static void AssertNotBlocked(FundMonthlyDisclosure disclosure) =>
        Assert.False(disclosure.IsBlocked, string.Join(" | ", disclosure.Issues.Select(issue => issue.Code + ":" + issue.Message)));

    // ---- workbook builder ----

    private sealed record Sheet(string Name, IReadOnlyList<IReadOnlyList<object?>> Rows);

    private static Sheet Cover(string fundName, string title) =>
        new("صفحه نخست", [[fundName], [title], ["برای ماه منتهی به 1405/08/30"]]);

    /// <summary>
    /// Columns: A name; B–D beginning (تعداد, بهای تمام شده, خالص ارزش فروش); E–F purchases (تعداد, بهای تمام شده);
    /// G–H sales (تعداد, مبلغ فروش); I–M ending (تعداد, قیمت, بهای تمام شده, خالص ارزش فروش, درصد).
    /// </summary>
    private static Sheet Holdings(
        string sheetName,
        string fundName,
        string sectionTitle,
        string statement = "صورت وضعیت پرتفوی",
        string changesTitle = "تغییرات طی دوره",
        string[]? names = null,
        object?[][]? rows = null)
    {
        names ??= ["فولاد مبارکه", "البرزدارو"];
        rows ??=
        [
            [1000, 5000, 6000, 100, 600, -50, 320, 1050, 7, 5300, 7350, 0.01],
            [400, 2000, 2400, 0, 0, 0, 0, 400, 6, 2000, 2400, 0.003]
        ];
        var data = new List<IReadOnlyList<object?>>
        {
            new object?[] { fundName },
            new object?[] { statement },
            new object?[] { "برای ماه منتهی به 1405/08/30" },
            new object?[] { sectionTitle },
            new object?[] { null, "1405/07/30", null, null, changesTitle, null, null, null, "1405/08/30" },
            new object?[] { null, null, null, null, "خرید طی دوره", null, "فروش طی دوره" },
            new object?[]
            {
                "نام شرکت", "تعداد", "بهای تمام شده", "خالص ارزش فروش", "تعداد", "بهای تمام شده", "تعداد", "مبلغ فروش",
                "تعداد", "قیمت بازار هر سهم", "بهای تمام شده", "خالص ارزش فروش", "درصد به کل دارایی ها"
            }
        };
        for (var index = 0; index < rows.Length; index++)
            data.Add(new object?[] { names.ElementAtOrDefault(index) ?? $"سهم {index}" }.Concat(rows[index]).ToArray());
        var total = new object?[13];
        total[0] = "جمع";
        total[11] = rows.Sum(row => row[10] is int endingValue ? endingValue : 0);
        data.Add(total);
        return new Sheet(sheetName, data);
    }

    private static FundMonthlyDisclosure Read(params Sheet[] sheets) =>
        new MonthlyDisclosureWorkbookReader().Read(Workbook(sheets), "codal.xlsx");

    private static byte[] Workbook(IReadOnlyList<Sheet> sheets)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/></Types>""");
            var sheetElements = string.Concat(sheets.Select((sheet, index) =>
                $"<sheet name=\"{SecurityElement.Escape(sheet.Name)}\" sheetId=\"{index + 1}\" r:id=\"rId{index + 1}\"/>"));
            Write(archive, "xl/workbook.xml",
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                $"<sheets>{sheetElements}</sheets></workbook>");
            var relationships = string.Concat(sheets.Select((_, index) =>
                $"<Relationship Id=\"rId{index + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{index + 1}.xml\"/>"));
            Write(archive, "xl/_rels/workbook.xml.rels",
                $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{relationships}</Relationships>");
            for (var index = 0; index < sheets.Count; index++)
                Write(archive, $"xl/worksheets/sheet{index + 1}.xml", SheetXml(sheets[index]));
        }

        return output.ToArray();
    }

    private static string SheetXml(Sheet sheet)
    {
        var builder = new StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (var rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
        {
            var row = rowIndex + 1;
            builder.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            for (var columnIndex = 0; columnIndex < sheet.Rows[rowIndex].Count; columnIndex++)
            {
                var address = $"{(char)('A' + columnIndex)}{row}";
                switch (sheet.Rows[rowIndex][columnIndex])
                {
                    case null:
                        break;
                    case string text:
                        builder.Append(CultureInfo.InvariantCulture, $"<c r=\"{address}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(text)}</t></is></c>");
                        break;
                    case IFormattable number:
                        builder.Append(CultureInfo.InvariantCulture, $"<c r=\"{address}\"><v>{number.ToString(null, CultureInfo.InvariantCulture)}</v></c>");
                        break;
                }
            }

            builder.Append("</row>");
        }

        return builder.Append("</sheetData></worksheet>").ToString();
    }

    private static void Write(ZipArchive archive, string path, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
