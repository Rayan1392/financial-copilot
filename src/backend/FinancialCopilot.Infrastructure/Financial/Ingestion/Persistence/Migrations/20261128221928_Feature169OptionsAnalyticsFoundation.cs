using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature169OptionsAnalyticsFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PriceFirst",
                table: "DailyInstrumentTrades",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PriceMax",
                table: "DailyInstrumentTrades",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PriceMin",
                table: "DailyInstrumentTrades",
                type: "numeric",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InstrumentTradingStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LowerLimit = table.Column<decimal>(type: "numeric", nullable: true),
                    UpperLimit = table.Column<decimal>(type: "numeric", nullable: true),
                    BandDate = table.Column<DateOnly>(type: "date", nullable: true),
                    StatusCode = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    StatusSince = table.Column<DateOnly>(type: "date", nullable: true),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentTradingStates", x => x.Id);
                    table.CheckConstraint("CK_InstrumentTradingStates_Band", "\"LowerLimit\" IS NULL OR \"UpperLimit\" IS NULL OR (\"LowerLimit\" > 0 AND \"UpperLimit\" >= \"LowerLimit\")");
                    table.ForeignKey(
                        name: "FK_InstrumentTradingStates_TradingInstruments_TradingInstrumen~",
                        column: x => x.TradingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OptionContractTermChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    OldStrikePrice = table.Column<decimal>(type: "numeric", nullable: false),
                    NewStrikePrice = table.Column<decimal>(type: "numeric", nullable: false),
                    OldContractSize = table.Column<int>(type: "integer", nullable: false),
                    NewContractSize = table.Column<int>(type: "integer", nullable: false),
                    OldExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NewExpiryDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptionContractTermChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OptionContractTermChanges_TradingInstruments_TradingInstrum~",
                        column: x => x.TradingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PriceAdjustmentEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Flow = table.Column<short>(type: "smallint", nullable: false),
                    InsCode = table.Column<long>(type: "bigint", nullable: false),
                    TradingInstrumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    GroupOrdinal = table.Column<int>(type: "integer", nullable: false),
                    ExDate = table.Column<DateOnly>(type: "date", nullable: true),
                    AdjustedPrice = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    UnadjustedPrice = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    Factor = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    SupersedesId = table.Column<Guid>(type: "uuid", nullable: true),
                    VerificationNote = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceAdjustmentEvents", x => x.Id);
                    table.CheckConstraint("CK_PriceAdjustmentEvents_Revision", "\"Revision\" >= 1 AND \"GroupOrdinal\" >= 0");
                    table.CheckConstraint("CK_PriceAdjustmentEvents_Status", "\"Status\" IN ('Pending', 'Verified', 'PartiallyVerified', 'Unverified', 'Mismatch', 'Conflict', 'Rejected', 'Superseded', 'MissingFromSource')");
                    table.ForeignKey(
                        name: "FK_PriceAdjustmentEvents_TradingInstruments_TradingInstrumentId",
                        column: x => x.TradingInstrumentId,
                        principalTable: "TradingInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "RiskFreeRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    AnnualEffectiveRate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    Source = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SetBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskFreeRates", x => x.Id);
                    table.CheckConstraint("CK_RiskFreeRates_Rate", "\"AnnualEffectiveRate\" >= 0 AND \"AnnualEffectiveRate\" <= 2");
                });

            migrationBuilder.InsertData(
                table: "RiskFreeRates",
                columns: new[] { "Id", "AnnualEffectiveRate", "CreatedAt", "EffectiveFrom", "Note", "SetBy", "Source" },
                values: new object[] { new Guid("5b0f4d0e-3c55-4f0e-9a52-169000000001"), 0.415m, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new DateOnly(2026, 11, 28), "Initial value, as configured for Feature 168.", "seed", "OQ-178 fixed-income fund yield" });

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentTradingStates_TradingDate",
                table: "InstrumentTradingStates",
                column: "TradingDate");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentTradingStates_TradingInstrumentId_TradingDate",
                table: "InstrumentTradingStates",
                columns: new[] { "TradingInstrumentId", "TradingDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OptionContractTermChanges_TradingInstrumentId_ObservedAt",
                table: "OptionContractTermChanges",
                columns: new[] { "TradingInstrumentId", "ObservedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceAdjustmentEvents_Source_Flow_InsCode_SourceDate_GroupO~",
                table: "PriceAdjustmentEvents",
                columns: new[] { "Source", "Flow", "InsCode", "SourceDate", "GroupOrdinal", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PriceAdjustmentEvents_Status",
                table: "PriceAdjustmentEvents",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_PriceAdjustmentEvents_TradingInstrumentId_ExDate",
                table: "PriceAdjustmentEvents",
                columns: new[] { "TradingInstrumentId", "ExDate" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskFreeRates_EffectiveFrom_CreatedAt",
                table: "RiskFreeRates",
                columns: new[] { "EffectiveFrom", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstrumentTradingStates");

            migrationBuilder.DropTable(
                name: "OptionContractTermChanges");

            migrationBuilder.DropTable(
                name: "PriceAdjustmentEvents");

            migrationBuilder.DropTable(
                name: "RiskFreeRates");

            migrationBuilder.DropColumn(
                name: "PriceFirst",
                table: "DailyInstrumentTrades");

            migrationBuilder.DropColumn(
                name: "PriceMax",
                table: "DailyInstrumentTrades");

            migrationBuilder.DropColumn(
                name: "PriceMin",
                table: "DailyInstrumentTrades");
        }
    }
}
