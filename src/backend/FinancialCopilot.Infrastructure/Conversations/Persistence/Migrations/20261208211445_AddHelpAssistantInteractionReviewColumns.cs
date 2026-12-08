using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHelpAssistantInteractionReviewColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "HelpAssistantInteractions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FailureReason",
                table: "HelpAssistantInteractions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PagePaths",
                table: "HelpAssistantInteractions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "HelpAssistantInteractions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_HelpAssistantInteractions_UserId_CreatedAt",
                table: "HelpAssistantInteractions",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_HelpAssistantInteractions_UserId_CreatedAt",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "FailureReason",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "PagePaths",
                table: "HelpAssistantInteractions");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "HelpAssistantInteractions");
        }
    }
}
