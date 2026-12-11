using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature202GiftPlatform : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_billing_telegram_channel_gift_grants_TelegramUserId_GiftKin~",
                table: "billing_telegram_channel_gift_grants");

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "billing_telegram_channel_gift_grants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.CreateIndex(
                name: "IX_billing_telegram_channel_gift_grants_Platform_TelegramUserI~",
                table: "billing_telegram_channel_gift_grants",
                columns: new[] { "Platform", "TelegramUserId", "GiftKind", "PeriodKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_billing_telegram_channel_gift_grants_Platform_TelegramUserI~",
                table: "billing_telegram_channel_gift_grants");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "billing_telegram_channel_gift_grants");

            migrationBuilder.CreateIndex(
                name: "IX_billing_telegram_channel_gift_grants_TelegramUserId_GiftKin~",
                table: "billing_telegram_channel_gift_grants",
                columns: new[] { "TelegramUserId", "GiftKind", "PeriodKey" },
                unique: true);
        }
    }
}
