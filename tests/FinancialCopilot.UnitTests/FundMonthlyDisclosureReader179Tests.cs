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

    [Fact]
    public void NotAWorkbook_IsRejectedAsInvalidData()
    {
        Assert.Throws<InvalidDataException>(() => new MonthlyDisclosureWorkbookReader().Read([1, 2, 3, 4], "x.xlsx"));
    }
}
