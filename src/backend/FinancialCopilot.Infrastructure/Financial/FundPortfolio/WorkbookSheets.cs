using System.Globalization;
using System.Text;
using ExcelDataReader;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio;

/// <summary>One sheet of a workbook: its position, its name as written and whether the workbook hides it.</summary>
internal sealed record WorkbookSheetInfo(int Index, string Name, bool Hidden);

/// <summary>
/// BUG-116: read-only cells of a workbook, whatever its file format. The monthly disclosure reader sees the same cell
/// grid for an .xlsx package and an old .xls (BIFF8) file.
/// </summary>
internal interface IWorkbookSheets : IDisposable
{
    IReadOnlyList<WorkbookSheetInfo> Sheets { get; }

    /// <summary>The workbook links to other workbooks; the links are ignored (BUG-096).</summary>
    bool ExternalLinksIgnored { get; }

    /// <summary>The cells of one sheet that hold a value or a formula.</summary>
    /// <exception cref="WorkbookSheetLimitException">The sheet has more real rows or columns than the limits allow.</exception>
    IReadOnlyList<XlsxCell> ReadCells(int sheetIndex);
}

internal enum WorkbookFormat { Unknown, Xlsx, Xls }

internal enum WorkbookSheetLimit { Rows, Columns }

/// <summary>BUG-116: one sheet is over a limit; the other sheets can still be read.</summary>
internal sealed class WorkbookSheetLimitException(string sheetName, WorkbookSheetLimit limit)
    : Exception($"Sheet '{sheetName}' exceeds the {(limit == WorkbookSheetLimit.Rows ? "row" : "column")} limit.")
{
    public string SheetName { get; } = sheetName;
    public WorkbookSheetLimit Limit { get; } = limit;
}

internal static class WorkbookFiles
{
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] CompoundFileSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>The format from the file's first bytes, never from its name (BUG-116).</summary>
    public static WorkbookFormat Detect(ReadOnlySpan<byte> content) =>
        content.StartsWith(ZipSignature) ? WorkbookFormat.Xlsx
        : content.StartsWith(CompoundFileSignature) ? WorkbookFormat.Xls
        : WorkbookFormat.Unknown;

    /// <summary>The file extension that matches the content: ".xlsx", ".xls", or null for anything else.</summary>
    public static string? Extension(ReadOnlySpan<byte> content) => Detect(content) switch
    {
        WorkbookFormat.Xlsx => ".xlsx",
        WorkbookFormat.Xls => ".xls",
        _ => null
    };

    public static IWorkbookSheets Open(byte[] content, FundPortfolioWorkbookLimits limits) => Detect(content) switch
    {
        WorkbookFormat.Xlsx => XlsxWorkbookPackage.Open(content, limits),
        WorkbookFormat.Xls => XlsWorkbook.Open(content, limits),
        _ => throw new InvalidDataException("The file is not an Excel workbook (.xlsx or .xls).")
    };
}

/// <summary>
/// BUG-116: an old Excel 97–2003 workbook (BIFF8, .xls) read with ExcelDataReader into the same cells as an .xlsx:
/// cached values only, formula text not available, the same size limits. A file that carries a VBA project is refused
/// like an .xlsm.
/// </summary>
internal sealed class XlsWorkbook : IWorkbookSheets
{
    private static readonly byte[] VbaStorageName = Encoding.Unicode.GetBytes("_VBA_PROJECT");
    private readonly IReadOnlyList<IReadOnlyList<XlsxCell>?> cells;
    private readonly IReadOnlyList<WorkbookSheetLimitException?> overLimit;

    static XlsWorkbook() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private XlsWorkbook(IReadOnlyList<WorkbookSheetInfo> sheets, IReadOnlyList<IReadOnlyList<XlsxCell>?> cells, IReadOnlyList<WorkbookSheetLimitException?> overLimit)
    {
        Sheets = sheets;
        this.cells = cells;
        this.overLimit = overLimit;
    }

    public IReadOnlyList<WorkbookSheetInfo> Sheets { get; }

    public bool ExternalLinksIgnored => false;

    public IReadOnlyList<XlsxCell> ReadCells(int sheetIndex) =>
        overLimit[sheetIndex] is { } exception ? throw exception : cells[sheetIndex]!;

    public void Dispose()
    {
    }

    public static XlsWorkbook Open(byte[] content, FundPortfolioWorkbookLimits limits)
    {
        if (content.LongLength > limits.MaxFileBytes) throw new InvalidDataException("Workbook exceeds the configured size limit.");
        if (content.AsSpan().IndexOf(VbaStorageName) >= 0)
            throw new InvalidDataException("Macros, embedded objects and ActiveX controls are not accepted.");
        try
        {
            using var reader = ExcelReaderFactory.CreateBinaryReader(new MemoryStream(content, writable: false));
            var sheets = new List<WorkbookSheetInfo>();
            var sheetCells = new List<IReadOnlyList<XlsxCell>?>();
            var overLimit = new List<WorkbookSheetLimitException?>();
            var parsed = 0;
            do
            {
                if (sheets.Count >= limits.MaxSheets) throw new InvalidDataException("Workbook exceeds the sheet limit.");
                var name = reader.Name ?? $"Sheet{sheets.Count + 1}";
                sheets.Add(new WorkbookSheetInfo(sheets.Count, name, !string.Equals(reader.VisibleState, "visible", StringComparison.OrdinalIgnoreCase)));
                var (read, exception) = ReadSheet(reader, name, limits, ref parsed);
                sheetCells.Add(read);
                overLimit.Add(exception);
            } while (reader.NextResult());

            return new XlsWorkbook(sheets, sheetCells, overLimit);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            throw new InvalidDataException("The file is not a readable .xls workbook.", exception);
        }
    }

    private static (IReadOnlyList<XlsxCell>? Cells, WorkbookSheetLimitException? OverLimit) ReadSheet(
        IExcelDataReader reader, string name, FundPortfolioWorkbookLimits limits, ref int parsed)
    {
        var cells = new List<XlsxCell>();
        var rows = 0;
        var row = 0;
        WorkbookSheetLimitException? overLimit = null;
        while (reader.Read())
        {
            row++;
            if (overLimit is not null) continue;
            var rowCells = new List<XlsxCell>();
            for (var column = 1; column <= reader.FieldCount; column++)
            {
                var value = Text(reader.GetValue(column - 1));
                if (value is null) continue;
                if (value.Length > limits.MaxCellTextLength) throw new InvalidDataException("Cell text exceeds the configured limit.");
                rowCells.Add(new XlsxCell(row, column, Address(row, column), value, null, false));
            }

            if (rowCells.Count == 0) continue;
            if (++rows > limits.MaxRowsPerSheet) overLimit = new WorkbookSheetLimitException(name, WorkbookSheetLimit.Rows);
            else if (rowCells.Count > limits.MaxColumnsPerSheet) overLimit = new WorkbookSheetLimitException(name, WorkbookSheetLimit.Columns);
            else
            {
                parsed += rowCells.Count;
                if (parsed > limits.MaxParsedCells) throw new InvalidDataException("Workbook exceeds the parsed-cell limit.");
                cells.AddRange(rowCells);
            }
        }

        return overLimit is null ? (cells, null) : (null, overLimit);
    }

    /// <summary>The cached value as an .xlsx would store it: invariant numbers, text as written, booleans as 1/0.</summary>
    private static string? Text(object? value) => value switch
    {
        null => null,
        string text => string.IsNullOrWhiteSpace(text) ? null : text,
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        int number => number.ToString(CultureInfo.InvariantCulture),
        bool flag => flag ? "1" : "0",
        DateTime date => date.ToOADate().ToString("R", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };

    private static string Address(int row, int column)
    {
        var letters = string.Empty;
        for (var current = column; current > 0; current = (current - 1) / 26) letters = (char)('A' + (current - 1) % 26) + letters;
        return letters + row.ToString(CultureInfo.InvariantCulture);
    }
}
