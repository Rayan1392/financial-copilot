using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Infrastructure.Financial.Scanner;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-165 (b): missing-data lines of the single-symbol lookup are Persian, one line per symbol.</summary>
public sealed class Bug165SymbolLookupWarningTests
{
    private static ScannerTableCell Missing() => new(null, null, CellFreshnessStatus.Missing, null);
    private static ScannerTableCell Value(decimal value) => new(value, value.ToString(), CellFreshnessStatus.Persisted, null);

    [Fact]
    public void Warnings_NameEveryMissingMetric_InOnePersianLine()
    {
        var rows = new[]
        {
            new ScannerTableRow("شاراک", "پتروشیمی شازند", new Dictionary<string, ScannerTableCell>
            {
                ["PE_TTM"] = Missing(), ["PS_TTM"] = Missing(), ["EPS"] = Missing(), ["LATEST_PRICE"] = Value(58080)
            }, 1.0, [])
        };

        var warnings = EfCoreSymbolMetricLookupService.BuildMissingDataWarnings(rows, ["PE_TTM", "PS_TTM", "EPS", "LATEST_PRICE"]);

        Assert.Equal(["P/E، P/S و EPS برای شاراک در دسترس نیست."], warnings);
    }

    [Fact]
    public void Warnings_AreEmpty_WhenEveryValueIsPresent()
    {
        var rows = new[] { new ScannerTableRow("فولاد", null, new Dictionary<string, ScannerTableCell> { ["PE_TTM"] = Value(6.2m) }, 1.0, []) };
        Assert.Empty(EfCoreSymbolMetricLookupService.BuildMissingDataWarnings(rows, ["PE_TTM"]));
    }

    [Theory]
    [InlineData(new[] { "P/E" }, "P/E")]
    [InlineData(new[] { "P/E", "P/S" }, "P/E و P/S")]
    public void PersianList_JoinsWithVa(string[] items, string expected) =>
        Assert.Equal(expected, EfCoreSymbolMetricLookupService.PersianList(items));
}
