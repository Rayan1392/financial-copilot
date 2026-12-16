using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinancialCopilot.Infrastructure.Conversations.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feature213ConversationKind : Migration
    {
        /// <summary>
        /// Feature 213 FR-20: the F121 greeting, introduction and "what can I ask" phrases as they stood on 2026-12-16,
        /// compacted like <see cref="CompactTitle"/> (lower case, Arabic yeh/kaf as Persian, no spaces, zero-width
        /// joiners or punctuation). Frozen here on purpose: a migration must not change when the rules change.
        /// </summary>
        private const string HelpPhrases = """
                'hello', 'help', 'hey', 'hi', 'introduceyourself', 'whatcaniask',
                'whatcaniaskyou', 'whatcanyoudo', 'whatdoyoudo', 'whatshouldiask', 'whoareyou', 'ازتوچیمیتونمبپرسم',
                'ازتچیبپرسم', 'ازتچیمیتونمبپرسم', 'ازشماچهسوالیمیتونمبپرسم', 'ازشماچیمیتونمبپرسم', 'الانبهچهپرسشهاییپاسخمیدهم', 'توچیهستی',
                'توکیهستی', 'خستهنباشید', 'خودترامعرفیکن', 'خودترامعرفیکنوبگوچهکارهاییبلدی', 'خودترامعرفیکنوبگوچهکارهاییمیتوانیانجامبدهی', 'خودترامعرفیکنوبگوچیکارمیتونیبکنی',
                'خودترامعرفیکنوبگوچیکارمیکنی', 'خودترومعرفیکن', 'خودترومعرفیکنوبگوچهکارهاییبلدی', 'خودترومعرفیکنوبگوچیکارمیتونیبکنی', 'خودترومعرفیکنوبگوچیکارمیکنی', 'خودتومعرفیکن',
                'خودتومعرفیکنوبگوچهکارهاییبلدی', 'خودتومعرفیکنوبگوچیکارمیتونیبکنی', 'خودتومعرفیکنوبگوچیکارمیکنی', 'دربارهچیمیتونمبپرسم', 'درود', 'درودبرشما',
                'راجعبهچیمیتونمبپرسم', 'راهنما', 'راهنمایی', 'روزبخیر', 'سلام', 'سلامخستهنباشید',
                'سلامخوبی', 'سلامدستیار', 'سلامروزبخیر', 'سلامساپیو', 'سلامصبحبخیر', 'سلامعلیکم',
                'سلاموقتبخیر', 'سلامچطوری', 'سوالاتنمونه', 'شماکیهستید', 'صبحبخیر', 'ظهربخیر',
                'عصربخیر', 'فهرستسوالات', 'فهرستسوالها', 'فهرستپرسشها', 'لیستسوالات', 'لیستسوالها',
                'لیستپرسشها', 'مثالبزن', 'نمونهسوال', 'نمونهسوالات', 'نمونهپرسش', 'همهسوالات',
                'همهپرسشها', 'همهیپرسشها', 'وقتبخیر', 'وقتبهخیر', 'پرسشهاینمونه', 'پرسشهاییکهالانپاسخمیدهم',
                'پرسشهاییکهپاسخمیدهی', 'چندمثالبزن', 'چندنمونهسوال', 'چهسوالاتیمیتونمبپرسم', 'چهسوالاتیمیشهپرسید', 'چهسوالاییمیتونمبپرسم',
                'چهسوالهاییمیتونمبپرسم', 'چهسوالیبپرسم', 'چهسوالیمیتوانمبپرسم', 'چهسوالیمیتونمبپرسم', 'چهچیزیمیتوانمبپرسم', 'چهچیزیمیتونمبپرسم',
                'چهکاراییبلدی', 'چهکارمیکنی', 'چهکارهاییبلدی', 'چهکارهاییمیتوانیانجامبدهی', 'چهکارهاییمیتونیبکنی', 'چهکاریمیتونیبکنی',
                'چکارمیتونیبکنی', 'چکارمیکنی', 'چیبلدی', 'چیبپرسم', 'چیرابپرسم', 'چیروبپرسم',
                'چیمیتوانمبپرسم', 'چیمیتونمبپرسم', 'چیمیشهبپرسم', 'چیمیشهپرسید', 'چیکاربلدی', 'چیکارمیتونیبکنی',
                'چیکارمیکنی', 'کیهستی', 'یهمثالبزن', 'یکنمونهسوال'
            """;

        /// <summary>The SQL that compacts a stored title the same way.</summary>
        private const string CompactTitle =
            "regexp_replace(translate(lower(\"Title\"), 'يك', 'یک'), '[[:space:]\u200c؟?!.،,]', '', 'g')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSubstantive",
                table: "Conversations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Conversations",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            // Data step (OQ-578): an old conversation that is only a greeting or a "what can I ask" exchange leaves
            // the list. Only titles that are exactly such a phrase, with at most one exchange, are touched. The
            // dry-run count is the same WHERE clause in a SELECT COUNT(*) (see the PR description).
            migrationBuilder.Sql($"""
                UPDATE "Conversations"
                SET "IsSubstantive" = false, "Kind" = 'Help'
                WHERE "MessageCount" <= 2
                  AND {CompactTitle} = ANY (ARRAY[
                {HelpPhrases}
                ]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSubstantive",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Conversations");
        }
    }
}
