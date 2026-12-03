using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFundHoldersIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FundEquityPositionSnapshots_TradingInstrumentId",
                table: "FundEquityPositionSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_FundEquityPeriodActivities_TradingInstrumentId",
                table: "FundEquityPeriodActivities");

            migrationBuilder.CreateIndex(
                name: "IX_FundEquityPositionSnapshots_TradingInstrumentId_PeriodEndDa~",
                table: "FundEquityPositionSnapshots",
                columns: new[] { "TradingInstrumentId", "PeriodEndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FundEquityPeriodActivities_TradingInstrumentId_PeriodEndDate",
                table: "FundEquityPeriodActivities",
                columns: new[] { "TradingInstrumentId", "PeriodEndDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FundEquityPositionSnapshots_TradingInstrumentId_PeriodEndDa~",
                table: "FundEquityPositionSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_FundEquityPeriodActivities_TradingInstrumentId_PeriodEndDate",
                table: "FundEquityPeriodActivities");

            migrationBuilder.CreateIndex(
                name: "IX_FundEquityPositionSnapshots_TradingInstrumentId",
                table: "FundEquityPositionSnapshots",
                column: "TradingInstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_FundEquityPeriodActivities_TradingInstrumentId",
                table: "FundEquityPeriodActivities",
                column: "TradingInstrumentId");
        }
    }
}
