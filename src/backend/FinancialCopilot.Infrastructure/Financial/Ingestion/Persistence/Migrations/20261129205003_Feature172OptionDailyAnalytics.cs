using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature172OptionDailyAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OptionDailyAnalytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnderlyingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Side = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    StrikePrice = table.Column<decimal>(type: "numeric", nullable: false),
                    ContractSize = table.Column<int>(type: "integer", nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UnderlyingPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    PriceBasisKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Price = table.Column<decimal>(type: "numeric", nullable: true),
                    Bid = table.Column<decimal>(type: "numeric", nullable: true),
                    Ask = table.Column<decimal>(type: "numeric", nullable: true),
                    RelativeSpread = table.Column<decimal>(type: "numeric", nullable: true),
                    BidDepth = table.Column<long>(type: "bigint", nullable: true),
                    AskDepth = table.Column<long>(type: "bigint", nullable: true),
                    OpenInterest = table.Column<long>(type: "bigint", nullable: true),
                    Volume = table.Column<decimal>(type: "numeric", nullable: true),
                    TradeValue = table.Column<decimal>(type: "numeric", nullable: true),
                    TheoreticalValue = table.Column<decimal>(type: "numeric", nullable: true),
                    TheoreticalMissing = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DifferenceFromMarket = table.Column<decimal>(type: "numeric", nullable: true),
                    ImpliedVolatility = table.Column<decimal>(type: "numeric", nullable: true),
                    ImpliedVolatilityMissing = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    ImpliedVolatilityBid = table.Column<decimal>(type: "numeric", nullable: true),
                    ImpliedVolatilityAsk = table.Column<decimal>(type: "numeric", nullable: true),
                    HistoricalVolatility30 = table.Column<decimal>(type: "numeric", nullable: true),
                    HistoricalVolatility60 = table.Column<decimal>(type: "numeric", nullable: true),
                    HistoricalVolatility90 = table.Column<decimal>(type: "numeric", nullable: true),
                    Delta = table.Column<decimal>(type: "numeric", nullable: true),
                    Gamma = table.Column<decimal>(type: "numeric", nullable: true),
                    ThetaPerDay = table.Column<decimal>(type: "numeric", nullable: true),
                    VegaPerPoint = table.Column<decimal>(type: "numeric", nullable: true),
                    RhoPerPoint = table.Column<decimal>(type: "numeric", nullable: true),
                    GreeksMissing = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EffectiveLeverage = table.Column<decimal>(type: "numeric", nullable: true),
                    RiskFreeRate = table.Column<decimal>(type: "numeric", nullable: true),
                    RiskFreeEffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    Flags = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    ModelVersion = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptionDailyAnalytics", x => x.Id);
                    table.CheckConstraint("CK_OptionDailyAnalytics_Side", "\"Side\" IN ('Call', 'Put')");
                    table.CheckConstraint("CK_OptionDailyAnalytics_Source", "\"Source\" IN ('EndOfDay', 'Backfill')");
                    table.CheckConstraint("CK_OptionDailyAnalytics_Terms", "\"StrikePrice\" > 0 AND \"ContractSize\" > 0 AND \"UnderlyingPrice\" > 0");
                    table.ForeignKey(
                        name: "FK_OptionDailyAnalytics_TradingInstruments_TradingInstrumentId",
                        column: x => x.TradingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OptionDailyAnalytics_TradingInstruments_UnderlyingInstrumen~",
                        column: x => x.UnderlyingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OptionDailyAnalytics_TradingDate",
                table: "OptionDailyAnalytics",
                column: "TradingDate");

            migrationBuilder.CreateIndex(
                name: "IX_OptionDailyAnalytics_TradingInstrumentId_TradingDate",
                table: "OptionDailyAnalytics",
                columns: new[] { "TradingInstrumentId", "TradingDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OptionDailyAnalytics_UnderlyingInstrumentId_TradingDate",
                table: "OptionDailyAnalytics",
                columns: new[] { "UnderlyingInstrumentId", "TradingDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OptionDailyAnalytics");
        }
    }
}
