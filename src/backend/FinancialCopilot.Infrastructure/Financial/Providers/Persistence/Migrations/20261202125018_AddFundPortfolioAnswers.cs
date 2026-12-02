using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFundPortfolioAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AliasesJson",
                table: "InvestmentFunds",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "OfficialName",
                table: "InvestmentFunds",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TradingInstrumentId",
                table: "InvestmentFunds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportedByActorId",
                table: "FundPortfolioReports",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "FundPortfolioReports",
                type: "boolean",
                nullable: false,
                defaultValue: true); // existing reports stay active; hand-set (the model has no default, see FundPortfolioReportRowConfiguration)

            migrationBuilder.AddColumn<decimal>(
                name: "TotalAssetsAmount",
                table: "FundPortfolioReports",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TotalAssetsSource",
                table: "FundPortfolioReports",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FundPortfolioWorkbookFiles",
                columns: table => new
                {
                    FileSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ContentType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    OriginalFileName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundPortfolioWorkbookFiles", x => x.FileSha256);
                });

            migrationBuilder.CreateTable(
                name: "FundPortfolioImportPreviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OriginalFileName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ActorId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ParserProfileVersion = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ConfirmedReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConfirmedOutcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundPortfolioImportPreviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundPortfolioImportPreviews_FundPortfolioWorkbookFiles_File~",
                        column: x => x.FileSha256,
                        principalTable: "FundPortfolioWorkbookFiles",
                        principalColumn: "FileSha256",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_InvestmentFunds_FundSymbol",
                table: "InvestmentFunds",
                column: "FundSymbol",
                unique: true,
                filter: "\"FundSymbol\" IS NOT NULL AND \"ProviderName\" = 'MonthlyDisclosure'");

            migrationBuilder.CreateIndex(
                name: "UX_FundPortfolioReports_ActiveMonth",
                table: "FundPortfolioReports",
                columns: new[] { "FundId", "PeriodEndDate" },
                unique: true,
                filter: "\"IsActive\" AND \"PeriodEndDate\" IS NOT NULL AND \"ProviderName\" = 'MonthlyDisclosure'");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioImportPreviews_ExpiresAtUtc",
                table: "FundPortfolioImportPreviews",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioImportPreviews_FileSha256",
                table: "FundPortfolioImportPreviews",
                column: "FileSha256");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FundPortfolioImportPreviews");

            migrationBuilder.DropTable(
                name: "FundPortfolioWorkbookFiles");

            migrationBuilder.DropIndex(
                name: "UX_InvestmentFunds_FundSymbol",
                table: "InvestmentFunds");

            migrationBuilder.DropIndex(
                name: "UX_FundPortfolioReports_ActiveMonth",
                table: "FundPortfolioReports");

            migrationBuilder.DropColumn(
                name: "AliasesJson",
                table: "InvestmentFunds");

            migrationBuilder.DropColumn(
                name: "OfficialName",
                table: "InvestmentFunds");

            migrationBuilder.DropColumn(
                name: "TradingInstrumentId",
                table: "InvestmentFunds");

            migrationBuilder.DropColumn(
                name: "ImportedByActorId",
                table: "FundPortfolioReports");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "FundPortfolioReports");

            migrationBuilder.DropColumn(
                name: "TotalAssetsAmount",
                table: "FundPortfolioReports");

            migrationBuilder.DropColumn(
                name: "TotalAssetsSource",
                table: "FundPortfolioReports");
        }
    }
}
