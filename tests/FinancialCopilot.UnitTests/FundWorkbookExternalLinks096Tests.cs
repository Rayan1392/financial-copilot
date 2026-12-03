using System.IO.Compression;
using System.Text;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-096: workbooks with external links are read from their cached values; macros, embedded objects and ActiveX are still rejected.</summary>
public sealed class FundWorkbookExternalLinks096Tests
{
    private const string ExternalFormula = "'[1]Sheet1'!A1";

    private const string ExternalLinkPart =
        "<externalLink xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
        + "<externalBook xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:id=\"rId1\">"
        + "<sheetNames><sheetName val=\"Sheet1\"/></sheetNames></externalBook></externalLink>";

    private const string ExternalLinkRels =
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/externalLinkPath\""
        + " Target=\"file:///C:/other.xlsx\" TargetMode=\"External\"/></Relationships>";

    [Fact]
    public void ExternalLinks_AreNotRejectedAndTheWorkbookReadsAsBefore()
    {
        var original = Read(Ahrom());
        var linked = Read(Ahrom(WithExternalLinks()));

        Assert.False(linked.IsBlocked, string.Join(" | ", linked.Issues.Select(issue => issue.Code + ":" + issue.Message)));
        Assert.Equal(original.Lines, linked.Lines);
        Assert.Equal(original.PeriodEndJalali, linked.PeriodEndJalali);
        Assert.Equal(original.TotalAssets, linked.TotalAssets);
        var issue = Assert.Single(linked.Issues, issue => issue.Code == FundDisclosureIssueCodes.ExternalLinksIgnored);
        Assert.Equal(FundDisclosureIssueSeverity.Info, issue.Severity);
        Assert.Equal(FundDisclosureIssueCodes.ExternalLinksIgnoredMessage, issue.Message);
        Assert.DoesNotContain(original.Issues, issue => issue.Code == FundDisclosureIssueCodes.ExternalLinksIgnored);
    }

    [Fact]
    public void CellsWithExternalFormulas_KeepTheirCachedValues()
    {
        // Row 10 of «سهام» is البرزدارو: T10 is its ending quantity, Z10 its ending value.
        var changes = WithExternalLinks();
        changes["xl/worksheets/sheet2.xml"] = sheet => sheet
            .Replace("<c r=\"T10\" s=\"9\"><v>210000000</v></c>", $"<c r=\"T10\" s=\"9\"><f>{ExternalFormula}</f><v>210000000</v></c>")
            .Replace("<c r=\"Z10\" s=\"9\"><v>4202958039000</v></c>", $"<c r=\"Z10\" s=\"9\"><f>{ExternalFormula}</f><v>4202958039000</v></c>");

        var original = Read(Ahrom());
        var linked = Read(Ahrom(changes));

        Assert.Equal(original.Lines, linked.Lines);
        var alborz = Assert.Single(linked.Lines, line => line.SourceRow == 10 && line.SheetName == "سهام");
        Assert.Equal(210000000m, alborz.EndingQuantity);
        Assert.Equal(4202958039000m, alborz.EndingValue);
    }

    [Fact]
    public void StandaloneWorkbook_ExternalFormulaCellReturnsItsCachedValue()
    {
        using var package = XlsxWorkbookPackage.Open(TinyLinkedWorkbook(), new FundPortfolioWorkbookLimits());

        Assert.True(package.ExternalLinksIgnored);
        var cell = Assert.Single(package.ReadCells(0));
        Assert.Equal("A1", cell.Address);
        Assert.Equal("123.5", cell.Value);
        Assert.Equal(ExternalFormula, cell.Formula);
        Assert.False(cell.IsError);
    }

    [Theory]
    [InlineData("xl/vbaProject.bin")]
    [InlineData("xl/embeddings/oleObject1.bin")]
    [InlineData("xl/activeX/activeX1.xml")]
    public void MacrosEmbeddedObjectsAndActiveX_AreStillRejected(string part)
    {
        var workbook = Ahrom(added: new Dictionary<string, string> { [part] = "<x/>" });

        Assert.Throws<InvalidDataException>(() => Read(workbook));
    }

    [Fact]
    public void MacroEnabledContentType_IsRejected()
    {
        var workbook = Ahrom(new Dictionary<string, Func<string, string>>
        {
            ["[Content_Types].xml"] = types => types.Replace("spreadsheetml.sheet.main+xml", "ms-excel.sheet.macroEnabled.main+xml"),
        });

        Assert.Throws<InvalidDataException>(() => Read(workbook));
    }

    [Fact]
    public void ImportChecks_ShowTheExternalLinksNoteOnlyWhenTheFileHasLinks()
    {
        var linked = Read(Ahrom(WithExternalLinks()));
        var plain = Read(Ahrom());

        var note = Assert.Single(FundImportSummary.Checks(linked, linked.Issues, previousMonthOnFile: false), check => check.Code == "EXTERNAL_LINKS");
        Assert.Equal("info", note.Status);
        Assert.Equal(FundDisclosureIssueCodes.ExternalLinksIgnoredMessage, note.Message);
        Assert.DoesNotContain(FundImportSummary.Checks(plain, plain.Issues, previousMonthOnFile: false), check => check.Code == "EXTERNAL_LINKS");
    }

    [Fact]
    public void HasExternalLinks_IsTrueOnlyForAPackageWithExternalLinkParts()
    {
        using var linked = new ZipArchive(new MemoryStream(Ahrom(WithExternalLinks())), ZipArchiveMode.Read);
        using var plain = new ZipArchive(new MemoryStream(Ahrom()), ZipArchiveMode.Read);

        Assert.True(XlsxWorkbookPackage.HasExternalLinks(linked));
        Assert.False(XlsxWorkbookPackage.HasExternalLinks(plain));
    }

    private static FundMonthlyDisclosure Read(byte[] workbook) => new MonthlyDisclosureWorkbookReader().Read(workbook, "ahrom.xlsx");

    /// <summary>The package parts Excel writes for one link to <c>C:\other.xlsx</c>, plus a defined name that uses it.</summary>
    private static Dictionary<string, Func<string, string>> WithExternalLinks() => new()
    {
        ["[Content_Types].xml"] = types => types.Replace("</Types>",
            "<Override PartName=\"/xl/externalLinks/externalLink1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml\"/></Types>"),
        ["xl/_rels/workbook.xml.rels"] = rels => rels.Replace("</Relationships>",
            "<Relationship Id=\"rId99\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/externalLink\" Target=\"externalLinks/externalLink1.xml\"/></Relationships>"),
        ["xl/workbook.xml"] = workbook => workbook
            .Replace("</sheets>", "</sheets><externalReferences><externalReference r:id=\"rId99\"/></externalReferences>")
            .Replace("</definedNames>", "<definedName name=\"ext\">[1]Sheet1!$A$1</definedName></definedNames>"),
        ["xl/externalLinks/externalLink1.xml"] = _ => ExternalLinkPart,
        ["xl/externalLinks/_rels/externalLink1.xml.rels"] = _ => ExternalLinkRels,
    };

    /// <summary>
    /// The Ahrom fixture copied entry by entry. <paramref name="changes"/> rewrites an existing text part (or adds it when absent);
    /// <paramref name="added"/> adds parts as they are.
    /// </summary>
    private static byte[] Ahrom(IReadOnlyDictionary<string, Func<string, string>>? changes = null, IReadOnlyDictionary<string, string>? added = null)
    {
        changes ??= new Dictionary<string, Func<string, string>>();
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx"));
        using var output = new MemoryStream();
        using (var from = new ZipArchive(new MemoryStream(source), ZipArchiveMode.Read))
        using (var to = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in from.Entries)
            {
                using var input = entry.Open();
                using var target = to.CreateEntry(entry.FullName).Open();
                if (!changes.TryGetValue(entry.FullName, out var change))
                {
                    input.CopyTo(target);
                    continue;
                }

                using var reader = new StreamReader(input, Encoding.UTF8);
                var content = reader.ReadToEnd();
                var changed = change(content);
                Assert.NotEqual(content, changed);
                using var writer = new StreamWriter(target, new UTF8Encoding(false));
                writer.Write(changed);
            }

            var existing = from.Entries.Select(entry => entry.FullName).ToHashSet();
            foreach (var (name, change) in changes.Where(pair => !existing.Contains(pair.Key)))
                Write(to, name, change(string.Empty));
            foreach (var (name, content) in added ?? new Dictionary<string, string>())
                Write(to, name, content);
        }

        return output.ToArray();
    }

    /// <summary>The smallest workbook with one external link: sheet cell A1 is <c>='[1]Sheet1'!A1</c> with cached value 123.5.</summary>
    private static byte[] TinyLinkedWorkbook()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                + "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"
                + "<Override PartName=\"/xl/externalLinks/externalLink1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml\"/>"
                + "</Types>");
            Write(zip, "xl/workbook.xml",
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
                + "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets>"
                + "<externalReferences><externalReference r:id=\"rId2\"/></externalReferences></workbook>");
            Write(zip, "xl/_rels/workbook.xml.rels",
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>"
                + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/externalLink\" Target=\"externalLinks/externalLink1.xml\"/>"
                + "</Relationships>");
            Write(zip, "xl/worksheets/sheet1.xml",
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
                + $"<row r=\"1\"><c r=\"A1\"><f>{ExternalFormula}</f><v>123.5</v></c></row></sheetData></worksheet>");
            Write(zip, "xl/externalLinks/externalLink1.xml", ExternalLinkPart);
            Write(zip, "xl/externalLinks/_rels/externalLink1.xml.rels", ExternalLinkRels);
        }

        return output.ToArray();
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
