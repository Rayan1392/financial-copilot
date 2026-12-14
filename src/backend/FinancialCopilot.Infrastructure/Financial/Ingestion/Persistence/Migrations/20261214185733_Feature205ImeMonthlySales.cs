using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature205ImeMonthlySales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ImeCompanyMonthlySales",
                columns: table => new
                {
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    YearMonth = table.Column<int>(type: "integer", nullable: false),
                    SalesGroup = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ValueThousandRial = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                    MatchingValueThousandRial = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                    Unit = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AveragePriceThousandRial = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    TradingDays = table.Column<int>(type: "integer", nullable: false),
                    Trades = table.Column<int>(type: "integer", nullable: false),
                    OfferedQuantity = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: false),
                    FirstTradeDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LastTradeDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ComputedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeCompanyMonthlySales", x => new { x.CompanyId, x.YearMonth, x.SalesGroup });
                    table.ForeignKey(
                        name: "FK_ImeCompanyMonthlySales_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ImeCompanyMonthlySales_YearMonth",
                table: "ImeCompanyMonthlySales",
                column: "YearMonth");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImeCompanyMonthlySales");
        }
    }
}
