using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Bug133LateMonthlyReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BasedOnCorrection",
                table: "MonthlyActivityEvaluations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CodalPublishedAtUtc",
                table: "MonthlyActivityEvaluations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CodalTracingNo",
                table: "MonthlyActivityEvaluations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Delivery",
                table: "MonthlyActivityEvaluations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<int>(
                name: "LateHours",
                table: "MonthlyActivityEvaluations",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MonthlyReportCatchUpState",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    LastPublishKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    InitialPassDone = table.Column<bool>(type: "boolean", nullable: false),
                    LastPassAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportCatchUpState", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyReportPublications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CodalTracingNo = table.Column<long>(type: "bigint", nullable: false),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    ExternalCompanyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    JalaliYear = table.Column<int>(type: "integer", nullable: false),
                    JalaliMonth = table.Column<int>(type: "integer", nullable: false),
                    IsCorrection = table.Column<bool>(type: "boolean", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyReportPublications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportPublications_CodalTracingNo",
                table: "MonthlyReportPublications",
                column: "CodalTracingNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportPublications_ExternalCompanyId_JalaliYear_Jala~",
                table: "MonthlyReportPublications",
                columns: new[] { "ExternalCompanyId", "JalaliYear", "JalaliMonth", "PublishedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportPublications_PublishedAtUtc",
                table: "MonthlyReportPublications",
                column: "PublishedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyReportPublications_Status_NextAttemptAtUtc",
                table: "MonthlyReportPublications",
                columns: new[] { "Status", "NextAttemptAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonthlyReportCatchUpState");

            migrationBuilder.DropTable(
                name: "MonthlyReportPublications");

            migrationBuilder.DropColumn(
                name: "BasedOnCorrection",
                table: "MonthlyActivityEvaluations");

            migrationBuilder.DropColumn(
                name: "CodalPublishedAtUtc",
                table: "MonthlyActivityEvaluations");

            migrationBuilder.DropColumn(
                name: "CodalTracingNo",
                table: "MonthlyActivityEvaluations");

            migrationBuilder.DropColumn(
                name: "Delivery",
                table: "MonthlyActivityEvaluations");

            migrationBuilder.DropColumn(
                name: "LateHours",
                table: "MonthlyActivityEvaluations");
        }
    }
}
