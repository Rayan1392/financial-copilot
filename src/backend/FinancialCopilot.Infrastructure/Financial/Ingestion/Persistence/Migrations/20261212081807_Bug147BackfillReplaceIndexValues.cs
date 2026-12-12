using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Bug147BackfillReplaceIndexValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "IndexRowsReplaced",
                table: "HistoricalBackfillRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ReplaceIndexValues",
                table: "HistoricalBackfillRuns",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IndexRowsReplaced",
                table: "HistoricalBackfillRuns");

            migrationBuilder.DropColumn(
                name: "ReplaceIndexValues",
                table: "HistoricalBackfillRuns");
        }
    }
}
