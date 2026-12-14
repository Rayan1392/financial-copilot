using System.Text;
using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>A question the helper answers with a curated text, without the model (change fixed-starter-answers).</summary>
public sealed record HelpFixedAnswer(string Question, string Answer, IReadOnlyList<string> PagePaths);

/// <summary>
/// Feature 194 change fixed-starter-answers: the single owner of the panel's starter questions and their curated
/// answers. A question that matches one of them (after <see cref="Key"/>) is answered at once, at no model cost, on
/// every channel. Link labels come from the corpus, so only page paths live here; a unit test keeps them known routes.
/// When the product changes (for example the Telegram connect steps or the purchase path), update these texts together
/// with the product guide (<c>ProductGuideContent</c>).
/// </summary>
public static class HelpFixedAnswers
{
    public static IReadOnlyList<HelpFixedAnswer> All { get; } =
    [
        new(
            "برای اختیار معامله (آپشن) کدام قسمت ساپیو بروم؟",
            "برای پرسیدن دربارهٔ اختیار معامله، به چت بروید و پرسشتان را بنویسید؛ مثلاً «اختیار معامله اخابر را نشان بده». " +
            "برای یادگیری مفاهیم اختیار معامله هم راهنمای آموزش را باز کنید.",
            ["/chat", "/options-guide"]),
        new(
            "چطور تلگرام را به حسابم وصل کنم؟",
            "۱. از منوی حساب، «اتصال به پیام‌رسان‌ها» را انتخاب کنید.\n" +
            "۲. در کارت تلگرام «اتصال به تلگرام» و سپس «باز کردن ربات تلگرام» را بزنید.\n" +
            "۳. در ربات ساپیو دکمهٔ «START» را بزنید.\n" +
            "بله را هم از همان صفحه وصل کنید؛ کد ۸ نویسه‌ای را برای بازوی ساپیو در بله بفرستید.",
            ["/messengers"]),
        new(
            "اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟",
            "هر پاسخ بسته به نوعش اعتبار هوش مصنوعی مصرف می‌کند؛ پاسخ‌های راهنما رایگان‌اند. " +
            "اعتبار باقی‌مانده را از منوی حساب، کنار «اعتبار هوش مصنوعی» ببینید.\n" +
            "برای خرید اشتراک:\n" +
            "۱. به صفحهٔ ساپیو در سایت تحلیل‌اپ (tahlilapp.com/sapio) بروید.\n" +
            "۲. در بخش «پلن‌ها و قیمت» پلن مناسب را انتخاب کنید.\n" +
            "۳. پرداخت را کامل کنید.\n" +
            "۴. با همان حساب تحلیل‌اپ وارد ساپیو شوید.\n" +
            TahlilAppPurchase.PlansLine,
            [TahlilAppPurchase.PlansUrl, "/profile"])
    ];

    /// <summary>The starter chips of the panel, in order.</summary>
    public static IReadOnlyList<string> Starters { get; } = All.Select(answer => answer.Question).ToArray();

    private static readonly Dictionary<string, HelpFixedAnswer> ByKey =
        All.ToDictionary(answer => Key(answer.Question), StringComparer.Ordinal);

    /// <summary>The curated answer of <paramref name="question"/>, or null when it is not exactly a starter question.</summary>
    public static HelpFixedAnswer? Match(HelpQuestion question) => ByKey.GetValueOrDefault(Key(question.Text));

    /// <summary>
    /// The matching key: Arabic ي/ك/ى as Persian ی/ک, ZWNJ and every run of white space as one space, a trailing
    /// «؟», «?», «.» or «!» dropped. Nothing else is forgiven: a paraphrase goes to the model.
    /// </summary>
    public static string Key(string text)
    {
        var key = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text)
        {
            var mapped = character switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                '‌' => ' ',
                _ => character
            };
            if (char.IsWhiteSpace(mapped))
            {
                space = key.Length > 0;
                continue;
            }

            if (space)
            {
                key.Append(' ');
                space = false;
            }

            key.Append(mapped);
        }

        while (key.Length > 0 && key[key.Length - 1] is '؟' or '?' or '.' or '!' or ' ')
            key.Length--;
        return key.ToString();
    }
}
