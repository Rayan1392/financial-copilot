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
        try
        {
            return ReadWorkbook(workbook);
        }
        catch (InvalidDataException exception)
        {
            // BUG-116: the admin sees a Persian reason, never the package reader's English text («Sheet '…' exceeds …»).
            throw new InvalidDataException(PersianReason(exception.Message), exception);
        }
    }

    private static string PersianReason(string message) => message switch
    {
        _ when message.Contains("size limit", StringComparison.Ordinal) => "حجم فایل بیش از ۱۰ مگابایت است.",
        _ when message.Contains("Macros", StringComparison.Ordinal) => "فایل دارای ماکرو، شیء جاسازی‌شده یا ActiveX پذیرفته نمی‌شود.",
        _ when message.Contains("sheet limit", StringComparison.Ordinal) => $"فایل بیش از {Limits.MaxSheets} شیت دارد.",
        _ when message.Contains("parsed-cell", StringComparison.Ordinal) => "تعداد سلول‌های پر فایل بیش از حد مجاز است.",
        _ when message.Contains("Cell text", StringComparison.Ordinal) => "متن یکی از سلول‌های فایل بیش از حد مجاز است.",
        _ when message.Contains("compression", StringComparison.Ordinal) => "اندازهٔ بازشدهٔ فایل بیش از حد مجاز است.",
        _ when message.Contains("not an Excel", StringComparison.Ordinal) => FundWorkbookFormat.NotAWorkbookMessage,
        _ => "فایل اکسل خوانده نشد؛ فایل ‎.xlsx‎ یا ‎.xls‎ سالم بارگذاری کنید."
    };

    private static FundMonthlyDisclosure ReadWorkbook(byte[] workbook)
    {
        using var package = WorkbookFiles.Open(workbook, Limits);
        var issues = new List<FundDisclosureIssue>();
        var sheets = new List<FundDisclosureSheet>();
        var lines = new List<FundDisclosureLine>();
        var deposits = new List<FundDisclosureDeposit>();
        var weightDenominators = new List<decimal>();
        string? fundName = null, coverPeriodText = null;
        (string Jalali, DateOnly Date)? periodStart = null;
        var equitySheets = 0;
        var otherHoldingSheetsRead = 0;
        var depositSheetsRead = 0;
        // BUG-116: the period is read from every visible portfolio sheet, not taken from the first one that has it.
        var periodCandidates = new List<PeriodCandidate>();
        var hiddenSheets = new List<string>();
        // BUG-110: a holdings table may go on over several sheets («سهام», «سهام1», «سهام2»), each page ending with
        // «جمع نقل به صفحه بعد» and the next one starting with «جمع نقل از صفحه قبل». Every sheet of a role is read and
        // the pages of one role form one run, checked against the workbook's own carry and total rows.
        var runs = new Dictionary<SheetRole, SectionRun>();
        var unreadSheets = new List<(SheetRole Role, string Name, bool HasItems)>();
        SheetRole? lastHoldingsRole = null;
        if (package.ExternalLinksIgnored)
            issues.Add(new(FundDisclosureIssueSeverity.Info, FundDisclosureIssueCodes.ExternalLinksIgnored, FundDisclosureIssueCodes.ExternalLinksIgnoredMessage));

        foreach (var (index, name, hidden) in package.Sheets)
        {
            // BUG-116: a hidden sheet is an old copy or a helper (Riton, Fara Algorithm: hidden holdings sheets of 1403–1404);
            // it never gives the period or holdings.
            if (hidden)
            {
                sheets.Add(new FundDisclosureSheet(index, name, "Hidden"));
                hiddenSheets.Add(DisplayName(name));
                continue;
            }

            IReadOnlyList<XlsxCell> cells;
            try
            {
                cells = package.ReadCells(index);
            }
            catch (WorkbookSheetLimitException exception)
            {
                sheets.Add(new FundDisclosureSheet(index, name, "Skipped"));
                issues.Add(new(FundDisclosureIssueSeverity.Error, FundDisclosureIssueCodes.SheetSkippedLimit,
                    $"شیت «{DisplayName(name)}» بیش از حد مجاز {(exception.Limit == WorkbookSheetLimit.Rows ? "ردیف" : "ستون")} دارد و خوانده نشد.", name));
                continue;
            }

            var grid = new SheetGrid(name, index, cells);
            var role = Classify(grid);
            // A continuation page without its own title: it starts with the carried-in total of the role read last.
            if (role == SheetRole.Other && lastHoldingsRole is { } previousRole && CarryInRow(grid) is not null) role = previousRole;
            sheets.Add(new FundDisclosureSheet(index, name, role.ToString()));
            switch (role)
            {
                case SheetRole.Cover:
                    fundName ??= grid.TopTexts(40).FirstOrDefault(text => text.StartsWith("صندوق", StringComparison.Ordinal));
                    var coverText = grid.TopTexts(40).FirstOrDefault(IsPeriodText);
                    coverPeriodText ??= coverText;
                    if (coverText is not null && PeriodDate(coverText) is { } coverDate)
                        periodCandidates.Add(new PeriodCandidate(name, IsCover: true, coverDate.Jalali, coverDate.Date, coverDate.Clamped));
                    break;
                case SheetRole.Equity or SheetRole.FundUnits or SheetRole.FixedIncome or SheetRole.CommodityCertificates:
                    fundName ??= grid.TopTexts(3).FirstOrDefault(text => text.StartsWith("صندوق", StringComparison.Ordinal));
                    AddPeriodCandidate(grid, periodCandidates);
                    ReadHoldingsSheet(grid, role);
                    break;
                case SheetRole.Deposits:
                    AddPeriodCandidate(grid, periodCandidates);
                    if (ReadDeposits(grid, deposits, issues, weightDenominators)) depositSheetsRead++;
                    break;
                case SheetRole.Other:
                    // BUG-116: a sheet with several numbered tables, none of them on top (Malek Atiyeh: «املاک» then
                    // «واحدهای صندوق» on one sheet); each table that names a holdings section is read on its own.
                    var tables = SubTables(grid);
                    foreach (var (tableRole, table) in tables)
                    {
                        AddPeriodCandidate(table, periodCandidates);
                        ReadHoldingsSheet(table, tableRole);
                    }

                    if (tables.Count == 0) AddTitlePeriodFallback(grid, periodCandidates);
                    break;
                case SheetRole.Derivatives:
                    AddTitlePeriodFallback(grid, periodCandidates);
                    break;
            }

            foreach (var assetTitle in role == SheetRole.Income ? [] : UnsupportedAssetTitles(grid))
                issues.Add(new(FundDisclosureIssueSeverity.Warning, FundDisclosureIssueCodes.UnsupportedAssetTable,
                    $"جدول «{assetTitle}» در شیت «{DisplayName(name)}» در ساپیو خوانده نمی‌شود؛ ارزش آن در ترکیب دارایی‌ها نیست.", name));
        }

        void ReadHoldingsSheet(SheetGrid grid, SheetRole role)
        {
            if (role == SheetRole.Equity) equitySheets++;
            var dates = DateRow(grid);
            if (dates is { } dateRow && dateRow.Dates.Count >= 2) periodStart ??= dateRow.Dates[0];
            if (!runs.TryGetValue(role, out var run)) runs[role] = run = new SectionRun();
            var page = ReadHoldings(grid, Section(role), run.Layout, issues, weightDenominators);
            if (page is null)
            {
                unreadSheets.Add((role, grid.Name, HasItemRows(grid)));
                return;
            }

            CheckPage(grid, run, page, issues);
            if (page.Lines.Count == 0 && page.CarryIn is null)
                issues.Add(new(FundDisclosureIssueSeverity.Warning, FundDisclosureIssueCodes.HoldingsTableEmpty,
                    $"جدول شیت «{DisplayName(grid.Name)}» خالی است.", grid.Name));
            lines.AddRange(page.Lines);
            lastHoldingsRole = role;
            if (role != SheetRole.Equity) otherHoldingSheetsRead++;
        }

        // BUG-116: a commodity, real-estate or fixed-income fund has no equity table, or an empty one; the report is
        // blocked only when no section at all (holdings or deposits) was read.
        var anySectionRead = runs.Values.Any(run => run.Pages > 0) || depositSheetsRead > 0;
        foreach (var (role, name, hasItems) in unreadSheets)
        {
            var anyRead = runs.TryGetValue(role, out var run) && run.Pages > 0;
            // An equity sheet with share rows whose columns are not understood still blocks: storing the report without
            // its shares would be wrong. Without such rows (an empty table) it is an error when another section was read.
            issues.Add(role == SheetRole.Equity && !anyRead
                ? new(anySectionRead && !hasItems ? FundDisclosureIssueSeverity.Error : FundDisclosureIssueSeverity.Blocking, "HOLDINGS_HEADER_LAYOUT",
                    $"ستون‌های شیت «{DisplayName(name)}» شناخته نشد: باید چهار ستون «تعداد» (اول دوره، خرید، فروش، پایان دوره) و «خالص ارزش فروش» پایان دوره داشته باشد.", name)
                : anyRead
                    ? new(FundDisclosureIssueSeverity.Error, FundDisclosureIssueCodes.HoldingsSheetNotRead,
                        $"شیت «{DisplayName(name)}» بخشی از همین جدول است ولی ستون‌هایش شناخته نشد و خوانده نشد؛ گزارش ناقص است.", name)
                    : new(FundDisclosureIssueSeverity.Error, "HOLDINGS_HEADER_LAYOUT",
                        $"ستون‌های شیت «{DisplayName(name)}» شناخته نشد: باید چهار ستون «تعداد» (اول دوره، خرید، فروش، پایان دوره) و «خالص ارزش فروش» پایان دوره داشته باشد.", name));
        }

        if (equitySheets == 0)
            issues.Add(anySectionRead
                ? new(FundDisclosureIssueSeverity.Warning, "EQUITY_SHEET_NOT_FOUND",
                    "شیت سهام در فایل نیست؛ بخش‌های دیگر فایل (واحد صندوق، اوراق، گواهی سپردهٔ کالایی، سپرده) خوانده شد.")
                : new(FundDisclosureIssueSeverity.Blocking, "EQUITY_SHEET_NOT_FOUND",
                    "هیچ جدول پرتفویی (سهام، واحد صندوق، اوراق، گواهی سپردهٔ کالایی یا سپرده) در فایل خوانده نشد."));
        if (hiddenSheets.Count > 0)
            issues.Add(new(FundDisclosureIssueSeverity.Info, FundDisclosureIssueCodes.HiddenSheetsIgnored,
                $"شیت‌های پنهان فایل خوانده نشد: {string.Join("، ", hiddenSheets.Select(sheet => $"«{sheet}»"))}."));

        var periodEnd = ChoosePeriod(periodCandidates, issues);
        if (periodEnd is null)
            issues.Add(new(FundDisclosureIssueSeverity.Blocking, "PERIOD_NOT_FOUND", "تاریخ «برای ماه منتهی به …» پیدا نشد."));
        else if (coverPeriodText is not null && !CoverAgrees(coverPeriodText, periodEnd.Value.Jalali))
            issues.Add(new(FundDisclosureIssueSeverity.Warning, "COVER_PERIOD_CONFLICT",
                $"تاریخ صفحهٔ نخست («{coverPeriodText}») با تاریخ شیت‌ها ({periodEnd.Value.Jalali}) یکی نیست.", RawValue: coverPeriodText));
        if (fundName is null)
            issues.Add(new(FundDisclosureIssueSeverity.Warning, "FUND_NAME_NOT_FOUND", "نام صندوق در فایل پیدا نشد؛ صندوق را دستی انتخاب کنید."));

        lines = ScaleWeights(lines);
        var (totalAssets, totalSource) = TotalAssets(weightDenominators, lines);
        return new FundMonthlyDisclosure(fundName, periodEnd?.Jalali, periodEnd?.Date, periodStart?.Jalali, periodStart?.Date,
            totalAssets, totalSource, sheets, lines, deposits, issues);
    }

    private enum SheetRole { Other, Cover, Equity, FundUnits, FixedIncome, CommodityCertificates, Deposits, Derivatives, Income }

    private static SheetRole Classify(SheetGrid grid)
    {
        var top = grid.TopTexts(8);
        if (grid.Cells.Count == 0) return SheetRole.Other;
        if (top.Any(text => text.Contains("درآمد", StringComparison.Ordinal) && text.Contains("صورت وضعیت", StringComparison.Ordinal)))
            return SheetRole.Income;
        var isPortfolio = top.Any(text => IsPortfolioWord(text) && !text.Contains("افشای", StringComparison.Ordinal));
        if (!isPortfolio)
            return grid.TopTexts(40).Any(IsPortfolioWord) ? SheetRole.Cover : SheetRole.Other;

        // BUG-116: an income table under a copied portfolio title («2-1- درآمد حاصل از سرمایه‌گذاری در سهام», Ravaj).
        if (top.Any(text => SectionNumberRegex().IsMatch(text) && text.Contains("درآمد حاصل", StringComparison.Ordinal)))
            return SheetRole.Income;
        var header = grid.TopTexts(12);
        if (!header.Any(IsChangesTitle))
            return SheetRole.Derivatives;
        var titleRole = SectionTitleRole(grid);
        // BUG-116: a commodity or fixed-income table may name its change columns «افزایش» and «کاهش» like deposits (Sadaf).
        if (header.Any(text => text == "افزایش") && header.Any(text => text == "کاهش"))
            return titleRole is SheetRole.CommodityCertificates or SheetRole.FixedIncome ? titleRole.Value : SheetRole.Deposits;
        if (titleRole is { } fromTitle) return fromTitle;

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

    /// <summary>
    /// The block header over purchases and sales: «تغییرات طی دوره», or only «طی دوره». BUG-116: the month may stand for
    /// the period («تغییرات طی آبان ماه», Vbazar, Zarfam).
    /// </summary>
    private static bool IsChangesTitle(string text) =>
        text.Contains("تغییرات طی دوره", StringComparison.Ordinal) || Compact(text) == "طیدوره" ||
        ChangesTitleRegex().IsMatch(Compact(text));

    /// <summary>A block title («خرید طی دوره», «فروش/ابطال طی آبان ماه», …), never a column label.</summary>
    private static bool IsBlockTitle(string text) =>
        BlockTitles.Any(title => string.Equals(Compact(title), Compact(text), StringComparison.Ordinal)) || BlockTitleRegex().IsMatch(Compact(text));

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
            // «سرمایه‌گذاری» is written with a space, a ZWNJ or a direction mark (removed by normalizing) between its parts.
            if (!Compact(text).Contains("سرمایهگذاریدر", StringComparison.Ordinal) || !SectionNumberRegex().IsMatch(text)) continue;
            if (RoleOfTitle(text) is { } role) return role;
        }

        return null;
    }

    /// <summary>
    /// BUG-116: the numbered holdings tables of a sheet that is not itself a holdings sheet, each as its own grid from
    /// its title row to the next numbered title. Empty when the sheet has none.
    /// </summary>
    private static IReadOnlyList<(SheetRole Role, SheetGrid Table)> SubTables(SheetGrid grid)
    {
        var titles = grid.RowNumbers.Select(row => (Row: row, Text: string.Join(' ', grid.RowCells(row).Select(grid.Text).Where(value => value is not null))))
            .Where(title => Compact(title.Text).Contains("سرمایهگذاریدر", StringComparison.Ordinal) && SectionNumberRegex().IsMatch(title.Text))
            .ToArray();
        var tables = new List<(SheetRole, SheetGrid)>();
        for (var i = 0; i < titles.Length; i++)
        {
            if (RoleOfTitle(titles[i].Text) is not { } role) continue;
            var end = i + 1 < titles.Length ? titles[i + 1].Row : int.MaxValue;
            var cells = grid.Cells.Where(cell => cell.Row >= titles[i].Row && cell.Row < end).ToArray();
            tables.Add((role, new SheetGrid(grid.Name, grid.Index, cells)));
        }

        return tables;
    }

    /// <summary>BUG-116: numbered tables of assets Sapio does not read (real estate, projects), by their title.</summary>
    private static IEnumerable<string> UnsupportedAssetTitles(SheetGrid grid) =>
        grid.RowNumbers.Select(row => string.Join(' ', grid.RowCells(row).Select(grid.Text).Where(value => value is not null)))
            .Where(text => SectionNumberRegex().IsMatch(text) && Compact(text).Contains("سرمایهگذاری", StringComparison.Ordinal) &&
                           (text.Contains("املاک", StringComparison.Ordinal) || text.Contains("مستغلات", StringComparison.Ordinal) ||
                            text.Contains("پروژه", StringComparison.Ordinal)))
            .Select(text => SectionNumberRegex().Replace(text, " ").Trim());

    private static SheetRole? RoleOfTitle(string title)
    {
        // BUG-110: before the fixed-income words, since a template may copy the fixed-income title onto this sheet.
        var compact = Compact(title);
        if (compact.Contains("گواهیسپردهکالا", StringComparison.Ordinal) || compact.Contains("سپردهکالایی", StringComparison.Ordinal))
            return SheetRole.CommodityCertificates;
        if (title.Contains("واحدهای صندوق", StringComparison.Ordinal) || title.Contains("واحد صندوق", StringComparison.Ordinal)) return SheetRole.FundUnits;
        if (title.Contains("درآمد ثابت", StringComparison.Ordinal) || title.Contains("علی الحساب", StringComparison.Ordinal)) return SheetRole.FixedIncome;
        if (title.Contains("سهام", StringComparison.Ordinal) || title.Contains("حق تقدم", StringComparison.Ordinal)) return SheetRole.Equity;
        return null;
    }

    private static FundDisclosureSection Section(SheetRole role) => role switch
    {
        SheetRole.FundUnits => FundDisclosureSection.FundUnits,
        SheetRole.FixedIncome => FundDisclosureSection.FixedIncome,
        SheetRole.CommodityCertificates => FundDisclosureSection.CommodityCertificates,
        _ => FundDisclosureSection.Equity
    };

    private enum Block { None, Beginning, Purchase, Sale, Ending }

    private enum Field { Quantity, Cost, Value, Proceeds, Price, Weight }

    /// <summary>The columns of a holdings table: (block, field) → column, the «افزایش سرمایه» column and the last header row.</summary>
    private sealed record HoldingsColumns(IReadOnlyDictionary<(Block, Field), int> Map, int? CapitalIncrease, int LastHeaderRow)
    {
        public int? this[Block block, Field field] => Map.TryGetValue((block, field), out var column) ? column : null;
    }

    /// <summary>
    /// Σ of the three amounts the completeness check compares: month-end value, purchase cost and sale proceeds.
    /// Null where the row has no number in that column.
    /// </summary>
    private sealed record RowSums(decimal? Value, decimal? Purchase, decimal? Sale)
    {
        public static readonly RowSums Zero = new(0m, 0m, 0m);

        public RowSums Add(RowSums other) => new((Value ?? 0m) + (other.Value ?? 0m), (Purchase ?? 0m) + (other.Purchase ?? 0m), (Sale ?? 0m) + (other.Sale ?? 0m));
    }

    /// <summary>One page of a holdings table: its lines, their sums, and the carry and total rows it holds.</summary>
    private sealed record HoldingsPage(
        IReadOnlyList<FundDisclosureLine> Lines,
        RowSums Sums,
        (int Row, RowSums Sums)? CarryIn,
        (int Row, RowSums Sums)? CarryOut,
        (int Row, RowSums Sums)? Total,
        HoldingsColumns Columns);

    /// <summary>The pages of one role read so far (BUG-110).</summary>
    private sealed class SectionRun
    {
        public HoldingsColumns? Layout { get; set; }
        public RowSums Sums { get; set; } = RowSums.Zero;
        public int Pages { get; set; }
    }

    /// <summary>
    /// Reads one page of a holdings table. A page without a header of its own that starts with the carried-in total
    /// takes <paramref name="inherited"/>, the columns of the previous page of the same role.
    /// </summary>
    /// <returns>Null when the sheet's columns were not recognised and nothing was read.</returns>
    private static HoldingsPage? ReadHoldings(
        SheetGrid grid,
        FundDisclosureSection section,
        HoldingsColumns? inherited,
        List<FundDisclosureIssue> issues,
        List<decimal> weightDenominators)
    {
        var columns = Columns(grid, issues);
        if (columns is null && inherited is not null && CarryInRow(grid) is { } carryRow)
            columns = inherited with { LastHeaderRow = carryRow - 1 };
        if (columns is null) return null;

        var firstNumericColumn = columns.Map.Values.Min();
        var weightColumn = columns[Block.Ending, Field.Weight] ?? 0;
        var endingValueColumn = columns[Block.Ending, Field.Value]!.Value;
        var sums = RowSums.Zero;
        (int Row, RowSums Sums)? carryIn = null, carryOut = null, total = null;
        var pageLines = new List<FundDisclosureLine>();
        foreach (var row in grid.RowsAfter(columns.LastHeaderRow))
        {
            var name = grid.NameOf(row, firstNumericColumn);
            var numbers = grid.NumericCount(row);
            if (name is null && numbers == 0) continue;
            var beginQuantityCell = grid.Cell(row, columns[Block.Beginning, Field.Quantity]!.Value);
            var endQuantityCell = grid.Cell(row, columns[Block.Ending, Field.Quantity]!.Value);
            var label = name is null ? FundDisclosureRowKind.Item : FundDisclosureRowLabel.Classify(name);
            if (label == FundDisclosureRowKind.CarryIn)
            {
                carryIn ??= (row, AmountsOf(grid, row, columns));
                continue;
            }

            if (label == FundDisclosureRowKind.CarryOut)
            {
                carryOut = (row, AmountsOf(grid, row, columns));
                continue;
            }

            // A total is labelled («جمع»), or a named row with amounts but no quantities, or (BUG-110) a row without a
            // name that has a month-end value after the lines, as the last row of a Codal page («=SUM(Y9:Y31)»).
            var isTotal = label == FundDisclosureRowKind.Total ||
                          name is not null && label == FundDisclosureRowKind.Item && numbers > 0 && IsBlank(beginQuantityCell) && IsBlank(endQuantityCell) ||
                          name is null && (pageLines.Count > 0 || carryIn is not null) && grid.Number(row, endingValueColumn) is not null &&
                          !HasItemsAfter(grid, row, firstNumericColumn);
            if (isTotal)
            {
                total = (row, AmountsOf(grid, row, columns));
                break;
            }

            if (name is null || numbers < 2 || label != FundDisclosureRowKind.Item) continue;

            var errors = columns.Map.Values.Select(column => grid.Cell(row, column)).Where(cell => cell?.IsError == true).ToArray();
            foreach (var error in errors)
                issues.Add(new(FundDisclosureIssueSeverity.Error, "EXCEL_ERROR_VALUE",
                    $"سلول {error!.Address} در «{name}» خطای اکسل دارد و صفر حساب نشد.", grid.Name, error.Address, error.Value));
            if (errors.Any(error => columns.Map.Where(pair => pair.Key.Item2 == Field.Quantity).Any(pair => pair.Value == error!.Column)))
                continue;

            decimal? Amount(Block b, Field f) => columns[b, f] is { } column ? grid.Number(row, column) : null;
            decimal Quantity(Block b) => Math.Abs(Amount(b, Field.Quantity) ?? 0m);
            var normalized = FundSecurityName.Normalize(name);
            var line = new FundDisclosureLine(
                section, FundInstrumentKindRule.Classify(section, normalized), name.Trim(), normalized, grid.Name, grid.Index, row,
                Quantity(Block.Beginning), Amount(Block.Beginning, Field.Cost), Amount(Block.Beginning, Field.Value),
                Quantity(Block.Purchase), Amount(Block.Purchase, Field.Cost) ?? Amount(Block.Purchase, Field.Value),
                Quantity(Block.Sale), Math.Abs(Amount(Block.Sale, Field.Proceeds) ?? Amount(Block.Sale, Field.Value) ?? 0m),
                Quantity(Block.Ending), Amount(Block.Ending, Field.Price), Amount(Block.Ending, Field.Cost), Amount(Block.Ending, Field.Value),
                Amount(Block.Ending, Field.Weight),
                columns.CapitalIncrease is { } increaseColumn ? Math.Abs(grid.Number(row, increaseColumn) ?? 0m) : 0m);
            sums = sums.Add(new RowSums(line.EndingValue, line.PurchaseCost, line.SaleProceeds));
            pageLines.Add(line);
            if (weightColumn > 0 && grid.Cell(row, weightColumn)?.Formula is { } formula && Denominator(formula) is { } denominator)
                weightDenominators.Add(denominator);
            if (line.ReconciliationDifference != 0)
                issues.Add(new(FundDisclosureIssueSeverity.Warning, "ROW_NOT_RECONCILED",
                    line.CapitalIncreaseQuantity == 0
                        ? $"«{line.RawName}»: اول دوره + خرید − فروش با پایان دوره {line.ReconciliationDifference:N0} اختلاف دارد."
                        : $"«{line.RawName}»: اول دوره + افزایش سرمایه + خرید − فروش با پایان دوره {line.ReconciliationDifference:N0} اختلاف دارد.",
                    grid.Name, $"A{row}"));
        }

        // BUG-110: a template may put commodity certificates under a copied fixed-income title; the names decide.
        if (section == FundDisclosureSection.FixedIncome && pageLines.Count > 0 &&
            pageLines.All(line => FundInstrumentKindRule.IsCommodityName(line.NormalizedName)))
            pageLines = pageLines.Select(line => line with
            {
                Section = FundDisclosureSection.CommodityCertificates, Kind = FundEquitySecurityType.CommodityCertificate
            }).ToList();

        return new HoldingsPage(pageLines, sums, carryIn, carryOut, total, columns);
    }

    /// <summary>The columns of a holdings sheet from its own header, or null when they are not recognised.</summary>
    private static HoldingsColumns? Columns(SheetGrid grid, List<FundDisclosureIssue> issues)
    {
        var layout = HeaderLayout(grid, issues);
        if (layout is null) return null;
        var columns = new Dictionary<(Block, Field), int>();
        var block = Block.None;
        var quantityColumns = 0;
        int? capitalIncreaseColumn = null;
        foreach (var (column, label) in layout.Labels)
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

        return quantityColumns != 4 || !columns.ContainsKey((Block.Ending, Field.Value))
            ? null
            : new HoldingsColumns(columns, capitalIncreaseColumn, layout.LastHeaderRow);
    }

    /// <summary>The three compared amounts of a carry or total row, in the table's columns.</summary>
    private static RowSums AmountsOf(SheetGrid grid, int row, HoldingsColumns columns)
    {
        decimal? Number(Block block, params Field[] fields) =>
            fields.Select(field => columns[block, field]).OfType<int>().Select(column => grid.Number(row, column)).FirstOrDefault(value => value is not null);

        var sale = Number(Block.Sale, Field.Proceeds, Field.Value);
        return new RowSums(Number(Block.Ending, Field.Value), Number(Block.Purchase, Field.Cost, Field.Value), sale is { } amount ? Math.Abs(amount) : null);
    }

    /// <summary>
    /// True when holdings follow <paramref name="row"/>: an unnamed row with amounts is then a subtotal inside the
    /// table, not its end.
    /// </summary>
    private static bool HasItemsAfter(SheetGrid grid, int row, int firstNumericColumn) =>
        grid.RowsAfter(row).Any(next => grid.NameOf(next, firstNumericColumn) is { } name && grid.NumericCount(next) >= 2 &&
                                        FundDisclosureRowLabel.Classify(name) == FundDisclosureRowKind.Item);

    /// <summary>BUG-116: the sheet has at least one named row with numbers that is not a total or carry row.</summary>
    private static bool HasItemRows(SheetGrid grid) =>
        grid.RowNumbers.Any(row => grid.NumericCount(row) >= 2 && grid.NameOf(row, int.MaxValue) is { } name &&
                                   FundDisclosureRowLabel.Classify(name) == FundDisclosureRowKind.Item && JalaliDate(name) is null);

    /// <summary>The «جمع نقل از صفحه قبل» row near the top of a sheet, if any.</summary>
    private static int? CarryInRow(SheetGrid grid)
    {
        foreach (var row in grid.RowNumbers.Take(20))
        {
            var name = grid.NameOf(row, int.MaxValue);
            if (name is not null && FundDisclosureRowLabel.Classify(name) == FundDisclosureRowKind.CarryIn) return row;
        }

        return null;
    }

    /// <summary>
    /// BUG-110: the completeness checks of one page. A carried-in total must equal the run's sum before the page, a
    /// carried-out total the sum including it, and a final total either the whole run (it includes the carried-in
    /// row) or the page alone (a template that totals every page). Amounts the row leaves empty are not compared.
    /// </summary>
    private static void CheckPage(SheetGrid grid, SectionRun run, HoldingsPage page, List<FundDisclosureIssue> issues)
    {
        var before = run.Sums;
        var after = before.Add(page.Sums);
        if (page.CarryIn is { } carryIn)
            CompareAmounts(grid, carryIn.Row, page.Columns, carryIn.Sums, [before], FundDisclosureIssueCodes.CarryChainMismatch, "جمع نقل از صفحه قبل", issues);
        if (page.CarryOut is { } carryOut)
            CompareAmounts(grid, carryOut.Row, page.Columns, carryOut.Sums, [after], FundDisclosureIssueCodes.CarryChainMismatch, "جمع نقل به صفحه بعد", issues);
        if (page.Total is { } total)
            CompareAmounts(grid, total.Row, page.Columns, total.Sums,
                page.CarryIn is { } carried ? [after, carried.Sums.Add(page.Sums)] : [after, page.Sums],
                FundDisclosureIssueCodes.SectionTotalMismatch, "جمع", issues);

        run.Sums = after;
        run.Layout = page.Columns;
        run.Pages++;
    }

    private static void CompareAmounts(
        SheetGrid grid,
        int row,
        HoldingsColumns columns,
        RowSums inFile,
        IReadOnlyList<RowSums> accepted,
        string code,
        string rowLabel,
        List<FundDisclosureIssue> issues)
    {
        void Compare(string measure, decimal? fileAmount, Func<RowSums, decimal?> read, int? column)
        {
            if (fileAmount is not { } expected) return;
            var tolerance = Math.Max(1000m, Math.Abs(expected) * 0.0001m);
            if (accepted.Any(sums => Math.Abs(expected - (read(sums) ?? 0m)) <= tolerance)) return;
            var sum = read(accepted[0]) ?? 0m;
            issues.Add(new(FundDisclosureIssueSeverity.Error, code,
                $"در شیت «{grid.Name}» ردیف «{rowLabel}» برای {measure} {expected:N0} است ولی جمع ردیف‌های خوانده‌شده {sum:N0} است؛ گزارش ممکن است ناقص باشد.",
                grid.Name, column is { } at ? grid.Cell(row, at)?.Address ?? $"A{row}" : $"A{row}", expected.ToString(CultureInfo.InvariantCulture)));
        }

        Compare("ارزش پایان دوره", inFile.Value, sums => sums.Value, columns[Block.Ending, Field.Value]);
        Compare("مبلغ خرید", inFile.Purchase, sums => sums.Purchase, columns[Block.Purchase, Field.Cost] ?? columns[Block.Purchase, Field.Value]);
        Compare("مبلغ فروش", inFile.Sale, sums => sums.Sale, columns[Block.Sale, Field.Proceeds] ?? columns[Block.Sale, Field.Value]);
    }

    /// <returns>False when the deposit columns were not recognised and nothing was read.</returns>
    private static bool ReadDeposits(SheetGrid grid, List<FundDisclosureDeposit> deposits, List<FundDisclosureIssue> issues, List<decimal> weightDenominators)
    {
        var layout = HeaderLayout(grid, issues);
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
                $"ستون‌های «مبلغ» اول و پایان دوره در شیت «{DisplayName(grid.Name)}» پیدا نشد؛ سپرده‌ها خوانده نشد.", grid.Name));
            return false;
        }

        var firstNumeric = new[] { beginning, increase, decrease, ending, weight }.Where(value => value is not null).Min()!.Value;
        decimal sum = 0;
        var rows = new List<FundDisclosureDeposit>();
        foreach (var row in grid.RowsAfter(layout.LastHeaderRow))
        {
            var name = grid.NameOf(row, firstNumeric);
            // BUG-110: the total row of a Codal deposits page has no label, only the sums.
            if (name is null && rows.Count > 0 && grid.Number(row, ending.Value) is not null && !HasItemsAfter(grid, row, firstNumeric))
            {
                CompareTotal(grid, row, ending.Value, sum, issues);
                break;
            }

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
        return true;
    }

    /// <summary>
    /// Weights are fractions of total assets; a section written in percentage points (Σ &gt; 150%) is divided by 100.
    /// BUG-110: decided over all pages of a section, since one continuation page alone may sum to less than 150.
    /// </summary>
    private static List<FundDisclosureLine> ScaleWeights(IReadOnlyList<FundDisclosureLine> lines)
    {
        var scales = lines.GroupBy(line => line.Section)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.EndingWeight ?? 0m) > 1.5m ? 0.01m : 1m);
        return lines.Select(line => scales[line.Section] == 1m ? line : line with { EndingWeight = line.EndingWeight * scales[line.Section] }).ToList();
    }

    private static void CompareTotal(SheetGrid grid, int row, int valueColumn, decimal sum, List<FundDisclosureIssue> issues)
    {
        if (valueColumn <= 0 || grid.Number(row, valueColumn) is not { } total) return;
        var tolerance = Math.Max(1000m, Math.Abs(total) * 0.0001m);
        if (Math.Abs(total - sum) > tolerance)
            issues.Add(new(FundDisclosureIssueSeverity.Error, FundDisclosureIssueCodes.SectionTotalMismatch,
                $"در شیت «{grid.Name}» سطر جمع {total:N0} و جمع ردیف‌ها {sum:N0} است؛ گزارش ممکن است ناقص باشد.", grid.Name, grid.Cell(row, valueColumn)?.Address));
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
    private static Layout? HeaderLayout(SheetGrid grid, List<FundDisclosureIssue> issues)
    {
        if (DateRow(grid) is not { } dates) return null;
        var firstData = grid.RowsAfter(dates.Row).FirstOrDefault(row => grid.NumericCount(row) >= 2 && grid.NameOf(row, int.MaxValue) is not null);
        // BUG-116: a table without any line (Silver, Soodban: an empty equity table) still has its header: the rows under
        // the dates up to a total row, at most six.
        if (firstData == 0)
            firstData = grid.RowsAfter(dates.Row).Take(7)
                .FirstOrDefault(row => grid.NameOf(row, int.MaxValue) is { } name && FundDisclosureRowLabel.Classify(name) != FundDisclosureRowKind.Item,
                    grid.RowsAfter(dates.Row).Skip(6).FirstOrDefault(int.MaxValue));
        if (firstData == int.MaxValue && !grid.RowsAfter(dates.Row).Any()) return null;
        var labels = new SortedDictionary<int, string>();
        foreach (var row in grid.RowsAfter(dates.Row).TakeWhile(row => row < firstData))
        foreach (var cell in grid.RowCells(row))
        {
            var text = grid.Text(cell);
            if (text is null || IsBlockTitle(text)) continue;
            // BUG-110: a unit row («ریال», «درصد») under the labels never replaces a column's label.
            if (UnitOf(text) is { } unit)
            {
                if (unit != "ریال" && unit != "درصد" && !issues.Any(issue => issue.Code == "HOLDINGS_UNIT_NOT_RIAL" && issue.SheetName == grid.Name))
                    issues.Add(new(FundDisclosureIssueSeverity.Error, "HOLDINGS_UNIT_NOT_RIAL",
                        $"واحد مبالغ شیت «{grid.Name}» «{text}» است؛ مبالغ به ریال فرض شده‌اند و باید بررسی شوند.", grid.Name, cell.Address, text));
                if (labels.ContainsKey(cell.Column)) continue;
            }

            // BUG-116: «افزایش سرمایه» over a «تعداد» (Diba, Petrosaba) stays the column's label: it is not a fifth quantity.
            // A purchase column that also names capital increases («خرید / افزایش سرمایه», Petroagah) keeps its «تعداد».
            if (labels.TryGetValue(cell.Column, out var upper) && IsCapitalIncreaseLabel(upper) && !upper.Contains("خرید", StringComparison.Ordinal)) continue;
            labels[cell.Column] = text;
        }

        var lastHeader = grid.RowsAfter(dates.Row).TakeWhile(row => row < firstData).DefaultIfEmpty(dates.Row).Max();
        return new Layout(dates.Row, lastHeader, labels.Select(pair => (pair.Key, pair.Value)).ToArray());
    }

    /// <summary>
    /// The row of the table's dates: two Jalali dates (start and end of the period). BUG-116: a new fund has no start
    /// date, so a row whose only text is one date is accepted when no row has two.
    /// </summary>
    private static (int Row, IReadOnlyList<(string Jalali, DateOnly Date)> Dates)? DateRow(SheetGrid grid)
    {
        (int Row, IReadOnlyList<(string Jalali, DateOnly Date)> Dates)? single = null;
        var firstRow = grid.RowNumbers.FirstOrDefault();
        foreach (var row in grid.RowNumbers.Where(row => row <= Math.Max(15, firstRow + 14)))
        {
            var texts = grid.RowCells(row).Select(cell => grid.Text(cell)).Where(text => text is not null).Select(text => text!).ToArray();
            var dates = texts.Select(JalaliDate).Where(date => date is not null).Select(date => date!.Value).ToArray();
            if (dates.Length >= 2) return (row, dates);
            // A mistyped start date («145/07/30», Zargar) is still the date row's start column.
            if (single is null && dates.Length == 1 && texts.All(text => IsChangesTitle(text) || IsBlockTitle(text) || JalaliDate(text) is not null ||
                                                                         BrokenDateRegex().IsMatch(text)) &&
                JalaliDateRegex().Replace(texts.First(text => JalaliDate(text) is not null), string.Empty).Trim().Length == 0)
                single = (row, dates);
        }

        return single;
    }

    /// <summary>A period end, the sheet it came from, and whether its day was past the month's last day.</summary>
    private sealed record PeriodCandidate(string SheetName, bool IsCover, string Jalali, DateOnly Date, bool Clamped);

    /// <summary>«برای ماه منتهی به 1405/08/30», «به تاریخ 30 آبان 1405»: a title that states the period's end.</summary>
    private static bool IsPeriodText(string text) =>
        text.Contains("منتهی به", StringComparison.Ordinal) || text.Contains("به تاریخ", StringComparison.Ordinal);

    /// <summary>
    /// BUG-116: the period end of a holdings or deposits sheet: the date of its title, else the last date of its date
    /// row (a sheet whose title has no date, as in Andookhteh).
    /// </summary>
    private static void AddPeriodCandidate(SheetGrid grid, List<PeriodCandidate> candidates)
    {
        var title = grid.TopTexts(8).Where(IsPeriodText).Select(PeriodDate).FirstOrDefault(date => date is not null);
        if (title is { } fromTitle)
        {
            candidates.Add(new PeriodCandidate(grid.Name, IsCover: false, fromTitle.Jalali, fromTitle.Date, fromTitle.Clamped));
            return;
        }

        if (DateRow(grid) is { } dates)
        {
            var end = dates.Dates[^1];
            candidates.Add(new PeriodCandidate(grid.Name, IsCover: false, end.Jalali, end.Date, false));
        }
    }

    /// <summary>
    /// BUG-116: the title date of another portfolio sheet (a cover read as derivatives, as in Malek Atiyeh). Used like a
    /// cover date: only when no holdings or deposits sheet gives one.
    /// </summary>
    private static void AddTitlePeriodFallback(SheetGrid grid, List<PeriodCandidate> candidates)
    {
        if (grid.TopTexts(8).Any(IsPortfolioWord) && grid.TopTexts(8).FirstOrDefault(IsPeriodText) is { } title && PeriodDate(title) is { } date)
            candidates.Add(new PeriodCandidate(grid.Name, IsCover: true, date.Jalali, date.Date, date.Clamped));
    }

    /// <summary>
    /// BUG-116: the period is the date most holdings and deposits sheets give (ties: the first such sheet); the cover's
    /// date is used only when no such sheet has one. Sheets that disagree raise a warning naming both dates.
    /// </summary>
    private static (string Jalali, DateOnly Date)? ChoosePeriod(IReadOnlyList<PeriodCandidate> candidates, List<FundDisclosureIssue> issues)
    {
        var portfolio = candidates.Where(candidate => !candidate.IsCover).ToArray();
        // Covers and other title-only sheets: the first one, in sheet order.
        var pool = portfolio.Length > 0 ? portfolio : candidates.Where(candidate => candidate.IsCover).Take(1).ToArray();
        if (pool.Length == 0) return null;
        var chosen = pool.GroupBy(candidate => candidate.Jalali)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => Array.IndexOf(pool, group.First()))
            .First();
        var others = pool.Where(candidate => candidate.Jalali != chosen.Key).ToArray();
        if (others.Length > 0)
            issues.Add(new(FundDisclosureIssueSeverity.Warning, FundDisclosureIssueCodes.PeriodConflict,
                $"تاریخ شیت‌ها یکی نیست: {chosen.Key} در {string.Join("، ", chosen.Select(candidate => $"«{DisplayName(candidate.SheetName)}»"))} " +
                $"و {string.Join("، ", others.Select(candidate => $"{candidate.Jalali} در «{DisplayName(candidate.SheetName)}»"))}؛ {chosen.Key} ملاک شد.",
                others[0].SheetName, RawValue: others[0].Jalali));
        if (chosen.Any(candidate => candidate.Clamped))
            issues.Add(new(FundDisclosureIssueSeverity.Warning, FundDisclosureIssueCodes.PeriodDayClamped,
                $"روز تاریخ پایان دوره در فایل از روزهای ماه بیشتر است؛ آخر ماه ({chosen.Key}) ملاک شد.", chosen.First().SheetName));
        var first = chosen.First();
        return (first.Jalali, first.Date);
    }

    /// <summary>A period date written as numbers («1405/08/30», «۱۴۰۵-۸-۳۰») or in words («30 آبان ماه 1405»).</summary>
    private static (string Jalali, DateOnly Date, bool Clamped)? PeriodDate(string text)
    {
        var numeric = JalaliDateRegex().Match(text);
        if (numeric.Success) return Resolve(numeric.Groups[1].Value, numeric.Groups[2].Value, numeric.Groups[3].Value);
        var written = CoverDateRegex().Match(text);
        if (!written.Success) return null;
        var month = Array.IndexOf(JalaliMonths, written.Groups[2].Value) + 1;
        return month == 0 ? null : Resolve(written.Groups[3].Value, month.ToString(CultureInfo.InvariantCulture), written.Groups[1].Value);
    }

    private static (string Jalali, DateOnly Date)? JalaliDate(string text)
    {
        var match = JalaliDateRegex().Match(text);
        return match.Success && Resolve(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value) is { } date ? (date.Jalali, date.Date) : null;
    }

    /// <summary>
    /// A Jalali date; BUG-116: a day past the month's last day (۱۴۰۵/۰۸/۳۱ in Narin; Aban has 30 days) is read as the
    /// month's last day and marked clamped.
    /// </summary>
    private static (string Jalali, DateOnly Date, bool Clamped)? Resolve(string yearText, string monthText, string dayText)
    {
        var year = int.Parse(yearText, CultureInfo.InvariantCulture);
        var month = int.Parse(monthText, CultureInfo.InvariantCulture);
        var day = int.Parse(dayText, CultureInfo.InvariantCulture);
        if (month is < 1 or > 12 || day is < 1 or > 31) return null;
        for (var candidate = day; candidate >= Math.Min(day, 29); candidate--)
        {
            var jalali = $"{year}/{month:00}/{candidate:00}";
            if (JalaliDateResolver.TryResolveDate(jalali, out var date)) return (jalali, date, candidate != day);
        }

        return null;
    }

    /// <summary>BUG-116: a sheet's name as shown in messages: trimmed, normalized letters, without direction marks.</summary>
    private static string DisplayName(string sheetName) => FundSecurityName.Normalize(sheetName);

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

    private static readonly string[] Units = ["ریال", "درصد", "%", "میلیونریال", "هزارریال", "میلیاردریال"];

    /// <summary>The unit a header text names when it is only a unit («ریال», «(میلیون ریال)», «درصد»); otherwise null.</summary>
    private static string? UnitOf(string text)
    {
        var compact = Compact(text).Trim('(', ')', '[', ']');
        return Units.FirstOrDefault(unit => string.Equals(unit, compact, StringComparison.Ordinal));
    }

    private static bool IsBlank(XlsxCell? cell) => cell is null || string.IsNullOrWhiteSpace(cell.Value);

    private static string Compact(string value) => value.Replace(" ", string.Empty, StringComparison.Ordinal);

    /// <summary>Section numbering such as «1-1-», «۱-۲-» or «-2-1» (written right to left).</summary>
    [GeneratedRegex(@"(?:^|\s)-?\d+(?:\s*-\s*\d+)+\s*-?(?:\s|$)")]
    private static partial Regex SectionNumberRegex();

    [GeneratedRegex(@"(1[34]\d{2})\s*[/\-]\s*(\d{1,2})\s*[/\-]\s*(\d{1,2})")]
    private static partial Regex JalaliDateRegex();

    [GeneratedRegex(@"^\d{1,4}\s*/\s*\d{1,2}\s*/\s*\d{1,2}$")]
    private static partial Regex BrokenDateRegex();

    [GeneratedRegex(@"(\d{1,2})\s+(\S+)\s+(?:ماه\s+)?(1[34]\d{2})")]
    private static partial Regex CoverDateRegex();

    /// <summary>A compact block title: «تغییرات طی آبان ماه», «طی آبانماه».</summary>
    [GeneratedRegex(@"^(?:تغییرات)?طی(?:فروردین|اردیبهشت|خرداد|تیر|مرداد|شهریور|مهر|آبان|آذر|دی|بهمن|اسفند)(?:ماه)?$")]
    private static partial Regex ChangesTitleRegex();

    /// <summary>A compact purchase or sale block title: «خرید طی دوره», «فروش/ابطال طی آبان ماه».</summary>
    [GeneratedRegex(@"^(?:تغییرات|خرید|فروش)?(?:/?(?:صدور|ابطال))?طی(?:دوره|فروردین|اردیبهشت|خرداد|تیر|مرداد|شهریور|مهر|آبان|آذر|دی|بهمن|اسفند)(?:ماه)?$")]
    private static partial Regex BlockTitleRegex();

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
