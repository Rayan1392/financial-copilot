using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Authentication.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature175SystemMessageThreads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SystemThreadKey",
                table: "auth_in_app_conversations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_auth_in_app_conversations_TenantId_RecipientUserId_SystemTh~",
                table: "auth_in_app_conversations",
                columns: new[] { "TenantId", "RecipientUserId", "SystemThreadKey" },
                unique: true,
                filter: "\"SystemThreadKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_auth_in_app_conversations_TenantId_RecipientUserId_SystemTh~",
                table: "auth_in_app_conversations");

            migrationBuilder.DropColumn(
                name: "SystemThreadKey",
                table: "auth_in_app_conversations");
        }
    }
}
