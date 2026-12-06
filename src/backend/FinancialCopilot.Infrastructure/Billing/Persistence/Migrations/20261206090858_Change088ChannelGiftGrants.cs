using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Change088ChannelGiftGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billing_telegram_channel_gift_grants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramUserId = table.Column<long>(type: "bigint", nullable: false),
                    GiftKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PeriodKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MonthKey = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    PolicyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LedgerEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_telegram_channel_gift_grants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_billing_telegram_channel_gift_grants_billing_customer_accou~",
                        column: x => x.CustomerAccountId,
                        principalTable: "billing_customer_accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_billing_telegram_channel_gift_grants_billing_usage_ledger_e~",
                        column: x => x.LedgerEntryId,
                        principalTable: "billing_usage_ledger_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_billing_telegram_channel_gift_grants_CustomerAccountId",
                table: "billing_telegram_channel_gift_grants",
                column: "CustomerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_billing_telegram_channel_gift_grants_LedgerEntryId",
                table: "billing_telegram_channel_gift_grants",
                column: "LedgerEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_billing_telegram_channel_gift_grants_TelegramUserId_GiftKin~",
                table: "billing_telegram_channel_gift_grants",
                columns: new[] { "TelegramUserId", "GiftKind", "PeriodKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_telegram_channel_gift_grants");
        }
    }
}
