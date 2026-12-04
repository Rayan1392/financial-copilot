using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Change179CodalSkipStored : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PagesRead",
                table: "FundPortfolioCodalFetchRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StopPointCoversFromMonth",
                table: "FundPortfolioCodalFetchRuns",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StopPointPublishedKey",
                table: "FundPortfolioCodalFetchRuns",
                type: "character varying(19)",
                maxLength: 19,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PagesRead",
                table: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "StopPointCoversFromMonth",
                table: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "StopPointPublishedKey",
                table: "FundPortfolioCodalFetchRuns");
        }
    }
}
