using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence.Migrations
{
    /// <summary>
    /// BUG-127: data only. Forgets the stored stop point of the all-funds Codal walk once, so the first run after this
    /// release walks its whole window again and reopens the umbrella letters whose workbooks were left as
    /// «صندوق تشخیص داده نشد». Letters already stored send no request (skip policy). Down: nothing to restore.
    /// </summary>
    public partial class Change179CodalSubfundStopPointReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "FundPortfolioCodalFetchRuns"
                SET "StopPointPublishedKey" = NULL, "StopPointCoversFromMonth" = NULL
                WHERE "StopPointPublishedKey" IS NOT NULL OR "StopPointCoversFromMonth" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
