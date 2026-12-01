using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature177MarketWatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TotalShares",
                table: "TradingInstruments",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TotalSharesObservedAt",
                table: "TradingInstruments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MarketWatchShadowComparisons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ComparedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ProviderDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReadKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReadDurationMs = table.Column<int>(type: "integer", nullable: false),
                    InstrumentsRead = table.Column<int>(type: "integer", nullable: false),
                    RowsSkipped = table.Column<int>(type: "integer", nullable: false),
                    Matched = table.Column<int>(type: "integer", nullable: false),
                    Equal = table.Column<int>(type: "integer", nullable: false),
                    Different = table.Column<int>(type: "integer", nullable: false),
                    MarketWatchNewer = table.Column<int>(type: "integer", nullable: false),
                    WebServiceNewer = table.Column<int>(type: "integer", nullable: false),
                    OnlyMarketWatch = table.Column<int>(type: "integer", nullable: false),
                    OnlyMarketWatchNotTraded = table.Column<int>(type: "integer", nullable: false),
                    OnlyWebService = table.Column<int>(type: "integer", nullable: false),
                    BookLevelsCompared = table.Column<int>(type: "integer", nullable: false),
                    BookLevelsDifferent = table.Column<int>(type: "integer", nullable: false),
                    BandsCompared = table.Column<int>(type: "integer", nullable: false),
                    BandsDifferent = table.Column<int>(type: "integer", nullable: false),
                    SampleDifferences = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketWatchShadowComparisons", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MarketWatchShadowComparisons_ComparedAt",
                table: "MarketWatchShadowComparisons",
                column: "ComparedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MarketWatchShadowComparisons");

            migrationBuilder.DropColumn(
                name: "TotalShares",
                table: "TradingInstruments");

            migrationBuilder.DropColumn(
                name: "TotalSharesObservedAt",
                table: "TradingInstruments");
        }
    }
}
