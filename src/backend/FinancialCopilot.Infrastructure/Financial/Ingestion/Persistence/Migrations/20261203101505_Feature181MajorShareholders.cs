using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature181MajorShareholders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MajorShareholderSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentCode = table.Column<long>(type: "bigint", nullable: false),
                    ObservedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    FetchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HolderCount = table.Column<int>(type: "integer", nullable: false),
                    TotalPercent = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: false),
                    SyncRunId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MajorShareholderSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MajorShareholderSnapshots_TradingInstruments_TradingInstrum~",
                        column: x => x.TradingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MajorShareholderSyncRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    InstrumentCode = table.Column<long>(type: "bigint", nullable: true),
                    SlotAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RequestedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PublishedFor = table.Column<DateOnly>(type: "date", nullable: true),
                    AfterSession = table.Column<DateOnly>(type: "date", nullable: true),
                    Planned = table.Column<int>(type: "integer", nullable: false),
                    Processed = table.Column<int>(type: "integer", nullable: false),
                    Changed = table.Column<int>(type: "integer", nullable: false),
                    Unchanged = table.Column<int>(type: "integer", nullable: false),
                    Empty = table.Column<int>(type: "integer", nullable: false),
                    Failed = table.Column<int>(type: "integer", nullable: false),
                    Refused = table.Column<int>(type: "integer", nullable: false),
                    RowsDropped = table.Column<int>(type: "integer", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LeaseOwner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MajorShareholderSyncRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MajorShareholderHoldings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    HolderName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    HolderNameKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    NumberOfShares = table.Column<decimal>(type: "numeric(24,0)", precision: 24, scale: 0, nullable: false),
                    Percent = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MajorShareholderHoldings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MajorShareholderHoldings_MajorShareholderSnapshots_Snapshot~",
                        column: x => x.SnapshotId,
                        principalTable: "MajorShareholderSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderHoldings_HolderNameKey",
                table: "MajorShareholderHoldings",
                column: "HolderNameKey");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderHoldings_SnapshotId",
                table: "MajorShareholderHoldings",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSnapshots_InstrumentCode_ObservedOn",
                table: "MajorShareholderSnapshots",
                columns: new[] { "InstrumentCode", "ObservedOn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSnapshots_TradingInstrumentId",
                table: "MajorShareholderSnapshots",
                column: "TradingInstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSyncRuns_ActiveAllSymbols",
                table: "MajorShareholderSyncRuns",
                column: "Scope",
                unique: true,
                filter: "\"Scope\" = 'AllSymbols' AND \"Status\" IN ('Queued', 'Running')");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSyncRuns_RequestedAt",
                table: "MajorShareholderSyncRuns",
                column: "RequestedAt");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSyncRuns_SlotAt",
                table: "MajorShareholderSyncRuns",
                column: "SlotAt",
                unique: true,
                filter: "\"SlotAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSyncRuns_Status_RequestedAt",
                table: "MajorShareholderSyncRuns",
                columns: new[] { "Status", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MajorShareholderHoldings");

            migrationBuilder.DropTable(
                name: "MajorShareholderSyncRuns");

            migrationBuilder.DropTable(
                name: "MajorShareholderSnapshots");
        }
    }
}
