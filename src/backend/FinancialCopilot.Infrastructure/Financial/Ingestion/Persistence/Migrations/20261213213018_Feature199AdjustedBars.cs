using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature199AdjustedBars : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdjustedBarGenerations",
                columns: table => new
                {
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    Generation = table.Column<int>(type: "integer", nullable: false),
                    DataVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AsOf = table.Column<DateOnly>(type: "date", nullable: false),
                    Bars = table.Column<int>(type: "integer", nullable: false),
                    FirstDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    BuiltAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SupersededAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdjustedBarGenerations", x => new { x.InsCode, x.Generation });
                });

            migrationBuilder.CreateTable(
                name: "AdjustedDailyBars",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    Generation = table.Column<int>(type: "integer", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RawOpen = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    RawHigh = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    RawLow = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    RawClose = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    RawLast = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    RawYesterday = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    RawVolume = table.Column<long>(type: "bigint", nullable: false),
                    RawTrades = table.Column<long>(type: "bigint", nullable: true),
                    Factor = table.Column<decimal>(type: "numeric", nullable: false),
                    VolumeFactor = table.Column<decimal>(type: "numeric", nullable: false),
                    Open = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: true),
                    High = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: true),
                    Low = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: true),
                    Close = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    Last = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: true),
                    Volume = table.Column<long>(type: "bigint", nullable: false),
                    FactFlags = table.Column<int>(type: "integer", nullable: false),
                    DefectFlags = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdjustedDailyBars", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdjustedBarGenerations_InsCode",
                table: "AdjustedBarGenerations",
                column: "InsCode",
                unique: true,
                filter: "\"SupersededAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AdjustedDailyBars_InsCode_Generation_TradingDate",
                table: "AdjustedDailyBars",
                columns: new[] { "InsCode", "Generation", "TradingDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdjustedBarGenerations");

            migrationBuilder.DropTable(
                name: "AdjustedDailyBars");
        }
    }
}
