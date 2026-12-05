using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <summary>
    /// BUG-110: a rebuild revision («بازخوانی کامل») reuses the workbook of the revision it supersedes, so the file hash
    /// is unique among active reports only. Codal items the old reader refused («ImportRefused», e.g. the «ریال» unit
    /// row) are unsettled once, so the next «دریافت از کدال» run reads them again with the new reader.
    /// Down restores the unconditional index and fails while two revisions share a file (delete the rebuilt one first).
    /// </summary>
    public partial class Change179MultiSheetRebuild : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FundPortfolioReports_ProviderName_FileSha256",
                table: "FundPortfolioReports");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioReports_ProviderName_FileSha256",
                table: "FundPortfolioReports",
                columns: new[] { "ProviderName", "FileSha256" },
                unique: true,
                filter: "\"IsActive\"");

            migrationBuilder.Sql(
                "UPDATE \"FundPortfolioCodalFetchItems\" SET \"IsSettled\" = FALSE WHERE \"Outcome\" = 'ImportRefused' AND \"IsSettled\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FundPortfolioReports_ProviderName_FileSha256",
                table: "FundPortfolioReports");

            migrationBuilder.CreateIndex(
                name: "IX_FundPortfolioReports_ProviderName_FileSha256",
                table: "FundPortfolioReports",
                columns: new[] { "ProviderName", "FileSha256" },
                unique: true);
        }
    }
}
