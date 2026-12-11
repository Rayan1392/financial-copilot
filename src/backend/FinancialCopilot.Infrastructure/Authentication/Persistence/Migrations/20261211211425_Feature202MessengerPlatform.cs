using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Authentication.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature202MessengerPlatform : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_processed_updates_ActorId_TenantId_TelegramCh~",
                table: "auth_telegram_processed_updates");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_membership_revalidations_ActorId_TenantId_Cha~",
                table: "auth_telegram_membership_revalidations");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_link_tokens_TelegramUpdateId",
                table: "auth_telegram_link_tokens");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_link_tokens_TelegramUserId_Status_ExpiresAtUtc",
                table: "auth_telegram_link_tokens");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Teleg~1",
                table: "auth_telegram_conversation_bindings");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Telegr~",
                table: "auth_telegram_conversation_bindings");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_channel_membership_verifications_ActorId_Tena~",
                table: "auth_telegram_channel_membership_verifications");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_channel_membership_verifications_TelegramUser~",
                table: "auth_telegram_channel_membership_verifications");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_account_links_ActorId_TenantId",
                table: "auth_telegram_account_links");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_account_links_TelegramUserId",
                table: "auth_telegram_account_links");

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_processed_updates",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_membership_revalidations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_link_tokens",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_link_audits",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_conversation_bindings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_channel_membership_verifications",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.AddColumn<string>(
                name: "Platform",
                table: "auth_telegram_account_links",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Telegram"); // Feature 202: every row before Bale is a Telegram row.

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_processed_updates_ActorId_TenantId_Platform_T~",
                table: "auth_telegram_processed_updates",
                columns: new[] { "ActorId", "TenantId", "Platform", "TelegramChatId", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_membership_revalidations_ActorId_TenantId_Pla~",
                table: "auth_telegram_membership_revalidations",
                columns: new[] { "ActorId", "TenantId", "Platform", "ChannelId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_link_tokens_Platform_TelegramUpdateId",
                table: "auth_telegram_link_tokens",
                columns: new[] { "Platform", "TelegramUpdateId" },
                unique: true,
                filter: "\"TelegramUpdateId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_link_tokens_Platform_TelegramUserId_Status_Ex~",
                table: "auth_telegram_link_tokens",
                columns: new[] { "Platform", "TelegramUserId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Platf~1",
                table: "auth_telegram_conversation_bindings",
                columns: new[] { "ActorId", "TenantId", "Platform", "TelegramChatId", "MessageThreadKey", "RevokedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Platfo~",
                table: "auth_telegram_conversation_bindings",
                columns: new[] { "ActorId", "TenantId", "Platform", "TelegramChatId", "MessageThreadKey" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_channel_membership_verifications_ActorId_Tena~",
                table: "auth_telegram_channel_membership_verifications",
                columns: new[] { "ActorId", "TenantId", "Platform", "ChannelId", "IsLatest" },
                unique: true,
                filter: "\"IsLatest\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_channel_membership_verifications_Platform_Tel~",
                table: "auth_telegram_channel_membership_verifications",
                columns: new[] { "Platform", "TelegramUserId", "ChannelId", "VerifiedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_account_links_ActorId_TenantId_Platform",
                table: "auth_telegram_account_links",
                columns: new[] { "ActorId", "TenantId", "Platform" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_account_links_Platform_TelegramUserId",
                table: "auth_telegram_account_links",
                columns: new[] { "Platform", "TelegramUserId" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_processed_updates_ActorId_TenantId_Platform_T~",
                table: "auth_telegram_processed_updates");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_membership_revalidations_ActorId_TenantId_Pla~",
                table: "auth_telegram_membership_revalidations");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_link_tokens_Platform_TelegramUpdateId",
                table: "auth_telegram_link_tokens");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_link_tokens_Platform_TelegramUserId_Status_Ex~",
                table: "auth_telegram_link_tokens");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Platf~1",
                table: "auth_telegram_conversation_bindings");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Platfo~",
                table: "auth_telegram_conversation_bindings");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_channel_membership_verifications_ActorId_Tena~",
                table: "auth_telegram_channel_membership_verifications");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_channel_membership_verifications_Platform_Tel~",
                table: "auth_telegram_channel_membership_verifications");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_account_links_ActorId_TenantId_Platform",
                table: "auth_telegram_account_links");

            migrationBuilder.DropIndex(
                name: "IX_auth_telegram_account_links_Platform_TelegramUserId",
                table: "auth_telegram_account_links");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_processed_updates");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_membership_revalidations");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_link_tokens");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_link_audits");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_conversation_bindings");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_channel_membership_verifications");

            migrationBuilder.DropColumn(
                name: "Platform",
                table: "auth_telegram_account_links");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_processed_updates_ActorId_TenantId_TelegramCh~",
                table: "auth_telegram_processed_updates",
                columns: new[] { "ActorId", "TenantId", "TelegramChatId", "ProcessedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_membership_revalidations_ActorId_TenantId_Cha~",
                table: "auth_telegram_membership_revalidations",
                columns: new[] { "ActorId", "TenantId", "ChannelId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_link_tokens_TelegramUpdateId",
                table: "auth_telegram_link_tokens",
                column: "TelegramUpdateId",
                unique: true,
                filter: "\"TelegramUpdateId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_link_tokens_TelegramUserId_Status_ExpiresAtUtc",
                table: "auth_telegram_link_tokens",
                columns: new[] { "TelegramUserId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Teleg~1",
                table: "auth_telegram_conversation_bindings",
                columns: new[] { "ActorId", "TenantId", "TelegramChatId", "MessageThreadKey", "RevokedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_conversation_bindings_ActorId_TenantId_Telegr~",
                table: "auth_telegram_conversation_bindings",
                columns: new[] { "ActorId", "TenantId", "TelegramChatId", "MessageThreadKey" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_channel_membership_verifications_ActorId_Tena~",
                table: "auth_telegram_channel_membership_verifications",
                columns: new[] { "ActorId", "TenantId", "ChannelId", "IsLatest" },
                unique: true,
                filter: "\"IsLatest\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_channel_membership_verifications_TelegramUser~",
                table: "auth_telegram_channel_membership_verifications",
                columns: new[] { "TelegramUserId", "ChannelId", "VerifiedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_account_links_ActorId_TenantId",
                table: "auth_telegram_account_links",
                columns: new[] { "ActorId", "TenantId" },
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_auth_telegram_account_links_TelegramUserId",
                table: "auth_telegram_account_links",
                column: "TelegramUserId",
                unique: true,
                filter: "\"RevokedAtUtc\" IS NULL");
        }
    }
}
