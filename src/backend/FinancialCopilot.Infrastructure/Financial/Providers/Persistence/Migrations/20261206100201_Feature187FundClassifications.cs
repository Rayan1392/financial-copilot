using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature187FundClassifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FundClassifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvestmentFundId = table.Column<Guid>(type: "uuid", nullable: true),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SuggestedCategory = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Evidence = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    ReviewedByActorId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ReviewReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClassifiedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundClassifications", x => x.Id);
                    table.CheckConstraint("CK_FundClassifications_OneKey", "(\"TradingInstrumentId\" IS NULL) <> (\"InvestmentFundId\" IS NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_FundClassifications_Category",
                table: "FundClassifications",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "UX_FundClassifications_InvestmentFundId",
                table: "FundClassifications",
                column: "InvestmentFundId",
                unique: true,
                filter: "\"InvestmentFundId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_FundClassifications_TradingInstrumentId",
                table: "FundClassifications",
                column: "TradingInstrumentId",
                unique: true,
                filter: "\"TradingInstrumentId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FundClassifications");
        }
    }
}
