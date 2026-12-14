using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature205ImeExportTrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ImeImportRequests_Kind_TehranStartDate",
                table: "ImeImportRequests");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ImeBackfillMonths",
                table: "ImeBackfillMonths");

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "ImeTrades",
                type: "numeric(28,6)",
                precision: 28,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Market",
                table: "ImeTrades",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Physical");

            migrationBuilder.AddColumn<long>(
                name: "SourceId",
                table: "ImeTrades",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValueThousandRial",
                table: "ImeTrades",
                type: "numeric(28,6)",
                precision: 28,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Market",
                table: "ImeImportRequests",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Physical");

            migrationBuilder.AddColumn<string>(
                name: "Market",
                table: "ImeBackfillRuns",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Physical");

            migrationBuilder.AddColumn<string>(
                name: "Market",
                table: "ImeBackfillMonths",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Physical");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ImeBackfillMonths",
                table: "ImeBackfillMonths",
                columns: new[] { "Market", "YearMonth" });

            // Physical rows already hold thousand rial in TotalPrice; export rows get their value at import.
            migrationBuilder.Sql("""UPDATE "ImeTrades" SET "ValueThousandRial" = "TotalPrice" WHERE "Market" = 'Physical';""");

            migrationBuilder.CreateIndex(
                name: "IX_ImeImportRequests_Market_Kind_TehranStartDate",
                table: "ImeImportRequests",
                columns: new[] { "Market", "Kind", "TehranStartDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Without the market columns export rows would read as physical ones: drop them first.
            migrationBuilder.Sql("""DELETE FROM "ImeTrades" WHERE "Market" = 'Export';""");
            migrationBuilder.Sql("""DELETE FROM "ImeImportRequests" WHERE "Market" = 'Export';""");
            migrationBuilder.Sql("""DELETE FROM "ImeBackfillMonths" WHERE "Market" = 'Export';""");
            migrationBuilder.Sql("""DELETE FROM "ImeBackfillRuns" WHERE "Market" = 'Export';""");

            migrationBuilder.DropIndex(
                name: "IX_ImeImportRequests_Market_Kind_TehranStartDate",
                table: "ImeImportRequests");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ImeBackfillMonths",
                table: "ImeBackfillMonths");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "ImeTrades");

            migrationBuilder.DropColumn(
                name: "Market",
                table: "ImeTrades");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "ImeTrades");

            migrationBuilder.DropColumn(
                name: "ValueThousandRial",
                table: "ImeTrades");

            migrationBuilder.DropColumn(
                name: "Market",
                table: "ImeImportRequests");

            migrationBuilder.DropColumn(
                name: "Market",
                table: "ImeBackfillRuns");

            migrationBuilder.DropColumn(
                name: "Market",
                table: "ImeBackfillMonths");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ImeBackfillMonths",
                table: "ImeBackfillMonths",
                column: "YearMonth");

            migrationBuilder.CreateIndex(
                name: "IX_ImeImportRequests_Kind_TehranStartDate",
                table: "ImeImportRequests",
                columns: new[] { "Kind", "TehranStartDate" });
        }
    }
}
