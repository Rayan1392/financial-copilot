using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature215ChartLayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChartLayouts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Context = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Slot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Document = table.Column<string>(type: "jsonb", nullable: false),
                    Evidence = table.Column<string>(type: "jsonb", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Mutation = table.Column<Guid>(type: "uuid", nullable: false),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    EditableTemplate = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChartLayouts", x => new { x.TenantId, x.OwnerId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChartLayouts_TenantId_OwnerId_Kind_Updated",
                table: "ChartLayouts",
                columns: new[] { "TenantId", "OwnerId", "Kind", "Updated" });

            migrationBuilder.CreateIndex(
                name: "IX_ChartLayouts_TenantId_OwnerId_Slot",
                table: "ChartLayouts",
                columns: new[] { "TenantId", "OwnerId", "Slot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChartLayouts");
        }
    }
}
