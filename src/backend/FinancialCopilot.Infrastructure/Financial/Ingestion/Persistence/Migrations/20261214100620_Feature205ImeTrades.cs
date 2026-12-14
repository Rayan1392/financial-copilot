using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature205ImeTrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ImeBackfillMonths",
                columns: table => new
                {
                    YearMonth = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastRunId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastImportRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RowsReceived = table.Column<int>(type: "integer", nullable: false),
                    RowsInserted = table.Column<int>(type: "integer", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeBackfillMonths", x => x.YearMonth);
                });

            migrationBuilder.CreateTable(
                name: "ImeBackfillRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FromYearMonth = table.Column<int>(type: "integer", nullable: false),
                    ToYearMonth = table.Column<int>(type: "integer", nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetryAfter = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RowsInserted = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeBackfillRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImeImportRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TehranStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    HttpStatus = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    RowsReceived = table.Column<int>(type: "integer", nullable: false),
                    RowsRejected = table.Column<int>(type: "integer", nullable: false),
                    RowsInserted = table.Column<int>(type: "integer", nullable: false),
                    RowsExisting = table.Column<int>(type: "integer", nullable: false),
                    MappedRows = table.Column<int>(type: "integer", nullable: false),
                    UnmappedRows = table.Column<int>(type: "integer", nullable: false),
                    ConflictRows = table.Column<int>(type: "integer", nullable: false),
                    MismatchRows = table.Column<int>(type: "integer", nullable: false),
                    NewProducers = table.Column<int>(type: "integer", nullable: false),
                    NewConflicts = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RawBodyGzip = table.Column<byte[]>(type: "bytea", nullable: true),
                    RawBodyBytes = table.Column<long>(type: "bigint", nullable: true),
                    RawBodySha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RawBodyPurgedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeImportRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImeProducers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProducerCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProducerName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    NormalizedProducerName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LastObservedSymbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FirstSeenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeProducers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImeProducerCompanyMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ImeProducerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    MappingStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MappingSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    MappedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    MappedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeProducerCompanyMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImeProducerCompanyMappings_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImeProducerCompanyMappings_ImeProducers_ImeProducerId",
                        column: x => x.ImeProducerId,
                        principalTable: "ImeProducers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImeProducerNames",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ImeProducerId = table.Column<Guid>(type: "uuid", nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SourceName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Accepted = table.Column<bool>(type: "boolean", nullable: false),
                    FirstSeenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeProducerNames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImeProducerNames_ImeProducers_ImeProducerId",
                        column: x => x.ImeProducerId,
                        principalTable: "ImeProducers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ImeProducerReviews",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ImeProducerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Actor = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AcceptedNames = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeProducerReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImeProducerReviews_ImeProducers_ImeProducerId",
                        column: x => x.ImeProducerId,
                        principalTable: "ImeProducers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImeTrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TradeDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SourceFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    GoodsName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Symbol = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProducerName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ContractType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MinPrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Price = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    MaxPrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Arze = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    ArzeBasePrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    ArzeMinPrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Taghaza = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    TaghazaVoroudi = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    TaghazaMaxPrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    TotalPrice = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Date = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    DeliveryDate = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Warehouse = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ArzehKonandeh = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    SettlementDate = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Category = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    XTalarReportPk = table.Column<long>(type: "bigint", nullable: true),
                    BArzehRadifTarSarresid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CBrokerSpcName = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ModeDescription = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MethodDescription = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MinPrice1 = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Price1 = table.Column<decimal>(type: "numeric(28,6)", precision: 28, scale: 6, nullable: true),
                    Currency = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Unit = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ArzehPk = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Talar = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PacketName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Tasvieh = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ProducerCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    PriceTotalMismatch = table.Column<bool>(type: "boolean", nullable: false),
                    ImeProducerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedCompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    MappingResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    InsertedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImeTrades", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImeTrades_Companies_ResolvedCompanyId",
                        column: x => x.ResolvedCompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImeTrades_ImeImportRequests_ImportRequestId",
                        column: x => x.ImportRequestId,
                        principalTable: "ImeImportRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImeTrades_ImeProducers_ImeProducerId",
                        column: x => x.ImeProducerId,
                        principalTable: "ImeProducers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ImeBackfillRuns_Status",
                table: "ImeBackfillRuns",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ImeImportRequests_Kind_TehranStartDate",
                table: "ImeImportRequests",
                columns: new[] { "Kind", "TehranStartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ImeImportRequests_StartedAt",
                table: "ImeImportRequests",
                column: "StartedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducerCompanyMappings_CompanyId",
                table: "ImeProducerCompanyMappings",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducerCompanyMappings_ImeProducerId",
                table: "ImeProducerCompanyMappings",
                column: "ImeProducerId",
                unique: true,
                filter: "\"IsActive\"");

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducerNames_ImeProducerId_NormalizedName",
                table: "ImeProducerNames",
                columns: new[] { "ImeProducerId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducerReviews_ImeProducerId_ReviewedAtUtc",
                table: "ImeProducerReviews",
                columns: new[] { "ImeProducerId", "ReviewedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducers_ProducerCode",
                table: "ImeProducers",
                column: "ProducerCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImeProducers_Status",
                table: "ImeProducers",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ImeTrades_ImeProducerId_TradeDate",
                table: "ImeTrades",
                columns: new[] { "ImeProducerId", "TradeDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ImeTrades_ImportRequestId",
                table: "ImeTrades",
                column: "ImportRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ImeTrades_ResolvedCompanyId_TradeDate",
                table: "ImeTrades",
                columns: new[] { "ResolvedCompanyId", "TradeDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ImeTrades_SourceFingerprint",
                table: "ImeTrades",
                column: "SourceFingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImeTrades_TradeDate",
                table: "ImeTrades",
                column: "TradeDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImeBackfillMonths");

            migrationBuilder.DropTable(
                name: "ImeBackfillRuns");

            migrationBuilder.DropTable(
                name: "ImeProducerCompanyMappings");

            migrationBuilder.DropTable(
                name: "ImeProducerNames");

            migrationBuilder.DropTable(
                name: "ImeProducerReviews");

            migrationBuilder.DropTable(
                name: "ImeTrades");

            migrationBuilder.DropTable(
                name: "ImeImportRequests");

            migrationBuilder.DropTable(
                name: "ImeProducers");
        }
    }
}
