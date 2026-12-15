namespace FinancialCopilot.Infrastructure.DataTools;

/// <summary>
/// The one owner of the tables the MCP host's read-only role may read (docs/sapio-data-tools-mcp.md prints the same
/// list; the integration test grants exactly these and runs every tool). Phase 1: market; phase 2: Codal / Noavaran.
/// </summary>
public static class McpReadGrants
{
    public static IReadOnlyList<string> MarketTables { get; } =
        [
        "TradingInstruments", "DailyInstrumentTrades", "OptionContracts", "PriceAdjustmentEvents", "MarketCalendarDays",
        // Phase 3: adjusted prices on request (screen_market priceBasis=adjusted, OQ-535).
        "AdjustedDailyBars", "AdjustedBarGenerations",
        // Phase 3 task 4 / F199 F1: ta.* expression fields read the technical snapshots.
        "TechnicalDailySnapshots"
    ];

    public static IReadOnlyList<string> CodalTables { get; } =
    [
        // Feature 182 shareholders (FinancialIngestionDbContext).
        "Companies", "MajorShareholderSnapshots", "MajorShareholderHoldings", "MajorShareholderSyncRuns",
        // Features 179/180 fund card and holders (FinancialProviderDbContext): read paths of the card store and holders query.
        "InvestmentFunds", "FundPortfolioReports", "FundEquityPositionSnapshots", "FundEquityPeriodActivities",
        "FundBankDepositPositions", "FundPortfolioExtractionIssues", "FundPortfolioGovernedMappings",
        // PR 2: statements (Features 144/154/161), monthly sales (076), disclosure feed (112), fund categories (187).
        "NoavaranEligibleCompanies", "FinancialStatements", "FinancialStatementLineItems", "FinancialStatementSourceItems",
        "CompanyMonthlyActivityTrendSnapshots", "MonthlyReports", "FundClassifications", "LatestMarketQuotes"
    ];

    public static IReadOnlyList<string> Tables { get; } = [.. MarketTables, .. CodalTables];

    /// <summary>The GRANT statement for a role, as the runbook shows it.</summary>
    public static string GrantSql(string role) =>
        $"GRANT SELECT ON {string.Join(", ", Tables.Select(table => $"\"{table}\""))} TO {role};";
}
