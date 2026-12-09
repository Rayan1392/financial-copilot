using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramSupportConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConversationKey",
                table: "HelpAssistantInteractions",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceMessageId",
                table: "HelpAssistantInteractions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TelegramSupportConversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessConnectionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AiState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PausedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NeedsHuman = table.Column<bool>(type: "boolean", nullable: false),
                    LastCustomerMessageAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastHumanReplyAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramSupportConversations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HelpAssistantInteractions_ConversationKey_CreatedAt",
                table: "HelpAssistantInteractions",
                columns: new[] { "ConversationKey", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpAssistantInteractions_ConversationKey_SourceMessageId_Unique",
                table: "HelpAssistantInteractions",
                columns: new[] { "ConversationKey", "SourceMessageId" },
                unique: true,
                filter: "\"SourceMessageId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramSupportConversations_BusinessConnectionId_ChatId",
                table: "TelegramSupportConversations",
                columns: new[] { "BusinessConnectionId", "ChatId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelegramSupportConversations_UpdatedAt",
                table: "TelegramSupportConversations",
                column: "UpdatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TelegramSupportConversations");

            migrationBuilder.DropIndex(
                name: "IX_HelpAssistantInteractions_ConversationKey_CreatedAt",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropIndex(
                name: "IX_HelpAssistantInteractions_ConversationKey_SourceMessageId_Unique",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "ConversationKey",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "SourceMessageId",
                table: "HelpAssistantInteractions");
        }
    }
}
