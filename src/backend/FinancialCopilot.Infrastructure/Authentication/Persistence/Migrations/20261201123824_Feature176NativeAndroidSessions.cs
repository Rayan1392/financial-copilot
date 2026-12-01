using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Authentication.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature176NativeAndroidSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "NativeFamilyId",
                table: "auth_refresh_tokens",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NativeSecurityStamp",
                table: "auth_refresh_tokens",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_auth_refresh_tokens_NativeFamilyId",
                table: "auth_refresh_tokens",
                column: "NativeFamilyId",
                filter: "\"NativeFamilyId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_auth_refresh_tokens_NativeFamilyId",
                table: "auth_refresh_tokens");

            migrationBuilder.DropColumn(
                name: "NativeFamilyId",
                table: "auth_refresh_tokens");

            migrationBuilder.DropColumn(
                name: "NativeSecurityStamp",
                table: "auth_refresh_tokens");
        }
    }
}
