using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature215TechnicalStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TechnicalStructureRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DataVersion = table.Column<string>(type: "text", nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "text", nullable: false),
                    Trend = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SwingsJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalStructureRevisions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TechnicalStructureObjects",
                columns: table => new
                {
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Confirmed = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    GeometryJson = table.Column<string>(type: "jsonb", nullable: false),
                    Resistance = table.Column<bool>(type: "boolean", nullable: true),
                    DistancePercent = table.Column<double>(type: "double precision", nullable: true),
                    Strength = table.Column<double>(type: "double precision", nullable: true),
                    Rejections = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalStructureObjects", x => new { x.RevisionId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_TechnicalStructureObjects_TechnicalStructureRevisions_Revis~",
                        column: x => x.RevisionId,
                        principalTable: "TechnicalStructureRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TechnicalStructureEvents",
                columns: table => new
                {
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnicalStructureEvents", x => new { x.RevisionId, x.Ordinal, x.OccurredOn, x.Kind });
                    table.ForeignKey(
                        name: "FK_TechnicalStructureEvents_TechnicalStructureObjects_Revision~",
                        columns: x => new { x.RevisionId, x.Ordinal },
                        principalTable: "TechnicalStructureObjects",
                        principalColumns: new[] { "RevisionId", "Ordinal" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TechnicalStructureEvents_Kind_OccurredOn",
                table: "TechnicalStructureEvents",
                columns: new[] { "Kind", "OccurredOn" });

            migrationBuilder.CreateIndex(
                name: "IX_StructureObject_State",
                table: "TechnicalStructureObjects",
                columns: new[] { "Kind", "State", "Confirmed" });

            migrationBuilder.CreateIndex(
                name: "UX_StructureRevision_Input",
                table: "TechnicalStructureRevisions",
                columns: new[] { "InsCode", "TradingDate", "AlgorithmVersion", "DataVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TechnicalStructureEvents");

            migrationBuilder.DropTable(
                name: "TechnicalStructureObjects");

            migrationBuilder.DropTable(
                name: "TechnicalStructureRevisions");
        }
    }
}
