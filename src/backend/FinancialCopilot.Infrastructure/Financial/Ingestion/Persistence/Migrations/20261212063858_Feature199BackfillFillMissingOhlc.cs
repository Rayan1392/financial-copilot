using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature199BackfillFillMissingOhlc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FillMissingOhlc",
                table: "HistoricalBackfillRuns",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TradeRowsOhlcFilled",
                table: "HistoricalBackfillRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FillMissingOhlc",
                table: "HistoricalBackfillRuns");

            migrationBuilder.DropColumn(
                name: "TradeRowsOhlcFilled",
                table: "HistoricalBackfillRuns");
        }
    }
}
