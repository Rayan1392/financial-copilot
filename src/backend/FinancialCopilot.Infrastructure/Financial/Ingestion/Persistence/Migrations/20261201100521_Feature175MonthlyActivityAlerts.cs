using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature175MonthlyActivityAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthlyActivityAlertDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalCompanyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Credits = table.Column<int>(type: "integer", nullable: false),
                    SpendingMonthOrdinal = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    NotificationIntentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SettledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyActivityAlertDeliveries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyActivityAlertSubscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MonthlyCreditCap = table.Column<int>(type: "integer", nullable: false),
                    CapNoticeMonthOrdinal = table.Column<int>(type: "integer", nullable: true),
                    NoCreditNoticeSent = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyActivityAlertSubscriptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyActivityEvaluations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExternalCompanyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CompanyName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    JalaliYear = table.Column<int>(type: "integer", nullable: false),
                    JalaliMonth = table.Column<int>(type: "integer", nullable: false),
                    MonthOrdinal = table.Column<int>(type: "integer", nullable: false),
                    RevisionFingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SalesAmount = table.Column<decimal>(type: "numeric(28,4)", precision: 28, scale: 4, nullable: false),
                    Average12MonthSalesAmount = table.Column<decimal>(type: "numeric(28,4)", precision: 28, scale: 4, nullable: true),
                    EarlierMonths = table.Column<int>(type: "integer", nullable: false),
                    RatioToAverage = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    MarketMedian = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    MarketMedianSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    HighestLevel = table.Column<int>(type: "integer", nullable: false),
                    RuleVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EvaluatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FanOutCompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyActivityEvaluations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MonthlyActivitySignals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Direction = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ProductKey = table.Column<string>(type: "character varying(640)", maxLength: 640, nullable: false),
                    NormalizedTitle = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    NormalizedUnit = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ProductTitle = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ProductUnit = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Ratio = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    PreviousMonthRatio = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    LastYearRatio = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyActivitySignals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthlyActivitySignals_MonthlyActivityEvaluations_Evaluatio~",
                        column: x => x.EvaluationId,
                        principalTable: "MonthlyActivityEvaluations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityAlertDeliveries_Status",
                table: "MonthlyActivityAlertDeliveries",
                column: "Status",
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityAlertDeliveries_TenantId_ActorId_ActorType_E~",
                table: "MonthlyActivityAlertDeliveries",
                columns: new[] { "TenantId", "ActorId", "ActorType", "ExternalCompanyId", "PeriodEnd", "Reason" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityAlertDeliveries_TenantId_ActorId_ActorType_S~",
                table: "MonthlyActivityAlertDeliveries",
                columns: new[] { "TenantId", "ActorId", "ActorType", "SpendingMonthOrdinal" });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityAlertSubscriptions_Enabled_Scope_ActorId",
                table: "MonthlyActivityAlertSubscriptions",
                columns: new[] { "Enabled", "Scope", "ActorId" });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityAlertSubscriptions_TenantId_ActorId_ActorType",
                table: "MonthlyActivityAlertSubscriptions",
                columns: new[] { "TenantId", "ActorId", "ActorType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityEvaluations_FanOutCompletedAtUtc",
                table: "MonthlyActivityEvaluations",
                column: "FanOutCompletedAtUtc",
                filter: "\"FanOutCompletedAtUtc\" IS NULL AND \"Origin\" = 'Live' AND \"HighestLevel\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityEvaluations_MonthOrdinal",
                table: "MonthlyActivityEvaluations",
                column: "MonthOrdinal");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivityEvaluations_ProviderName_ExternalCompanyId_P~",
                table: "MonthlyActivityEvaluations",
                columns: new[] { "ProviderName", "ExternalCompanyId", "PeriodEnd", "RevisionFingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyActivitySignals_EvaluationId_Kind_ProductKey",
                table: "MonthlyActivitySignals",
                columns: new[] { "EvaluationId", "Kind", "ProductKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonthlyActivityAlertDeliveries");

            migrationBuilder.DropTable(
                name: "MonthlyActivityAlertSubscriptions");

            migrationBuilder.DropTable(
                name: "MonthlyActivitySignals");

            migrationBuilder.DropTable(
                name: "MonthlyActivityEvaluations");
        }
    }
}
