using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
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

    // ---- helpers ----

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
