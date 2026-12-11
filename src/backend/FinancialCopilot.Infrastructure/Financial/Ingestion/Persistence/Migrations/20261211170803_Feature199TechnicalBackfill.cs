using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature199TechnicalBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HistoricalBackfillRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    DryRun = table.Column<bool>(type: "boolean", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Cursor = table.Column<DateOnly>(type: "date", nullable: true),
                    RequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Calls = table.Column<int>(type: "integer", nullable: false),
                    DatesProcessed = table.Column<int>(type: "integer", nullable: false),
                    TradingDays = table.Column<int>(type: "integer", nullable: false),
                    Holidays = table.Column<int>(type: "integer", nullable: false),
                    FailedDates = table.Column<int>(type: "integer", nullable: false),
                    FailedDateList = table.Column<string>(type: "character varying(2400)", maxLength: 2400, nullable: false),
                    TradeRowsFetched = table.Column<int>(type: "integer", nullable: false),
                    TradeRowsInserted = table.Column<int>(type: "integer", nullable: false),
                    TradeRowsExisting = table.Column<int>(type: "integer", nullable: false),
                    IndexRowsFetched = table.Column<int>(type: "integer", nullable: false),
                    IndexRowsInserted = table.Column<int>(type: "integer", nullable: false),
                    IndexRowsExisting = table.Column<int>(type: "integer", nullable: false),
                    OrphanRows = table.Column<int>(type: "integer", nullable: false),
                    Discrepancies = table.Column<int>(type: "integer", nullable: false),
                    CurrentDateAttempts = table.Column<int>(type: "integer", nullable: false),
                    RetryAfter = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelRequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistoricalBackfillRuns", x => x.Id);
                    table.CheckConstraint("CK_HistoricalBackfillRuns_Range", "\"FromDate\" <= \"ToDate\"");
                });

            migrationBuilder.CreateTable(
                name: "HistoricalOrphanDailyBars",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Flow = table.Column<byte>(type: "smallint", nullable: true),
                    ClosingPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    LastTradedPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    PriceYesterday = table.Column<decimal>(type: "numeric", nullable: true),
                    PriceFirst = table.Column<decimal>(type: "numeric", nullable: true),
                    PriceMin = table.Column<decimal>(type: "numeric", nullable: true),
                    PriceMax = table.Column<decimal>(type: "numeric", nullable: true),
                    Volume = table.Column<decimal>(type: "numeric", nullable: true),
                    TotalCapital = table.Column<decimal>(type: "numeric", nullable: true),
                    TotalTransactions = table.Column<decimal>(type: "numeric", nullable: true),
                    ProviderName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistoricalOrphanDailyBars", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MarketCalendarDays",
                columns: table => new
                {
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    HasTrades = table.Column<bool>(type: "boolean", nullable: false),
                    TradeRows = table.Column<int>(type: "integer", nullable: false),
                    IndexRows = table.Column<int>(type: "integer", nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketCalendarDays", x => x.TradingDate);
                });

            migrationBuilder.CreateTable(
                name: "HistoricalBackfillDiscrepancies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Field = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ExistingProvider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StoredValue = table.Column<decimal>(type: "numeric", nullable: true),
                    ProviderValue = table.Column<decimal>(type: "numeric", nullable: true),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistoricalBackfillDiscrepancies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HistoricalBackfillDiscrepancies_HistoricalBackfillRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "HistoricalBackfillRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HistoricalBackfillDiscrepancies_RunId_TradingDate",
                table: "HistoricalBackfillDiscrepancies",
                columns: new[] { "RunId", "TradingDate" });

            migrationBuilder.CreateIndex(
                name: "IX_HistoricalBackfillRuns_Active",
                table: "HistoricalBackfillRuns",
                column: "Active",
                unique: true,
                filter: "\"Active\"");

            migrationBuilder.CreateIndex(
                name: "IX_HistoricalBackfillRuns_RequestedAt",
                table: "HistoricalBackfillRuns",
                column: "RequestedAt");

            migrationBuilder.CreateIndex(
                name: "IX_HistoricalOrphanDailyBars_Kind_InsCode_TradingDate",
                table: "HistoricalOrphanDailyBars",
                columns: new[] { "Kind", "InsCode", "TradingDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HistoricalOrphanDailyBars_Symbol",
                table: "HistoricalOrphanDailyBars",
                column: "Symbol");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HistoricalBackfillDiscrepancies");

            migrationBuilder.DropTable(
                name: "HistoricalOrphanDailyBars");

            migrationBuilder.DropTable(
                name: "MarketCalendarDays");

            migrationBuilder.DropTable(
                name: "HistoricalBackfillRuns");
        }
    }
}
