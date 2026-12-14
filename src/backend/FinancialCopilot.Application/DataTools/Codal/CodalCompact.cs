using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Application.DataTools.Codal;

/// <summary>
/// The chat cards carry what the web card draws and audits (source ids, every candidate snapshot, check details). An
/// MCP client reads the whole answer as text, so the tools send the same numbers without that apparatus. Values are
/// never recomputed here: rows are only dropped or trimmed, so every number left equals the chat's (AC-2).
/// </summary>
public static class CodalCompact
{
    public const int DefaultFundLimit = 20;
    public const int MaxFundLimit = 100;

    /// <summary>
    /// Only the list the measure asks for, cut to <paramref name="limit"/>; overview keeps all five lists without the
    /// per-month history (the totals and the latest month stay on each row).
    /// </summary>
    public static FundHoldersCard FundHolders(FundHoldersCard card, FundHoldersMeasure measure, int limit)
    {
        IReadOnlyList<FundHoldersFund> Keep(IReadOnlyList<FundHoldersFund> list, params FundHoldersMeasure[] measures) =>
            measure == FundHoldersMeasure.Overview || measures.Contains(measure)
                ? list.Take(limit).Select(fund => measure == FundHoldersMeasure.Overview ? fund with { History = [] } : fund).ToList()
                : [];

        return card with
        {
            Holders = Keep(card.Holders, FundHoldersMeasure.Holders, FundHoldersMeasure.TopHolders),
            Entries = Keep(card.Entries, FundHoldersMeasure.Entries),
            Exits = Keep(card.Exits, FundHoldersMeasure.Exits),
            Buyers = Keep(card.Buyers, FundHoldersMeasure.Buyers),
            Sellers = Keep(card.Sellers, FundHoldersMeasure.Sellers)
        };
    }

    /// <summary>Cell values, states and units; no source report / line ids, operands or selected-report audit list.</summary>
    public static QuarterlyFinancialReportTableResult Income(QuarterlyFinancialReportTableResult result) =>
        result with
        {
            Rows = result.Rows.Select(row => row with
            {
                Cells = row.Cells.ToDictionary(cell => cell.Key, cell => cell.Value with
                {
                    SourceReportIds = [],
                    SourceLineItemIds = [],
                    OperandValues = []
                })
            }).ToList(),
            SelectedReports = null
        };

    /// <summary>The anchor snapshot and the selected comparison baseline only (the card keeps every candidate).</summary>
    public static BalanceSheetReportResult Balance(BalanceSheetReportResult result)
    {
        var selected = result.Comparison?.Candidates
            .Where(candidate => candidate.Kind == result.Comparison.SelectedBaselineKind).ToList();
        var keep = new HashSet<string>(StringComparer.Ordinal);
        if (result.AnchorStatementId is { } anchor) keep.Add(anchor);
        foreach (var candidate in selected ?? [])
            if (candidate.StatementId is { } id) keep.Add(id);
        return result with
        {
            Snapshots = keep.Count == 0
                ? result.Snapshots
                : result.Snapshots.Where(pair => keep.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value),
            Comparison = result.Comparison is null ? null : result.Comparison with { Candidates = selected! }
        };
    }

    /// <summary>KPI values without their formula components; verification status and checks without detail coverage.</summary>
    public static CashFlowReportResult CashFlow(CashFlowReportResult result) =>
        result with
        {
            Kpis = result.Kpis.Select(kpi => kpi with { Components = [] }).ToList(),
            Verification = result.Verification is { } verification ? verification with { DetailCoverage = null } : result.Verification
        };
}
