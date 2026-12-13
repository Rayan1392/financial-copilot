using FinancialCopilot.Application.DataTools.Codal;
using FinancialCopilot.Application.FinancialData.BalanceSheetReport;
using FinancialCopilot.Application.FinancialData.CashFlowReport;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase-2 fixes: MCP answers drop audit apparatus and keep every number they still carry.</summary>
public sealed class DataTools204CodalCompactTests
{
    [Fact]
    public void FundHolders_KeepsOnlyTheMeasureList_CutToLimit_WithHistory()
    {
        var card = Card(30);
        var compact = CodalCompact.FundHolders(card, FundHoldersMeasure.Buyers, 5);
        Assert.Equal(5, compact.Buyers.Count);
        Assert.Empty(compact.Holders);
        Assert.Empty(compact.Sellers);
        Assert.Equal(card.Buyers.Take(5).Select(fund => fund.FundId), compact.Buyers.Select(fund => fund.FundId));
        Assert.NotEmpty(compact.Buyers[0].History);
        Assert.Equal(card.Counts, compact.Counts);

        var overview = CodalCompact.FundHolders(card, FundHoldersMeasure.Overview, 3);
        Assert.All(new[] { overview.Holders, overview.Entries, overview.Exits, overview.Buyers, overview.Sellers },
            list => Assert.Equal(3, list.Count));
        Assert.Empty(overview.Holders[0].History);

        Assert.Equal(5, CodalCompact.FundHolders(card, FundHoldersMeasure.TopHolders, 5).Holders.Count);
    }

    [Fact]
    public void Income_DropsSourceIds_AndKeepsValues()
    {
        var cell = new QuarterlyFinancialCell(1_675_255_385m, default, null, "million_rial", false,
            [Guid.NewGuid()], [Guid.NewGuid()], "CumulativeFlow", [2m, 1m]);
        var row = new QuarterlyFinancialRow("source_15", 1, "فروش", 15, null, default, "million_rial",
            new Dictionary<string, QuarterlyFinancialCell> { ["1405 Q2"] = cell });
        var result = new QuarterlyFinancialReportTableResult("فولاد", null, "436", "p", "IncomeStatement", false, 4, [], [row], [],
            null, "Available", null, DateTimeOffset.UnixEpoch, SelectedReports: []);

        var compact = CodalCompact.Income(result);
        var kept = compact.Rows[0].Cells["1405 Q2"];
        Assert.Equal(1_675_255_385m, kept.Value);
        Assert.Empty(kept.SourceReportIds);
        Assert.Empty(kept.OperandValues);
        Assert.Null(compact.SelectedReports);
    }

    [Fact]
    public void Balance_KeepsAnchorAndSelectedBaselineOnly()
    {
        var snapshots = new Dictionary<string, BalanceSheetSnapshot> { ["a"] = null!, ["b"] = null!, ["c"] = null! };
        var comparison = new BalanceSheetComparison("fiscal_year_end",
        [
            Candidate("fiscal_year_end", "b"),
            Candidate("previous_fiscal_quarter_end", "c")
        ]);
        var result = new BalanceSheetReportResult("154.3", "available", null, null, null, null, null, null, false, null, "t",
            new BalanceSheetCompany("شپنا", null, "p", null), null, snapshots, "a", "default", comparison, null!, DateTimeOffset.UnixEpoch);

        var compact = CodalCompact.Balance(result);
        Assert.Equal(["a", "b"], compact.Snapshots.Keys.Order());
        Assert.Single(compact.Comparison!.Candidates);
    }

    [Fact]
    public void CashFlow_DropsKpiComponentsAndDetailCoverage()
    {
        var kpi = new CashFlowReportKpi("ocf", "OCF", "c1", 10m, "million_rial", "ok", null, "a+b",
            [new CashFlowMetricComponent("line", 1, 10m, "ok")]);
        var verification = new CashFlowReportVerification("reconciled", [], DetailCoverage: [null!]);
        var result = new CashFlowReportResult("161.2", DateTimeOffset.UnixEpoch, "available", null, null, [], false, null,
            new CashFlowReportCompany("فولاد", null, "p", null), new CashFlowReportRequest("فولاد"),
            new Dictionary<Guid, CashFlowReportStatement>(), null, [], [], null, [kpi], null, verification, [], [], null);

        var compact = CodalCompact.CashFlow(result);
        Assert.Equal(10m, compact.Kpis[0].Value);
        Assert.Empty(compact.Kpis[0].Components);
        Assert.Null(compact.Verification.DetailCoverage);
        Assert.Equal("reconciled", compact.Verification.Status);
    }

    private static BalanceSheetBaselineCandidate Candidate(string kind, string statementId)
    {
        var parameters = typeof(BalanceSheetBaselineCandidate).GetConstructors()[0].GetParameters();
        var values = parameters.Select(parameter => parameter.Name switch
        {
            "Kind" => kind,
            "StatementId" => statementId,
            "Label" or "State" or "Source" => "x",
            _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null
        }).ToArray();
        return (BalanceSheetBaselineCandidate)typeof(BalanceSheetBaselineCandidate).GetConstructors()[0].Invoke(values);
    }

    private static FundHoldersCard Card(int perList)
    {
        List<FundHoldersFund> List() => Enumerable.Range(0, perList).Select(i => new FundHoldersFund(Guid.NewGuid(), $"صندوق {i}", null,
            null, new DateOnly(2026, 11, 21), "1405/08/30", true, 100, 0.01m, 1000, "Increase", null, null, null, 10, 0,
            [new FundHoldersFundMonth(new DateOnly(2026, 11, 21), "1405/08/30", 90, 100, 0.01m, 1000, 10, 0, "Increase")])).ToList();
        return new FundHoldersCard("شپنا", "پالایش نفت اصفهان", "buyers", "weight", [], 3, false, 10, 10, 0,
            new FundHoldersTiles(1, 1, 0, 0, 0), [], new FundHoldersListCounts(perList, perList, perList, perList, perList),
            List(), List(), List(), List(), List());
    }
}
