using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature181ShareholderBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "MajorShareholderSyncRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "BackfillFrom",
                table: "MajorShareholderSyncRuns",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastInstrumentCode",
                table: "MajorShareholderSyncRuns",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SnapshotsStored",
                table: "MajorShareholderSyncRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ProviderDate",
                table: "MajorShareholderSnapshots",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MajorShareholderSyncRuns_ActiveBackfill",
                table: "MajorShareholderSyncRuns",
                column: "Scope",
                unique: true,
                filter: "\"Scope\" = 'Backfill' AND \"Status\" IN ('Queued', 'Running')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MajorShareholderSyncRuns_ActiveBackfill",
                table: "MajorShareholderSyncRuns");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "MajorShareholderSyncRuns");

            migrationBuilder.DropColumn(
                name: "BackfillFrom",
                table: "MajorShareholderSyncRuns");

            migrationBuilder.DropColumn(
                name: "LastInstrumentCode",
                table: "MajorShareholderSyncRuns");

            migrationBuilder.DropColumn(
                name: "SnapshotsStored",
                table: "MajorShareholderSyncRuns");

            migrationBuilder.DropColumn(
                name: "ProviderDate",
                table: "MajorShareholderSnapshots");
        }
    }
}
