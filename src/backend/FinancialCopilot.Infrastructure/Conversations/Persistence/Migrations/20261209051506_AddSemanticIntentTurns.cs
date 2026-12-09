using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSemanticIntentTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SemanticIntentTurns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TurnStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    QueryHash = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Shadow = table.Column<bool>(type: "boolean", nullable: false),
                    PackCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Entry = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Path = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LlmCalls = table.Column<int>(type: "integer", nullable: false),
                    FailedCalls = table.Column<int>(type: "integer", nullable: false),
                    Chunks = table.Column<int>(type: "integer", nullable: false),
                    InputTokens = table.Column<int>(type: "integer", nullable: true),
                    CachedInputTokens = table.Column<int>(type: "integer", nullable: true),
                    OutputTokens = table.Column<int>(type: "integer", nullable: true),
                    EstimatedCostUsd = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    LatencyMilliseconds = table.Column<long>(type: "bigint", nullable: false),
                    SchemaValid = table.Column<bool>(type: "boolean", nullable: true),
                    HallucinatedFields = table.Column<int>(type: "integer", nullable: false),
                    IntentsAsked = table.Column<int>(type: "integer", nullable: false),
                    IntentsExecuted = table.Column<int>(type: "integer", nullable: false),
                    PrimaryIntent = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PrimaryCapability = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FallbackReason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    LowConfidence = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SemanticIntentTurns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SemanticIntentTurns_ConversationId_TurnStartedAt",
                table: "SemanticIntentTurns",
                columns: new[] { "ConversationId", "TurnStartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SemanticIntentTurns_OccurredAt",
                table: "SemanticIntentTurns",
                column: "OccurredAt");

            migrationBuilder.CreateIndex(
                name: "IX_SemanticIntentTurns_TenantId_TurnStartedAt",
                table: "SemanticIntentTurns",
                columns: new[] { "TenantId", "TurnStartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SemanticIntentTurns");
        }
    }
}
