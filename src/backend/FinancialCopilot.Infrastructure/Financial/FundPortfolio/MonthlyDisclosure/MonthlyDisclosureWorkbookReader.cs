using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

/// <summary>
/// Feature 179: reads the monthly portfolio disclosure template («گزارش افشای پرتفوی ماهانه»).
/// Sheets are recognised by their content, not their names. In a holdings sheet the columns are found by their
/// header text, in order: the first «تعداد» opens the beginning block, the second the purchases, the third the
/// sales and the fourth the month end. Cached values only; formulas are read as text, never evaluated.
/// </summary>
public sealed partial class MonthlyDisclosureWorkbookReader : IFundMonthlyDisclosureReader
{
    private static readonly FundPortfolioWorkbookLimits Limits = new(
        MaxFileBytes: FundMonthlyDisclosureProfile.MaxFileBytes,
        MaxUncompressedBytes: 100 * 1024 * 1024,
        MaxSheets: 60,
        MaxRowsPerSheet: 2_000,
        MaxColumnsPerSheet: 200,
        MaxCellTextLength: 4_000,
        MaxParsedCells: 400_000);

    private static readonly string[] BlockTitles = ["خرید طی دوره", "فروش طی دوره", "خرید/صدور طی دوره", "فروش/ابطال طی دوره", "تغییرات طی دوره", "طی دوره"];

    public FundMonthlyDisclosure Read(byte[] workbook, string originalFileName)
    {
        using var package = XlsxWorkbookPackage.Open(workbook, Limits);
        var issues = new List<FundDisclosureIssue>();
        var sheets = new List<FundDisclosureSheet>();
        var lines = new List<FundDisclosureLine>();
        var deposits = new List<FundDisclosureDeposit>();
        var weightDenominators = new List<decimal>();
        string? fundName = null, coverPeriodText = null;
        (string Jalali, DateOnly Date)? periodEnd = null, periodStart = null;
        var equitySheets = 0;
        var otherHoldingSheetsRead = 0;
        if (package.ExternalLinksIgnored)
            issues.Add(new(FundDisclosureIssueSeverity.Info, FundDisclosureIssueCodes.ExternalLinksIgnored, FundDisclosureIssueCodes.ExternalLinksIgnoredMessage));

        foreach (var (name, _, index) in package.Sheets)
        {
            var grid = new SheetGrid(name, index, package.ReadCells(index));
            var role = Classify(grid);
            sheets.Add(new FundDisclosureSheet(index, name, role.ToString()));
            switch (role)
            {
                case SheetRole.Cover:
                    fundName ??= grid.TopTexts(40).FirstOrDefault(text => text.StartsWith("صندوق", StringComparison.Ordinal));
                    coverPeriodText ??= grid.TopTexts(40).FirstOrDefault(text => text.Contains("منتهی به", StringComparison.Ordinal));
                    break;
                case SheetRole.Equity or SheetRole.FundUnits or SheetRole.FixedIncome:
                    if (role == SheetRole.Equity && ++equitySheets > 1)
                    {
                        issues.Add(new(FundDisclosureIssueSeverity.Warning, "EXTRA_EQUITY_SHEET",
                            $"شیت «{name}» هم سهام دارد و خوانده نشد؛ فقط اولین شیت سهام خوانده می‌شود.", name));
                        break;
                    }

                    fundName ??= grid.TopTexts(3).FirstOrDefault(text => text.StartsWith("صندوق", StringComparison.Ordinal));
                    var title = TitlePeriod(grid);
                    if (title is not null) periodEnd ??= title;
                    var dates = DateRow(grid);
                    if (dates is { } dateRow && dateRow.Dates.Count >= 2) periodStart ??= dateRow.Dates[0];
                    var read = ReadHoldings(grid, Section(role), lines, issues, weightDenominators, blockOnLayout: role == SheetRole.Equity);
                    if (read && role != SheetRole.Equity) otherHoldingSheetsRead++;
                    break;
                case SheetRole.Deposits:
                    ReadDeposits(grid, deposits, issues, weightDenominators);
                    break;
            }
        }

        // A fund of funds or a fixed-income fund without shares has no equity sheet; only a file without any holdings sheet is blocked.
        if (equitySheets == 0)
            issues.Add(otherHoldingSheetsRead > 0
                ? new(FundDisclosureIssueSeverity.Warning, "EQUITY_SHEET_NOT_FOUND",
                    "شیت سهام در فایل نیست؛ فقط واحدهای صندوق و اوراق با درآمد ثابت خوانده شد.")
                : new(FundDisclosureIssueSeverity.Blocking, "EQUITY_SHEET_NOT_FOUND",
                    "شیت سهام (صورت وضعیت پرتفوی با ستون‌های اول دوره، خرید، فروش و پایان دوره) پیدا نشد."));
        if (periodEnd is null)
            issues.Add(new(FundDisclosureIssueSeverity.Blocking, "PERIOD_NOT_FOUND", "تاریخ «برای ماه منتهی به …» پیدا نشد."));
        else if (coverPeriodText is not null && !CoverAgrees(coverPeriodText, periodEnd.Value.Jalali))
            issues.Add(new(FundDisclosureIssueSeverity.Warning, "COVER_PERIOD_CONFLICT",
                $"تاریخ صفحهٔ نخست («{coverPeriodText}») با تاریخ شیت‌ها ({periodEnd.Value.Jalali}) یکی نیست.", RawValue: coverPeriodText));
        if (fundName is null)
            issues.Add(new(FundDisclosureIssueSeverity.Warning, "FUND_NAME_NOT_FOUND", "نام صندوق در فایل پیدا نشد؛ صندوق را دستی انتخاب کنید."));

        var (totalAssets, totalSource) = TotalAssets(weightDenominators, lines);
        return new FundMonthlyDisclosure(fundName, periodEnd?.Jalali, periodEnd?.Date, periodStart?.Jalali, periodStart?.Date,
            totalAssets, totalSource, sheets, lines, deposits, issues);
    }

    private enum SheetRole { Other, Cover, Equity, FundUnits, FixedIncome, Deposits, Derivatives, Income }

    private static SheetRole Classify(SheetGrid grid)
    {
        var top = grid.TopTexts(8);
        if (grid.Cells.Count == 0) return SheetRole.Other;
        if (top.Any(text => text.Contains("درآمد", StringComparison.Ordinal) && text.Contains("صورت وضعیت", StringComparison.Ordinal)))
            return SheetRole.Income;
        var isPortfolio = top.Any(text => IsPortfolioWord(text) && !text.Contains("افشای", StringComparison.Ordinal));
        if (!isPortfolio)
            return grid.TopTexts(40).Any(IsPortfolioWord) ? SheetRole.Cover : SheetRole.Other;

        var header = grid.TopTexts(12);
        if (!header.Any(IsChangesTitle))
            return SheetRole.Derivatives;
        if (header.Any(text => text == "افزایش") && header.Any(text => text == "کاهش")) return SheetRole.Deposits;
        if (SectionTitleRole(grid) is { } fromTitle) return fromTitle;

        // No numbered section title: read the top texts, but not the fund's name (first row, or a text that starts
        // with «صندوق»), which can itself say «درآمد ثابت» or «اوراق بهادار».
        var firstRow = grid.RowNumbers.FirstOrDefault();
        var titles = string.Join(' ', grid.RowNumbers.Take(7).Where(row => row != firstRow).SelectMany(grid.RowCells)
            .Select(grid.Text).Where(text => text is not null && !text.StartsWith("صندوق", StringComparison.Ordinal)));
        return RoleOfTitle(titles) ?? SheetRole.Other;
    }

    /// <summary>«پرتفوی» and «پورتفوی» (and «پرتفو»/«پورتفو») are the same word in Codal workbooks.</summary>
    private static bool IsPortfolioWord(string text) =>
        text.Contains("پرتفو", StringComparison.Ordinal) || text.Contains("پورتفو", StringComparison.Ordinal);

    /// <summary>The block header over purchases and sales: «تغییرات طی دوره», or only «طی دوره».</summary>
    private static bool IsChangesTitle(string text) =>
        text.Contains("تغییرات طی دوره", StringComparison.Ordinal) || Compact(text) == "طیدوره";

    /// <summary>
    /// The role written in the sheet's numbered section title, such as «1-1- سرمایه گذاری در سهام و حق تقدم سهام» or
    /// «-2-1» and «سرمایه‌گذاری در واحدهای صندوق…» in two cells of one row. Null when the sheet has no such title or
    /// its title names none of the holdings sections.
    /// </summary>
    private static SheetRole? SectionTitleRole(SheetGrid grid)
    {
        foreach (var row in grid.RowNumbers.Take(8))
        {
            var text = string.Join(' ', grid.RowCells(row).Select(grid.Text).Where(value => value is not null));
            if (!text.Contains("سرمایه گذاری در", StringComparison.Ordinal) || !SectionNumberRegex().IsMatch(text)) continue;
            if (RoleOfTitle(text) is { } role) return role;
        }

        return null;
    }

    private static SheetRole? RoleOfTitle(string title)
    {
        if (title.Contains("واحدهای صندوق", StringComparison.Ordinal) || title.Contains("واحد صندوق", StringComparison.Ordinal)) return SheetRole.FundUnits;
        if (title.Contains("درآمد ثابت", StringComparison.Ordinal) || title.Contains("علی الحساب", StringComparison.Ordinal)) return SheetRole.FixedIncome;
        if (title.Contains("سهام", StringComparison.Ordinal) || title.Contains("حق تقدم", StringComparison.Ordinal)) return SheetRole.Equity;
        return null;
    }

    private static FundDisclosureSection Section(SheetRole role) => role switch
    {
        SheetRole.FundUnits => FundDisclosureSection.FundUnits,
        SheetRole.FixedIncome => FundDisclosureSection.FixedIncome,
        _ => FundDisclosureSection.Equity
    };

    private enum Block { None, Beginning, Purchase, Sale, Ending }

    private enum Field { Quantity, Cost, Value, Proceeds, Price, Weight }

    /// <returns>False when the sheet's columns were not recognised and nothing was read.</returns>
    private static bool ReadHoldings(
        SheetGrid grid,
        FundDisclosureSection section,
        List<FundDisclosureLine> lines,
        List<FundDisclosureIssue> issues,
        List<decimal> weightDenominators,
        bool blockOnLayout)
    {
        var layout = HeaderLayout(grid);
        var columns = new Dictionary<(Block, Field), int>();
        var block = Block.None;
        var quantityColumns = 0;
        int? capitalIncreaseColumn = null;
        foreach (var (column, label) in layout?.Labels ?? [])
        {
            // Change portfolio-accuracy (BUG-107): shares received without trading («افزایش سرمایه», «سهام جایزه»,
            // «تجزیه») have a column of their own in many templates; it is not a purchase.
            if (IsCapitalIncreaseLabel(label))
            {
                capitalIncreaseColumn ??= column;
                continue;
            }

            if (label.Contains("تعداد", StringComparison.Ordinal))
            {
                block = ++quantityColumns switch { 1 => Block.Beginning, 2 => Block.Purchase, 3 => Block.Sale, 4 => Block.Ending, _ => Block.None };
                if (block != Block.None) columns[(block, Field.Quantity)] = column;
                continue;
            }

            if (block == Block.None) continue;
            Field? field = label switch
            {
                _ when label.Contains("درصد", StringComparison.Ordinal) => Field.Weight,
                _ when label.Contains("قیمت", StringComparison.Ordinal) => Field.Price,
                _ when label.Contains("مبلغ فروش", StringComparison.Ordinal) => Field.Proceeds,
                _ when label.Contains("بهای تمام", StringComparison.Ordinal) => Field.Cost,
                _ when label.Contains("ارزش", StringComparison.Ordinal) => Field.Value,
                _ => null
            };
            if (field is { } known) columns.TryAdd((block, known), column);
        }

        if (layout is null || quantityColumns != 4 || !columns.ContainsKey((Block.Ending, Field.Value)))
        {
            issues.Add(new(blockOnLayout ? FundDisclosureIssueSeverity.Blocking : FundDisclosureIssueSeverity.Error, "HOLDINGS_HEADER_LAYOUT",
                $"ستون‌های شیت «{grid.Name}» شناخته نشد: باید چهار ستون «تعداد» (اول دوره، خرید، فروش، پایان دوره) و «خالص ارزش فروش» پایان دوره داشته باشد.",
                grid.Name));
            return false;
        }

        var firstNumericColumn = columns.Values.Min();
        var weightColumn = columns.GetValueOrDefault((Block.Ending, Field.Weight));
        decimal sumEndingValue = 0;
        var sectionLines = new List<FundDisclosureLine>();
        foreach (var row in grid.RowsAfter(layout.LastHeaderRow))
        {
            var name = grid.NameOf(row, firstNumericColumn);
            var numbers = grid.NumericCount(row);
            if (name is null && numbers == 0) continue;
            var beginQuantityCell = grid.Cell(row, columns[(Block.Beginning, Field.Quantity)]);
            var endQuantityCell = grid.Cell(row, columns[(Block.Ending, Field.Quantity)]);
            var label = name is null ? FundDisclosureRowKind.Item : FundDisclosureRowLabel.Classify(name);
            var isTotal = name is not null && (label == FundDisclosureRowKind.Total ||
                (label == FundDisclosureRowKind.Item && numbers > 0 && IsBlank(beginQuantityCell) && IsBlank(endQuantityCell)));
            if (isTotal)
            {
                CompareTotal(grid, row, columns.GetValueOrDefault((Block.Ending, Field.Value)), sumEndingValue, issues);
                break;
            }

            if (name is null || numbers < 2 || label != FundDisclosureRowKind.Item) continue;

            var errors = columns.Values.Select(column => grid.Cell(row, column)).Where(cell => cell?.IsError == true).ToArray();
            foreach (var error in errors)
                issues.Add(new(FundDisclosureIssueSeverity.Error, "EXCEL_ERROR_VALUE",
                    $"سلول {error!.Address} در «{name}» خطای اکسل دارد و صفر حساب نشد.", grid.Name, error.Address, error.Value));
            if (errors.Any(error => columns.Where(pair => pair.Key.Item2 == Field.Quantity).Any(pair => pair.Value == error!.Column)))
                continue;

            decimal? Amount(Block b, Field f) => columns.TryGetValue((b, f), out var column) ? grid.Number(row, column) : null;
            decimal Quantity(Block b) => Math.Abs(Amount(b, Field.Quantity) ?? 0m);
            var normalized = FundSecurityName.Normalize(name);
            var line = new FundDisclosureLine(
                section, FundInstrumentKindRule.Classify(section, normalized), name.Trim(), normalized, grid.Name, grid.Index, row,
                Quantity(Block.Beginning), Amount(Block.Beginning, Field.Cost), Amount(Block.Beginning, Field.Value),
                Quantity(Block.Purchase), Amount(Block.Purchase, Field.Cost) ?? Amount(Block.Purchase, Field.Value),
                Quantity(Block.Sale), Math.Abs(Amount(Block.Sale, Field.Proceeds) ?? Amount(Block.Sale, Field.Value) ?? 0m),
                Quantity(Block.Ending), Amount(Block.Ending, Field.Price), Amount(Block.Ending, Field.Cost), Amount(Block.Ending, Field.Value),
                Amount(Block.Ending, Field.Weight),
                capitalIncreaseColumn is { } increaseColumn ? Math.Abs(grid.Number(row, increaseColumn) ?? 0m) : 0m);
            sumEndingValue += line.EndingValue ?? 0m;
            sectionLines.Add(line);
            if (weightColumn > 0 && grid.Cell(row, weightColumn)?.Formula is { } formula && Denominator(formula) is { } denominator)
                weightDenominators.Add(denominator);
            if (line.ReconciliationDifference != 0)
                issues.Add(new(FundDisclosureIssueSeverity.Warning, "ROW_NOT_RECONCILED",
                    line.CapitalIncreaseQuantity == 0
                        ? $"«{line.RawName}»: اول دوره + خرید − فروش با پایان دوره {line.ReconciliationDifference:N0} اختلاف دارد."
                        : $"«{line.RawName}»: اول دوره + افزایش سرمایه + خرید − فروش با پایان دوره {line.ReconciliationDifference:N0} اختلاف دارد.",
                    grid.Name, $"A{row}"));
        }

        lines.AddRange(ScaleWeights(sectionLines));
        return true;
    }

    private static void ReadDeposits(SheetGrid grid, List<FundDisclosureDeposit> deposits, List<FundDisclosureIssue> issues, List<decimal> weightDenominators)
    {
        var layout = HeaderLayout(grid);
        int? beginning = null, increase = null, decrease = null, ending = null, weight = null;
        foreach (var (column, label) in layout?.Labels ?? [])
        {
            if (label == "مبلغ") { if (beginning is null) beginning = column; else ending ??= column; }
            else if (label == "افزایش") increase ??= column;
            else if (label == "کاهش") decrease ??= column;
            else if (label.Contains("درصد", StringComparison.Ordinal)) weight ??= column;
        }

        if (layout is null || beginning is null || ending is null)
        {
            issues.Add(new(FundDisclosureIssueSeverity.Error, "DEPOSIT_HEADER_LAYOUT",
                $"ستون‌های «مبلغ» اول و پایان دوره در شیت «{grid.Name}» پیدا نشد؛ سپرده‌ها خوانده نشد.", grid.Name));
            return;
        }

        var firstNumeric = new[] { beginning, increase, decrease, ending, weight }.Where(value => value is not null).Min()!.Value;
        decimal sum = 0;
        var rows = new List<FundDisclosureDeposit>();
        foreach (var row in grid.RowsAfter(layout.LastHeaderRow))
        {
            var name = grid.NameOf(row, firstNumeric);
            if (name is null) continue;
            var label = FundDisclosureRowLabel.Classify(name);
            if (label == FundDisclosureRowKind.Total)
            {
                CompareTotal(grid, row, ending.Value, sum, issues);
                break;
            }

            if (label != FundDisclosureRowKind.Item || grid.NumericCount(row) < 2) continue;
            var deposit = new FundDisclosureDeposit(name.Trim(), FundSecurityName.Normalize(name), grid.Name, grid.Index, row,
                grid.Number(row, beginning.Value), increase is null ? null : grid.Number(row, increase.Value),
                decrease is null ? null : grid.Number(row, decrease.Value), grid.Number(row, ending.Value),
                weight is null ? null : grid.Number(row, weight.Value));
            sum += deposit.Ending ?? 0m;
            rows.Add(deposit);
            if (weight is not null && grid.Cell(row, weight.Value)?.Formula is { } formula && Denominator(formula) is { } denominator)
                weightDenominators.Add(denominator);
        }

        var scale = rows.Sum(item => item.EndingWeight ?? 0m) > 1.5m ? 0.01m : 1m;
        deposits.AddRange(rows.Select(item => item with { EndingWeight = item.EndingWeight * scale }));
    }

    /// <summary>Weights are fractions of total assets; a section written in percentage points (Σ &gt; 150%) is divided by 100.</summary>
    private static IEnumerable<FundDisclosureLine> ScaleWeights(IReadOnlyList<FundDisclosureLine> lines)
    {
        var scale = lines.Sum(line => line.EndingWeight ?? 0m) > 1.5m ? 0.01m : 1m;
        return scale == 1m ? lines : lines.Select(line => line with { EndingWeight = line.EndingWeight * scale });
    }

    private static void CompareTotal(SheetGrid grid, int row, int valueColumn, decimal sum, List<FundDisclosureIssue> issues)
    {
        if (valueColumn <= 0 || grid.Number(row, valueColumn) is not { } total) return;
        var tolerance = Math.Max(1000m, Math.Abs(total) * 0.0001m);
        if (Math.Abs(total - sum) > tolerance)
            issues.Add(new(FundDisclosureIssueSeverity.Warning, "SECTION_TOTAL_MISMATCH",
                $"در شیت «{grid.Name}» سطر جمع {total:N0} و جمع ردیف‌ها {sum:N0} است.", grid.Name, grid.Cell(row, valueColumn)?.Address));
    }

    private static (decimal? Total, FundTotalAssetsSource? Source) TotalAssets(IReadOnlyList<decimal> denominators, IReadOnlyList<FundDisclosureLine> lines)
    {
        var weighted = lines.Where(line => line.EndingWeight is > 0m && line.EndingValue is > 0m).ToArray();
        decimal? estimate = weighted.Length == 0 ? null : weighted.Sum(line => line.EndingValue!.Value) / weighted.Sum(line => line.EndingWeight!.Value);
        if (denominators.Count > 0 && denominators.Distinct().Count() == 1)
        {
            var denominator = denominators[0];
            if (estimate is null || Math.Abs(estimate.Value - denominator) <= denominator * 0.005m)
                return (denominator, FundTotalAssetsSource.FormulaDenominator);
        }

        return estimate is null ? (null, null) : (Math.Round(estimate.Value, 0), FundTotalAssetsSource.ValueOverWeight);
    }

    private static decimal? Denominator(string formula)
    {
        var match = DenominatorRegex().Match(formula.Replace(" ", string.Empty, StringComparison.Ordinal));
        return match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    private sealed record Layout(int DateRow, int LastHeaderRow, IReadOnlyList<(int Column, string Label)> Labels);

    /// <summary>
    /// The header is the rows between the date row (two Jalali dates) and the first data row. Each column's label is
    /// its lowest header text that is not a block title («خرید طی دوره», …).
    /// </summary>
    private static Layout? HeaderLayout(SheetGrid grid)
    {
        if (DateRow(grid) is not { } dates) return null;
        var firstData = grid.RowsAfter(dates.Row).FirstOrDefault(row => grid.NumericCount(row) >= 2 && grid.NameOf(row, int.MaxValue) is not null);
        if (firstData == 0) return null;
        var labels = new SortedDictionary<int, string>();
        foreach (var row in grid.RowsAfter(dates.Row).TakeWhile(row => row < firstData))
        foreach (var cell in grid.RowCells(row))
        {
            var text = grid.Text(cell);
            if (text is null || BlockTitles.Any(title => string.Equals(Compact(title), Compact(text), StringComparison.Ordinal))) continue;
            labels[cell.Column] = text;
        }

        var lastHeader = grid.RowsAfter(dates.Row).TakeWhile(row => row < firstData).DefaultIfEmpty(dates.Row).Max();
        return new Layout(dates.Row, lastHeader, labels.Select(pair => (pair.Key, pair.Value)).ToArray());
    }

    private static (int Row, IReadOnlyList<(string Jalali, DateOnly Date)> Dates)? DateRow(SheetGrid grid)
    {
        foreach (var row in grid.RowNumbers.Where(row => row <= 15))
        {
            var dates = grid.RowCells(row).Select(cell => grid.Text(cell)).Where(text => text is not null)
                .Select(text => JalaliDate(text!)).Where(date => date is not null).Select(date => date!.Value).ToArray();
            if (dates.Length >= 2) return (row, dates);
        }

        return null;
    }

    private static (string Jalali, DateOnly Date)? TitlePeriod(SheetGrid grid) =>
        grid.TopTexts(5).Where(text => text.Contains("منتهی به", StringComparison.Ordinal))
            .Select(JalaliDate).FirstOrDefault(date => date is not null);

    private static (string Jalali, DateOnly Date)? JalaliDate(string text)
    {
        var match = JalaliDateRegex().Match(text);
        if (!match.Success) return null;
        var jalali = $"{match.Groups[1].Value}/{int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture):00}/{int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture):00}";
        return JalaliDateResolver.TryResolveDate(jalali, out var date) ? (jalali, date) : null;
    }

    private static readonly string[] JalaliMonths = ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    /// <summary>«برای دوره منتهی به 30 آبان 1405» agrees with 1405/08/30; a cover without a readable date agrees with anything.</summary>
    private static bool CoverAgrees(string coverText, string periodJalali)
    {
        if (JalaliDate(coverText) is { } numeric) return numeric.Jalali == periodJalali;
        var match = CoverDateRegex().Match(coverText);
        if (!match.Success) return true;
        var month = Array.IndexOf(JalaliMonths, match.Groups[2].Value) + 1;
        return month == 0 || $"{match.Groups[3].Value}/{month:00}/{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture):00}" == periodJalali;
    }

    private static bool IsCapitalIncreaseLabel(string label)
    {
        var text = Compact(label);
        return text.Contains("افزایشسرمایه", StringComparison.Ordinal) || text.Contains("سهامجایزه", StringComparison.Ordinal) ||
               text.Contains("تجزیه", StringComparison.Ordinal);
    }

    private static bool IsBlank(XlsxCell? cell) => cell is null || string.IsNullOrWhiteSpace(cell.Value);

    private static string Compact(string value) => value.Replace(" ", string.Empty, StringComparison.Ordinal);

    /// <summary>Section numbering such as «1-1-», «۱-۲-» or «-2-1» (written right to left).</summary>
    [GeneratedRegex(@"(?:^|\s)-?\d+(?:\s*-\s*\d+)+\s*-?(?:\s|$)")]
    private static partial Regex SectionNumberRegex();

    [GeneratedRegex(@"(1[34]\d{2})\s*[/\-]\s*(\d{1,2})\s*[/\-]\s*(\d{1,2})")]
    private static partial Regex JalaliDateRegex();

    [GeneratedRegex(@"(\d{1,2})\s+(\S+)\s+(1[34]\d{2})")]
    private static partial Regex CoverDateRegex();

    [GeneratedRegex(@"^=?\$?[A-Z]+\$?\d+/([0-9]+(?:\.[0-9]+)?(?:E[+-]?\d+)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex DenominatorRegex();

    /// <summary>One sheet's cells by row and column, with normalized text and invariant numbers.</summary>
    private sealed class SheetGrid
    {
        private readonly Dictionary<int, SortedDictionary<int, XlsxCell>> rows = new();

        public SheetGrid(string name, int index, IReadOnlyList<XlsxCell> cells)
        {
            Name = name;
            Index = index;
            Cells = cells;
            foreach (var cell in cells)
            {
                if (!rows.TryGetValue(cell.Row, out var row)) rows[cell.Row] = row = new SortedDictionary<int, XlsxCell>();
                row[cell.Column] = cell;
            }

            RowNumbers = rows.Keys.Order().ToArray();
        }

        public string Name { get; }
        public int Index { get; }
        public IReadOnlyList<XlsxCell> Cells { get; }
        public IReadOnlyList<int> RowNumbers { get; }

        public IEnumerable<XlsxCell> RowCells(int row) => rows.TryGetValue(row, out var cells) ? cells.Values : [];

        public XlsxCell? Cell(int row, int column) =>
            rows.TryGetValue(row, out var cells) && cells.TryGetValue(column, out var cell) ? cell : null;

        public IEnumerable<int> RowsAfter(int row) => RowNumbers.Where(number => number > row);

        /// <summary>Normalized text of the non-numeric cells in the first <paramref name="rowCount"/> rows that have any.</summary>
        public IReadOnlyList<string> TopTexts(int rowCount) =>
            RowNumbers.Take(rowCount).SelectMany(RowCells).Select(Text).Where(text => text is not null).Select(text => text!).ToArray();

        public string? Text(XlsxCell cell)
        {
            if (cell.IsError || string.IsNullOrWhiteSpace(cell.Value) || IsNumber(cell)) return null;
            var normalized = FundSecurityName.Normalize(cell.Value);
            return normalized.Length == 0 ? null : normalized;
        }

        /// <summary>The first text cell left of <paramref name="beforeColumn"/>: the line's name.</summary>
        public string? NameOf(int row, int beforeColumn) =>
            RowCells(row).Where(cell => cell.Column < beforeColumn).Select(cell => cell.IsError || IsNumber(cell) ? null : cell.Value?.Trim())
                .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text) && FundSecurityName.Normalize(text).Any(char.IsLetter));

        public int NumericCount(int row) => RowCells(row).Count(IsNumber);

        public decimal? Number(int row, int column) =>
            Cell(row, column) is { IsError: false, Value: { } value } && TryNumber(value, out var number) ? number : null;

        private static bool IsNumber(XlsxCell cell) => !cell.IsError && cell.Value is { } value && TryNumber(value, out _);

        /// <summary>A cell that is only a dash («-», as in the Tiam workbook) is zero, so data rows and their columns are still found.</summary>
        private static bool TryNumber(string value, out decimal number)
        {
            var trimmed = value.Trim();
            if (trimmed is "-" or "−" or "–" or "—")
            {
                number = 0m;
                return true;
            }

            return decimal.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }
    }
}
