using System.IO.Compression;
using System.Xml.Linq;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio;

/// <summary>One cell as stored: its cached value (never recalculated), the formula text of a master cell, and the type flag.</summary>
internal sealed record XlsxCell(int Row, int Column, string Address, string? Value, string? Formula, bool IsError);

/// <summary>
/// Safe read-only access to an .xlsx package: size and expansion limits, no macros, embedded objects or ActiveX,
/// cached values only. Shared by the v1 workbook parser and the Feature 179 monthly disclosure reader.
/// External links (formulas such as <c>'[1]Sheet1'!A1</c>, parts under <c>xl/externalLinks/</c>) are accepted and ignored:
/// only the cached cell values are read and the link parts are never opened (BUG-096).
/// </summary>
internal sealed class XlsxWorkbookPackage : IWorkbookSheets
{
    private readonly ZipArchive archive;
    private readonly IReadOnlyList<string> sharedStrings;
    private readonly FundPortfolioWorkbookLimits limits;
    private int parsedCells;

    private XlsxWorkbookPackage(ZipArchive archive, FundPortfolioWorkbookLimits limits)
    {
        this.archive = archive;
        this.limits = limits;
        sharedStrings = ReadSharedStrings(archive);
        Sheets = ReadSheets(archive);
        if (Sheets.Count > limits.MaxSheets) throw new InvalidDataException("Workbook exceeds the sheet limit.");
        HiddenSheets = ReadHiddenSheets(archive);
    }

    public IReadOnlyList<(string Name, string Path, int Index)> Sheets { get; }

    /// <summary>BUG-116: indexes of sheets marked <c>state="hidden"</c> or <c>"veryHidden"</c> in the workbook.</summary>
    public IReadOnlySet<int> HiddenSheets { get; }

    IReadOnlyList<WorkbookSheetInfo> IWorkbookSheets.Sheets =>
        Sheets.Select(sheet => new WorkbookSheetInfo(sheet.Index, sheet.Name, HiddenSheets.Contains(sheet.Index))).ToArray();

    /// <summary>The workbook has external links, which are not read.</summary>
    public bool ExternalLinksIgnored => HasExternalLinks(archive);

    public static XlsxWorkbookPackage Open(byte[] content, FundPortfolioWorkbookLimits limits)
    {
        if (content.LongLength > limits.MaxFileBytes) throw new InvalidDataException("Workbook exceeds the configured size limit.");
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read, leaveOpen: false);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("The file is not a readable .xlsx workbook.");
        }

        try
        {
            GuardArchive(archive, content.LongLength, limits);
            return new XlsxWorkbookPackage(archive, limits);
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    public static void GuardArchive(ZipArchive archive, long compressedLength, FundPortfolioWorkbookLimits limits)
    {
        var uncompressed = archive.Entries.Sum(entry => entry.Length);
        if (uncompressed > limits.MaxUncompressedBytes || (compressedLength > 0 && uncompressed / (double)compressedLength > 100))
            throw new InvalidDataException("Workbook compression or expanded size exceeds the configured limit.");
        if (archive.Entries.Any(entry => entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
            || entry.FullName.Contains("embeddings/", StringComparison.OrdinalIgnoreCase)
            || entry.FullName.Contains("activeX/", StringComparison.OrdinalIgnoreCase))
            || IsMacroEnabled(archive))
            throw new InvalidDataException("Macros, embedded objects and ActiveX controls are not accepted.");
    }

    /// <summary>True when the workbook links to other workbooks; the links are ignored, cached values are read (BUG-096).</summary>
    public static bool HasExternalLinks(ZipArchive archive) =>
        archive.Entries.Any(entry => entry.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase));

    /// <summary>An .xlsm package declares a macro-enabled content type even when its macro part has another name.</summary>
    private static bool IsMacroEnabled(ZipArchive archive)
    {
        var entry = archive.GetEntry("[Content_Types].xml");
        if (entry is null) return false;
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd().Contains("macroEnabled", StringComparison.OrdinalIgnoreCase);
    }

    public IReadOnlyList<XlsxCell> ReadCells(int sheetIndex)
    {
        var sheet = Sheets[sheetIndex];
        var entry = archive.GetEntry(sheet.Path) ?? throw new InvalidDataException($"Sheet '{sheet.Name}' is missing.");
        using var stream = entry.Open();
        var document = XDocument.Load(stream);
        // BUG-116: only real cells (a value or a formula) count against the limits; a sheet formatted down to row 1,048,576 or
        // across to column XEO (Sadaf, Jahesh) is not refused for its empty, styled cells.
        var rows = document.Descendants(SpreadsheetNamespace + "row")
            .Select(row => row.Elements(SpreadsheetNamespace + "c").Where(HasContent).ToArray())
            .Where(cells => cells.Length > 0)
            .ToArray();
        if (rows.Length > limits.MaxRowsPerSheet) throw new WorkbookSheetLimitException(sheet.Name, WorkbookSheetLimit.Rows);
        var cells = new List<XlsxCell>();
        foreach (var rowCells in rows)
        {
            if (rowCells.Length > limits.MaxColumnsPerSheet) throw new WorkbookSheetLimitException(sheet.Name, WorkbookSheetLimit.Columns);
            foreach (var cell in rowCells)
            {
                if (++parsedCells > limits.MaxParsedCells) throw new InvalidDataException("Workbook exceeds the parsed-cell limit.");
                var address = (string?)cell.Attribute("r") ?? string.Empty;
                var (rowNumber, column) = Position(address);
                if (rowNumber == int.MaxValue) continue;
                var value = ReadCellValue(cell, sharedStrings);
                if (value?.Length > limits.MaxCellTextLength) throw new InvalidDataException("Cell text exceeds the configured limit.");
                var formula = cell.Element(SpreadsheetNamespace + "f")?.Value;
                cells.Add(new XlsxCell(rowNumber, column, address, value, string.IsNullOrWhiteSpace(formula) ? null : formula,
                    cell.Attribute("t")?.Value == "e"));
            }
        }

        return cells;
    }

    public void Dispose() => archive.Dispose();

    private static bool HasContent(XElement cell) =>
        cell.Element(SpreadsheetNamespace + "v") is not null || cell.Element(SpreadsheetNamespace + "f") is not null ||
        cell.Element(SpreadsheetNamespace + "is") is not null;

    private static HashSet<int> ReadHiddenSheets(ZipArchive archive)
    {
        using var workbook = (archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("Workbook metadata is missing.")).Open();
        return XDocument.Load(workbook).Descendants(SpreadsheetNamespace + "sheet")
            .Select((sheet, index) => (State: (string?)sheet.Attribute("state"), Index: index))
            .Where(sheet => sheet.State is "hidden" or "veryHidden")
            .Select(sheet => sheet.Index)
            .ToHashSet();
    }

    public static string? ReadCellValue(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        var value = cell.Element(SpreadsheetNamespace + "v")?.Value;
        if (cell.Attribute("t")?.Value == "s" && int.TryParse(value, out var index) && index >= 0 && index < sharedStrings.Count) return sharedStrings[index];
        if (cell.Attribute("t")?.Value == "inlineStr") return cell.Element(SpreadsheetNamespace + "is")?.Value;
        return value;
    }

    public static List<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return [];
        using var stream = entry.Open();
        var document = XDocument.Load(stream);
        return document.Descendants(SpreadsheetNamespace + "si")
            .Select(item => string.Concat(item.Descendants(SpreadsheetNamespace + "t").Select(text => text.Value)))
            .ToList();
    }

    public static List<(string Name, string Path, int Index)> ReadSheets(ZipArchive archive)
    {
        using var workbook = (archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("Workbook metadata is missing.")).Open();
        var document = XDocument.Load(workbook);
        using var relationships = (archive.GetEntry("xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException("Workbook relationships are missing.")).Open();
        var relDocument = XDocument.Load(relationships);
        var rels = relDocument.Descendants(PackageRelationshipNamespace + "Relationship")
            .ToDictionary(x => (string)x.Attribute("Id")!, x => "xl/" + ((string)x.Attribute("Target")!).TrimStart('/').Replace("xl/", string.Empty, StringComparison.Ordinal));
        return document.Descendants(SpreadsheetNamespace + "sheet")
            .Select((sheet, index) => ((string)sheet.Attribute("name")!, rels[(string)sheet.Attribute(RelationshipNamespace + "id")!], index))
            .ToList();
    }

    public static (int Row, int Column) Position(string address)
    {
        var column = 0;
        var i = 0;
        for (; i < address.Length && char.IsAsciiLetter(address[i]); i++) column = column * 26 + char.ToUpperInvariant(address[i]) - 'A' + 1;
        return i == 0 || i == address.Length || !int.TryParse(address.AsSpan(i), out var row) ? (int.MaxValue, int.MaxValue) : (row, column);
    }

    public static readonly XNamespace SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    public static readonly XNamespace RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static readonly XNamespace PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
}
