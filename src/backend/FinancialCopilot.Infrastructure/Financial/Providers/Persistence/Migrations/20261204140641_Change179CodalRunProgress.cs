using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Change179CodalRunProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CurrentCodalSymbol",
                table: "FundPortfolioCodalFetchRuns",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CurrentPeriodEndJalali",
                table: "FundPortfolioCodalFetchRuns",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SymbolsDone",
                table: "FundPortfolioCodalFetchRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SymbolsTotal",
                table: "FundPortfolioCodalFetchRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentCodalSymbol",
                table: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "CurrentPeriodEndJalali",
                table: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "SymbolsDone",
                table: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "SymbolsTotal",
                table: "FundPortfolioCodalFetchRuns");
        }
    }
}
