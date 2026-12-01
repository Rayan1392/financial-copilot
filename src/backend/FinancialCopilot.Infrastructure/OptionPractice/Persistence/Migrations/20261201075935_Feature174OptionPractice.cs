using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.OptionPractice.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature174OptionPractice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PracticeAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cycle = table.Column<int>(type: "integer", nullable: false),
                    Cash = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    Reserved = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastResetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastProcessedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LedgerSequence = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeAccounts", x => x.Id);
                    table.CheckConstraint("CK_PracticeAccounts_Cash", "\"Reserved\" >= 0 AND \"Reserved\" <= \"Cash\"");
                });

            migrationBuilder.CreateTable(
                name: "PracticeRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AccountsProcessed = table.Column<int>(type: "integer", nullable: false),
                    AccountsSkipped = table.Column<int>(type: "integer", nullable: false),
                    AccountsFailed = table.Column<int>(type: "integer", nullable: false),
                    OrdersFilled = table.Column<int>(type: "integer", nullable: false),
                    OrdersUnfilled = table.Column<int>(type: "integer", nullable: false),
                    Expiries = table.Column<int>(type: "integer", nullable: false),
                    TimedOut = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PracticeDailyRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cycle = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Cash = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    PositionsValue = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    PositionsNotCurrent = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeDailyRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticeDailyRecords_PracticeAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "PracticeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PracticeLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cycle = table.Column<int>(type: "integer", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeLedgerEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticeLedgerEntries_PracticeAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "PracticeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PracticeOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cycle = table.Column<int>(type: "integer", nullable: false),
                    Action = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    LimitPrice = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    Reserve = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SessionCheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SessionOutcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DatesWithoutRow = table.Column<int>(type: "integer", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    FillPrice = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    Fee = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    ContractInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnderlyingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnderlyingSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnderlyingIsFund = table.Column<bool>(type: "boolean", nullable: false),
                    OptionSide = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Strike = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    ContractSize = table.Column<int>(type: "integer", nullable: false),
                    Expiry = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeOrders", x => x.Id);
                    table.CheckConstraint("CK_PracticeOrders_Action", "\"Action\" IN ('Buy', 'Sell')");
                    table.CheckConstraint("CK_PracticeOrders_Amounts", "\"Quantity\" > 0 AND \"LimitPrice\" > 0 AND \"Reserve\" >= 0");
                    table.CheckConstraint("CK_PracticeOrders_Status", "\"Status\" IN ('Pending', 'Filled', 'Unfilled', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_PracticeOrders_PracticeAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "PracticeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PracticePositions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cycle = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    ReservedQuantity = table.Column<int>(type: "integer", nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    OpenedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    LastBuyDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BoughtOnLastBuyDate = table.Column<int>(type: "integer", nullable: false),
                    LastPrice = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    LastPriceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExerciseRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DatesAwaitingPrice = table.Column<int>(type: "integer", nullable: false),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosingKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ContractInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnderlyingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnderlyingSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnderlyingIsFund = table.Column<bool>(type: "boolean", nullable: false),
                    OptionSide = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Strike = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    ContractSize = table.Column<int>(type: "integer", nullable: false),
                    Expiry = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticePositions", x => x.Id);
                    table.CheckConstraint("CK_PracticePositions_Amounts", "\"Quantity\" >= 0 AND \"Cost\" >= 0");
                    table.CheckConstraint("CK_PracticePositions_Reserved", "\"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"Quantity\"");
                    table.ForeignKey(
                        name: "FK_PracticePositions_PracticeAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "PracticeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PracticePositionEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PositionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Details = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticePositionEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticePositionEvents_PracticePositions_PositionId",
                        column: x => x.PositionId,
                        principalTable: "PracticePositions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAccounts_TenantId_ActorId",
                table: "PracticeAccounts",
                columns: new[] { "TenantId", "ActorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeDailyRecords_AccountId_Date",
                table: "PracticeDailyRecords",
                columns: new[] { "AccountId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeDailyRecords_Date",
                table: "PracticeDailyRecords",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeLedgerEntries_AccountId_Sequence",
                table: "PracticeLedgerEntries",
                columns: new[] { "AccountId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeLedgerEntries_Resets",
                table: "PracticeLedgerEntries",
                column: "CreatedAt",
                filter: "\"Kind\" = 'Reset'");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeOrders_AccountId_DecidedAt",
                table: "PracticeOrders",
                columns: new[] { "AccountId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeOrders_AccountId_IdempotencyKey",
                table: "PracticeOrders",
                columns: new[] { "AccountId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeOrders_Pending",
                table: "PracticeOrders",
                columns: new[] { "AccountId", "ContractInstrumentId", "Action" },
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeOrders_ToJudge",
                table: "PracticeOrders",
                columns: new[] { "TradingDate", "CreatedAt" },
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_PracticePositionEvents_PositionId_Date",
                table: "PracticePositionEvents",
                columns: new[] { "PositionId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_PracticePositions_Open",
                table: "PracticePositions",
                columns: new[] { "AccountId", "ContractInstrumentId" },
                unique: true,
                filter: "\"ClosedOn\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeRuns_StartedAt",
                table: "PracticeRuns",
                column: "StartedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PracticeDailyRecords");

            migrationBuilder.DropTable(
                name: "PracticeLedgerEntries");

            migrationBuilder.DropTable(
                name: "PracticeOrders");

            migrationBuilder.DropTable(
                name: "PracticePositionEvents");

            migrationBuilder.DropTable(
                name: "PracticeRuns");

            migrationBuilder.DropTable(
                name: "PracticePositions");

            migrationBuilder.DropTable(
                name: "PracticeAccounts");
        }
    }
}
