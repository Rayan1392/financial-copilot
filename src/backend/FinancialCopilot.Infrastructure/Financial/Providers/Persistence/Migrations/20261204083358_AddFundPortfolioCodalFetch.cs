using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFundPortfolioCodalFetch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodalSymbol",
                table: "InvestmentFunds",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FundPortfolioCodalFetchRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    FundId = table.Column<Guid>(type: "uuid", nullable: true),
                    MonthsBack = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LeaseOwner = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    LeaseExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailureMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LettersSeen = table.Column<int>(type: "integer", nullable: false),
                    AttachmentsSeen = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundPortfolioCodalFetchRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FundPortfolioCodalFetchItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    TracingNo = table.Column<long>(type: "bigint", nullable: false),
                    AttachmentId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CodalSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AttachmentDescription = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    PeriodEndJalali = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    IsCorrection = table.Column<bool>(type: "boolean", nullable: false),
                    FundId = table.Column<Guid>(type: "uuid", nullable: true),
                    FundSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsSettled = table.Column<bool>(type: "boolean", nullable: false),
                    Message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: true),
                    UnresolvedCount = table.Column<int>(type: "integer", nullable: true),
                    LetterUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundPortfolioCodalFetchItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundPortfolioCodalFetchItems_FundPortfolioCodalFetchRuns_Ru~",
                        column: x => x.RunId,
                        principalTable: "FundPortfolioCodalFetchRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioCodalFetchItems_RunId",
                table: "FundPortfolioCodalFetchItems",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioCodalFetchItems_TracingNo_AttachmentId",
                table: "FundPortfolioCodalFetchItems",
                columns: new[] { "TracingNo", "AttachmentId" },
                filter: "\"IsSettled\"");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioCodalFetchRuns_CreatedAtUtc",
                table: "FundPortfolioCodalFetchRuns",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_FundPortfolioCodalFetchRuns_Active",
                table: "FundPortfolioCodalFetchRuns",
                column: "Status",
                unique: true,
                filter: "\"Status\" IN ('Queued', 'Running')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FundPortfolioCodalFetchItems");

            migrationBuilder.DropTable(
                name: "FundPortfolioCodalFetchRuns");

            migrationBuilder.DropColumn(
                name: "CodalSymbol",
                table: "InvestmentFunds");
        }
    }
}
