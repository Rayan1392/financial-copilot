using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramSupportWaitingQuestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WaitingQuestion",
                table: "TelegramSupportConversations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "WaitingSince",
                table: "TelegramSupportConversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "WaitingSourceMessageId",
                table: "TelegramSupportConversations",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WaitingQuestion",
                table: "TelegramSupportConversations");

            migrationBuilder.DropColumn(
                name: "WaitingSince",
                table: "TelegramSupportConversations");

            migrationBuilder.DropColumn(
                name: "WaitingSourceMessageId",
                table: "TelegramSupportConversations");
        }
    }
}
