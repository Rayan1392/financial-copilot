using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature199TechnicalSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TechnicalDailySnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Timeframe = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Basis = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DataVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Generation = table.Column<int>(type: "integer", nullable: false),
                    Bars = table.Column<int>(type: "integer", nullable: false),
                    Eligible = table.Column<bool>(type: "boolean", nullable: false),
                    HaltMarketDays = table.Column<int>(type: "integer", nullable: false),
                    Summary = table.Column<double>(type: "double precision", nullable: true),
                    SummaryLabel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    SummaryNeedle = table.Column<bool>(type: "boolean", nullable: false),
                    Oscillators = table.Column<double>(type: "double precision", nullable: true),
                    OscillatorsPresent = table.Column<int>(type: "integer", nullable: false),
                    OscillatorsApplicable = table.Column<int>(type: "integer", nullable: false),
                    OscillatorsNeedle = table.Column<bool>(type: "boolean", nullable: false),
                    MovingAverages = table.Column<double>(type: "double precision", nullable: true),
                    MovingAveragesPresent = table.Column<int>(type: "integer", nullable: false),
                    MovingAveragesApplicable = table.Column<int>(type: "integer", nullable: false),
                    MovingAveragesNeedle = table.Column<bool>(type: "boolean", nullable: false),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SupersededAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalDailySnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TechnicalSignals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    Timeframe = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Basis = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    SignalType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Direction = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ConfirmedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Failed = table.Column<bool>(type: "boolean", nullable: false),
                    DistancePercent = table.Column<double>(type: "double precision", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SupersededAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalSignals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TechnicalSnapshotRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AsOf = table.Column<DateOnly>(type: "date", nullable: false),
                    Trigger = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Instruments = table.Column<int>(type: "integer", nullable: false),
                    Written = table.Column<int>(type: "integer", nullable: false),
                    Unchanged = table.Column<int>(type: "integer", nullable: false),
                    NoBars = table.Column<int>(type: "integer", nullable: false),
                    Failed = table.Column<int>(type: "integer", nullable: false),
                    SignalsWritten = table.Column<int>(type: "integer", nullable: false),
                    FailuresJson = table.Column<string>(type: "text", nullable: false),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalSnapshotRuns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalDailySnapshots_InsCode_TradingDate_Timeframe_Basis",
                table: "TechnicalDailySnapshots",
                columns: new[] { "InsCode", "TradingDate", "Timeframe", "Basis" },
                unique: true,
                filter: "\"SupersededAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalDailySnapshots_InsCode_TradingDate_Timeframe_Basis~",
                table: "TechnicalDailySnapshots",
                columns: new[] { "InsCode", "TradingDate", "Timeframe", "Basis", "Generation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalDailySnapshots_TradingDate_Timeframe_Basis_Superse~",
                table: "TechnicalDailySnapshots",
                columns: new[] { "TradingDate", "Timeframe", "Basis", "SupersededAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalSignals_InsCode_Timeframe_Basis_SignalType_Directi~",
                table: "TechnicalSignals",
                columns: new[] { "InsCode", "Timeframe", "Basis", "SignalType", "Direction", "OccurredOn" },
                unique: true,
                filter: "\"SupersededAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalSignals_OccurredOn_SignalType_SupersededAt",
                table: "TechnicalSignals",
                columns: new[] { "OccurredOn", "SignalType", "SupersededAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalSnapshotRuns_StartedAt",
                table: "TechnicalSnapshotRuns",
                column: "StartedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TechnicalDailySnapshots");

            migrationBuilder.DropTable(
                name: "TechnicalSignals");

            migrationBuilder.DropTable(
                name: "TechnicalSnapshotRuns");
        }
    }
}
