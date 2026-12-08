using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

/// <summary>
/// BUG-127: sheet names and text cells of a downloaded workbook (.xlsx shared strings or .xls cells, through the same
/// <see cref="IWorkbookSheets"/> reader as the import), so the Codal fetch can find a sub-fund's symbol inside the file.
/// Bounded by the monthly reader's limits; a sheet over a limit is skipped; an unreadable file gives nothing.
/// </summary>
public sealed class WorkbookTextReader : IFundWorkbookTextReader
{
    private static readonly FundPortfolioWorkbookLimits Limits = new(
        MaxFileBytes: FundMonthlyDisclosureProfile.MaxFileBytes,
        MaxUncompressedBytes: 100 * 1024 * 1024,
        MaxSheets: 60,
        MaxRowsPerSheet: 2_000,
        MaxColumnsPerSheet: 200,
        MaxCellTextLength: 4_000,
        MaxParsedCells: 400_000);

    public IReadOnlyList<string> ReadTexts(byte[] content, int maxTexts)
    {
        var texts = new List<string>();
        if (content.Length == 0 || content.Length > Limits.MaxFileBytes || maxTexts <= 0) return texts;
        try
        {
            using var workbook = WorkbookFiles.Open(content, Limits);
            texts.AddRange(workbook.Sheets.Select(sheet => sheet.Name).Where(name => !string.IsNullOrWhiteSpace(name)));
            foreach (var sheet in workbook.Sheets)
            {
                IReadOnlyList<XlsxCell> cells;
                try
                {
                    cells = workbook.ReadCells(sheet.Index);
                }
                catch (WorkbookSheetLimitException)
                {
                    continue;
                }

                foreach (var cell in cells)
                {
                    if (texts.Count >= maxTexts) return texts;
                    if (string.IsNullOrWhiteSpace(cell.Value) || !cell.Value.Any(char.IsLetter)) continue;
                    texts.Add(cell.Value);
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Not a readable workbook: the import refuses it with its own reason.
        }

        return texts;
    }
}
