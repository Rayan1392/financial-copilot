using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 179 T2: the monthly disclosure reader against the two real workbooks (Ahrom and Atlas, Aban 1405).</summary>
public sealed class FundMonthlyDisclosureReader179Tests
{
    private static FundMonthlyDisclosure Read(string file) =>
        new MonthlyDisclosureWorkbookReader().Read(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", file)), file);

    private static int Count(FundMonthlyDisclosure disclosure, FundHoldingChangeKind kind) =>
        disclosure.Lines.Count(line => line.Section == FundDisclosureSection.Equity && line.Change == kind);

    [Fact]
    public void Ahrom_ReadsPeriodFundAndEquityChanges()
    {
        var disclosure = Read("ahrom-1405-08.xlsx");

        Assert.False(disclosure.IsBlocked, string.Join(" | ", disclosure.Issues.Select(issue => issue.Code + ":" + issue.Message)));
        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        Assert.Equal("1405/07/30", disclosure.PeriodStartJalali);
        Assert.Contains("اهرم", disclosure.FundNameInReport);
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        Assert.Equal(112, equity.Length);
        Assert.Equal(104, equity.Count(line => line.EndingQuantity > 0));
        Assert.Equal(6, Count(disclosure, FundHoldingChangeKind.NewEntry));
        Assert.Equal(8, Count(disclosure, FundHoldingChangeKind.FullExit));
        Assert.Equal(41, Count(disclosure, FundHoldingChangeKind.Increase));
        Assert.Equal(47, Count(disclosure, FundHoldingChangeKind.Decrease));
        Assert.Equal(10, Count(disclosure, FundHoldingChangeKind.Unchanged));
        Assert.Equal(480985188738522m, disclosure.TotalAssets);
        Assert.Equal(FundTotalAssetsSource.FormulaDenominator, disclosure.TotalAssetsSource);
    }

    [Fact]
    public void Ahrom_SalesAreNonNegativeAndRowsReconcile()
    {
        var disclosure = Read("ahrom-1405-08.xlsx");

        Assert.All(disclosure.Lines, line => Assert.True(line.SoldQuantity >= 0 && line.PurchasedQuantity >= 0));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "ROW_NOT_RECONCILED");
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "SECTION_TOTAL_MISMATCH");
        var weights = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).Sum(line => line.EndingWeight ?? 0m);
        Assert.InRange(weights, 0.01m, 1.005m);
    }

    [Fact]
    public void Atlas_ReadsPersianDigitsTwoRowHeaderAndPositiveSales()
    {
        var disclosure = Read("atlas-1405-08.xlsx");

        Assert.False(disclosure.IsBlocked, string.Join(" | ", disclosure.Issues.Select(issue => issue.Code + ":" + issue.Message)));
        Assert.Equal("1405/08/30", disclosure.PeriodEndJalali);
        Assert.Contains("اطلس", disclosure.FundNameInReport);
        var equity = disclosure.Lines.Where(line => line.Section == FundDisclosureSection.Equity).ToArray();
        Assert.Equal(102, equity.Length);
        Assert.Equal(2, Count(disclosure, FundHoldingChangeKind.NewEntry));
        Assert.Equal(0, Count(disclosure, FundHoldingChangeKind.FullExit));
        Assert.Equal(18, Count(disclosure, FundHoldingChangeKind.Increase));
        Assert.Equal(9, Count(disclosure, FundHoldingChangeKind.Decrease));
        Assert.Equal(73, Count(disclosure, FundHoldingChangeKind.Unchanged));
        Assert.Equal(FundTotalAssetsSource.ValueOverWeight, disclosure.TotalAssetsSource);
        Assert.True(disclosure.TotalAssets > 0);
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "ROW_NOT_RECONCILED");
    }

    [Fact]
    public void Atlas_CommodityCertificatesInTheEquitySheetAreNotOrdinaryShares()
    {
        var disclosure = Read("atlas-1405-08.xlsx");

        var certificates = disclosure.Lines.Where(line => line.Kind == FundEquitySecurityType.CommodityCertificate).ToArray();
        Assert.All(certificates, line => Assert.Equal(FundDisclosureSection.Equity, line.Section));
    }

    // ---- T3: the Ahrom workbook with one part of its equity sheet (sheet2.xml, «سهام») changed ----

    [Fact]
    public void ExcelError_IsReportedAndNotStoredAsZero()
    {
        // Z10 is the ending value of البرزدارو, T11 the ending quantity of ایران‌ ترانسفو.
        var disclosure = ReadChanged(sheet => sheet
            .Replace("<c r=\"Z10\" s=\"9\"><v>4202958039000</v></c>", "<c r=\"Z10\" s=\"9\" t=\"e\"><v>#DIV/0!</v></c>")
            .Replace("<c r=\"T11\" s=\"9\"><v>645000000</v></c>", "<c r=\"T11\" s=\"9\" t=\"e\"><v>#REF!</v></c>"));

        var errors = disclosure.Issues.Where(issue => issue.Code == "EXCEL_ERROR_VALUE").Select(issue => issue.Address).ToArray();
        Assert.Contains("Z10", errors);
        Assert.Contains("T11", errors);
        var alborz = Assert.Single(disclosure.Lines, line => line.SourceRow == 10);
        Assert.Null(alborz.EndingValue);
        // A quantity that is an error leaves the line out instead of reading it as zero shares.
        Assert.DoesNotContain(disclosure.Lines, line => line.SourceRow == 11 && line.SheetName == "سهام");
    }

    [Fact]
    public void MixedWeightDenominators_FallBackToValueOverWeight()
    {
        var original = Read("ahrom-1405-08.xlsx");
        var disclosure = ReadChanged(sheet => sheet.Replace("si=\"0\">Z10/480985188738522</f>", "si=\"0\">Z10/470000000000000</f>"));

        Assert.Equal(FundTotalAssetsSource.FormulaDenominator, original.TotalAssetsSource);
        Assert.Equal(FundTotalAssetsSource.ValueOverWeight, disclosure.TotalAssetsSource);
        Assert.InRange(disclosure.TotalAssets!.Value, 480_985_188_738_522m * 0.995m, 480_985_188_738_522m * 1.005m);
    }

    [Fact]
    public void MissingEquityHeader_BlocksTheConfirm()
    {
        var disclosure = ReadChanged(sheet => Regex.Replace(sheet, "<row r=\"8\" .*?</row>", string.Empty, RegexOptions.Singleline));

        Assert.True(disclosure.IsBlocked);
        Assert.Contains(disclosure.Issues, issue => issue.Severity == FundDisclosureIssueSeverity.Blocking);
    }

    [Fact]
    public void PositiveSaleQuantities_GiveTheSameLinesAsNegativeOnes()
    {
        var original = Read("ahrom-1405-08.xlsx");
        var positive = ReadChanged(sheet => Regex.Replace(sheet, "(<c r=\"P\\d+\"[^>]*><v>)-", "$1"));

        Assert.True(original.Lines.Count(line => line.SoldQuantity > 0) > 40);
        Assert.Equal(original.Lines, positive.Lines);
    }

    private static FundMonthlyDisclosure ReadChanged(Func<string, string> changeEquitySheet)
    {
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx"));
        using var output = new MemoryStream();
        using (var from = new ZipArchive(new MemoryStream(source), ZipArchiveMode.Read))
        using (var to = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in from.Entries)
            {
                using var input = entry.Open();
                using var target = to.CreateEntry(entry.FullName).Open();
                if (entry.FullName != "xl/worksheets/sheet2.xml")
                {
                    input.CopyTo(target);
                    continue;
                }

                using var reader = new StreamReader(input, Encoding.UTF8);
                var content = reader.ReadToEnd();
                var changed = changeEquitySheet(content);
                Assert.NotEqual(content, changed);
                using var writer = new StreamWriter(target, new UTF8Encoding(false));
                writer.Write(changed);
            }
        }

        return new MonthlyDisclosureWorkbookReader().Read(output.ToArray(), "changed.xlsx");
    }

    [Fact]
    public void NotAWorkbook_IsRejectedAsInvalidData()
    {
        Assert.Throws<InvalidDataException>(() => new MonthlyDisclosureWorkbookReader().Read([1, 2, 3, 4], "x.xlsx"));
    }
}
