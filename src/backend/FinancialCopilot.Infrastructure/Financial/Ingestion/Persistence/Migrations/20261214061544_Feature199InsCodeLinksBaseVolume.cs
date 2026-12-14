using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature199InsCodeLinksBaseVolume : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BaseVolume",
                table: "TradingInstruments",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BaseVolumeObservedAt",
                table: "TradingInstruments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InsCodeLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OldInsCode = table.Column<long>(type: "bigint", nullable: false),
                    OldSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OldFirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                    OldLastDay = table.Column<DateOnly>(type: "date", nullable: false),
                    OldBars = table.Column<int>(type: "integer", nullable: false),
                    OldLastClose = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    NewInsCode = table.Column<long>(type: "bigint", nullable: false),
                    NewSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    NewFirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                    NewLastDay = table.Column<DateOnly>(type: "date", nullable: false),
                    NewBars = table.Column<int>(type: "integer", nullable: false),
                    NewFirstYesterday = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: true),
                    NewFirstClose = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    GapCalendarDays = table.Column<int>(type: "integer", nullable: false),
                    BaseChangePercent = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    FirstCloseChangePercent = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Evidence = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastScannedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StillProposedByLastScan = table.Column<bool>(type: "boolean", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InsCodeLinks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InsCodeLinkDecisions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LinkId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Actor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InsCodeLinkDecisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InsCodeLinkDecisions_InsCodeLinks_LinkId",
                        column: x => x.LinkId,
                        principalTable: "InsCodeLinks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InsCodeLinkDecisions_LinkId_DecidedAt",
                table: "InsCodeLinkDecisions",
                columns: new[] { "LinkId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InsCodeLinks_OldInsCode_NewInsCode",
                table: "InsCodeLinks",
                columns: new[] { "OldInsCode", "NewInsCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InsCodeLinks_Status",
                table: "InsCodeLinks",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InsCodeLinkDecisions");

            migrationBuilder.DropTable(
                name: "InsCodeLinks");

            migrationBuilder.DropColumn(
                name: "BaseVolume",
                table: "TradingInstruments");

            migrationBuilder.DropColumn(
                name: "BaseVolumeObservedAt",
                table: "TradingInstruments");
        }
    }
}
