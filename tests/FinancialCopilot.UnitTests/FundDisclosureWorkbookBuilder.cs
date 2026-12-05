using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Builds a minimal .xlsx (inline strings and numbers, one sheet per entry) for the monthly disclosure reader tests
/// (BUG-099, BUG-110). A <c>null</c> cell is left out.
/// </summary>
internal static class FundDisclosureWorkbookBuilder
{
    public static byte[] Build(IReadOnlyList<(string Name, IReadOnlyList<IReadOnlyList<object?>> Rows)> sheets)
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

    private static string SheetXml((string Name, IReadOnlyList<IReadOnlyList<object?>> Rows) sheet)
    {
        var builder = new StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (var rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
        {
            var row = rowIndex + 1;
            builder.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            for (var columnIndex = 0; columnIndex < sheet.Rows[rowIndex].Count; columnIndex++)
            {
                var address = $"{Column(columnIndex)}{row}";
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

    /// <summary>0 → «A», 25 → «Z», 26 → «AA».</summary>
    public static string Column(int index) => index < 26 ? ((char)('A' + index)).ToString() : Column(index / 26 - 1) + (char)('A' + index % 26);
}
