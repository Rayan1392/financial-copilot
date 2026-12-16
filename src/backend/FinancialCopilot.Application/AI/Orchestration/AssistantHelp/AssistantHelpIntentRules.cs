using System.Text;
using System.Text.RegularExpressions;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>What a whole-message help phrase asks for.</summary>
public enum AssistantHelpIntent
{
    None,
    Greeting,
    Introduction,

    /// <summary>
    /// Change «capability-questions»: "what can I ask / what can you do" in any listed wording; answered with the
    /// question list.
    /// </summary>
    CapabilityQuestion
}

/// <summary>
/// Decides whether a whole message is a greeting, a request to introduce the assistant, or a question about what can
/// be asked. Greetings and introductions match exactly on a compact key, so a greeting joined to a real question never
/// matches. "What can I ask" questions match a small grammar whose every word comes from a closed list: a market word
/// or a symbol is never in those lists, so a real question never matches.
/// </summary>
public static class AssistantHelpIntentRules
{
    public const int MaxMessageLength = 80;

    private static readonly HashSet<string> Greetings = Keys(
        "سلام", "سلام علیکم", "درود", "درود بر شما", "وقت بخیر", "وقت به خیر", "روز بخیر", "صبح بخیر", "ظهر بخیر", "عصر بخیر",
        "سلام وقت بخیر", "سلام صبح بخیر", "سلام روز بخیر", "سلام خسته نباشید", "خسته نباشید", "سلام خوبی", "سلام چطوری",
        "سلام ساپیو", "سلام دستیار", "hi", "hello", "hey");

    private static readonly HashSet<string> Introductions = Keys(
        "خودت را معرفی کن", "خودت رو معرفی کن", "خودتو معرفی کن",
        "خودت را معرفی کن و بگو چه کارهایی بلدی", "خودت رو معرفی کن و بگو چه کارهایی بلدی", "خودتو معرفی کن و بگو چه کارهایی بلدی",
        "خودت را معرفی کن و بگو چه کارهایی میتوانی انجام بدهی",
        "خودت را معرفی کن و بگو چیکار میکنی", "خودت رو معرفی کن و بگو چیکار میکنی", "خودتو معرفی کن و بگو چیکار میکنی",
        "خودت را معرفی کن و بگو چیکار میتونی بکنی", "خودت رو معرفی کن و بگو چیکار میتونی بکنی", "خودتو معرفی کن و بگو چیکار میتونی بکنی",
        "کی هستی", "تو کی هستی", "تو چی هستی", "شما کی هستید",
        "who are you", "introduce yourself");

    // Change «capability-questions»: the "what can you do" wordings answer with the question list.
    private static readonly HashSet<string> CapabilityPhrases = Keys(
        "چیکار میکنی", "چکار میکنی", "چه کار میکنی", "چیکار میتونی بکنی", "چکار میتونی بکنی", "چه کاری میتونی بکنی",
        "چه کارهایی میتونی بکنی", "چه کارهایی میتوانی انجام بدهی", "چه کارهایی بلدی", "چه کارایی بلدی", "چی بلدی", "چیکار بلدی",
        "what can you do", "what do you do",
        "چی میتونم بپرسم", "چی میتوانم بپرسم", "چی میشه پرسید", "چی میشه بپرسم", "چی بپرسم", "چی رو بپرسم", "چی را بپرسم",
        "چه چیزی میتونم بپرسم", "چه چیزی میتوانم بپرسم", "چه سوالی میتونم بپرسم", "چه سوالی میتوانم بپرسم", "چه سوالی بپرسم",
        "چه سوالایی میتونم بپرسم", "چه سوالهایی میتونم بپرسم", "چه سوالاتی میتونم بپرسم", "چه سوالاتی میشه پرسید",
        "از تو چی میتونم بپرسم", "ازت چی میتونم بپرسم", "ازت چی بپرسم", "از شما چی میتونم بپرسم", "از شما چه سوالی میتونم بپرسم",
        "درباره چی میتونم بپرسم", "راجع به چی میتونم بپرسم", "راهنما", "راهنمایی", "help",
        "what can i ask", "what can i ask you", "what should i ask",
        // The app's own catalog headline and title (Feature 183), and list requests.
        "الان به چه پرسش‌هایی پاسخ می‌دهم", "پرسش‌هایی که الان پاسخ می‌دهم", "پرسش‌هایی که پاسخ می‌دهی",
        "فهرست پرسش‌ها", "فهرست سوالات", "فهرست سوال‌ها", "لیست سوالات", "لیست سوال‌ها", "لیست پرسش‌ها",
        "همه پرسش‌ها", "همه‌ی پرسش‌ها", "همه سوالات", "نمونه سوال", "نمونه سوالات", "سوالات نمونه", "پرسش‌های نمونه",
        "نمونه پرسش", "چند نمونه سوال", "یک نمونه سوال", "مثال بزن", "چند مثال بزن", "یه مثال بزن");

    private static readonly HashSet<string> LeadingWords = Words("سلام", "درود", "خب", "خوب", "پس", "باشه", "ببخشید", "لطفا", "لطفاً");

    // Only the introduction pattern tolerates this adverb.
    private static readonly HashSet<string> IntroductionAdverbs = Words("کامل", "کاملا", "کاملاً");

    // ---- The "what can I ask" grammar, on the compact form (no spaces, no zero-width joiners). ----

    // Words that may stand before, between or after the parts: greetings, fillers, the user and the assistant.
    private const string Filler =
        "سلام|درود|خب|خوب|پس|باشه|ببخشید|لطفا|ساپیو|دستیار|من|تو|شما|ازت|ازتون|ازتو|ازشما|ازساپیو|اینجا|الان|حالا|" +
        "دقیقا|اصلا|دیگه|دیگر|میشه|میشود|میتونم|میتوانم|میتونیم|میتوانیم|بگو|بگید|بگین|بهم|بهمون|رو|را|وقتبخیر|وقتبهخیر|خستهنباشید|روزبخیر|صبحبخیر";

    private const string Preposition = "به|درباره|دربارهی|راجعبه|راجب|درمورد|درباب|ازچه";

    private const string QuestionWord = "چی|چه|چیا|چیها|چ|کدوم|کدام|کدوما|کدامها|کدومها|چهجور|چهنوع|چجور|چهجوری";

    // Never a market word: «سهم», «نماد», «صندوق», «شرکت», «بازار» … are left out on purpose.
    private const string Noun =
        "سوال|سوالی|سوالا|سوالها|سوالهایی|سوالایی|سوالای|سوالات|سوالاتی|پرسش|پرسشی|پرسشها|پرسشهایی|پرسشا|پرسشای|پرسشایی|" +
        "چیزی|چیز|چیزها|چیزهایی|چیزایی|کار|کاری|کارها|کارهایی|کارایی|" +
        "موضوع|موضوعی|موضوعات|موضوعاتی|موضوعهایی|موضوعایی|زمینه|زمینهای|زمینههایی|حوزه|حوزهای|حوزههایی|" +
        "امکانات|امکاناتی|قابلیت|قابلیتی|قابلیتها|قابلیتهایی|خدمات|خدماتی|اطلاعات|اطلاعاتی|کمک|کمکی|" +
        "تحلیل|تحلیلی|تحلیلها|تحلیلهایی|گزارش|گزارشی|گزارشها|گزارشهایی";

    private const string Modal = "میتونی|میتوانی|میتونید|میتوانید|میتونین";

    private const string Verb =
        // Asking.
        "بپرسم|بپرسیم|میتونمبپرسم|میتوانمبپرسم|میتونیمبپرسیم|میتوانیمبپرسیم|بایدبپرسم|پرسید|سوالکنم|سوالکرد|سوالبپرسم|" +
        "میپرسن|بپرسن|میپرسند|بپرسند|" +
        // Knowing and doing.
        "بلدی|بلدید|بلدین|میدونی|میدانی|میدونید|میدانید|میتونی|میتوانی|میتونید|میتوانید|میتونین|میکنی|میکنید|میکنین|" +
        "انجاممیدی|انجاممیدهی|انجاممیدید|انجاممیدهید|ازتبرمیاد|ازدستتبرمیاد|" +
        // Answering.
        "جوابمیدی|جوابمیدهی|جوابمیدین|جوابمیدید|جوابمیدهید|جوابمیدم|جوابمیدهم|" +
        "پاسخمیدی|پاسخمیدهی|پاسخمیدین|پاسخمیدید|پاسخمیدهید|پاسخمیدم|پاسخمیدهم|" +
        "پاسخدادهمیشود|پاسخدادهمیشه|جوابدادهمیشه|جوابدادهمیشود|پشتیبانیمیکنی|پشتیبانیمیکنید|پشتیبانیمیشه|پشتیبانیمیشود|" +
        "میدی|میدهی|میدین|میدید|میدهید|ارائهمیدی|ارائهمیدهی|ارائهمیدهید|" +
        // Having.
        "داری|دارید|دارین|" +
        // Can + do / answer.
        "(?:" + Modal + ")(?:جواببدی|جواببدهی|جواببدین|جواببدهید|پاسخبدی|پاسخبدهی|پاسخبدین|پاسخبدهید|" +
        "انجامبدی|انجامبدهی|انجامبدین|انجامبدهید|بکنی|بکنید|بکنین|کمککنی|کمکبکنی|بدی|بدهی|ارائهبدی|ارائهبدهی)";

    // Third-person verbs need the assistant named: «ساپیو به چه سوالاتی جواب میده».
    private const string ThirdPersonVerb =
        "بلده|میدونه|میتونه|میکنه|جوابمیده|جوابمیدهد|پاسخمیده|پاسخمیدهد|داره|دارد|ارائهمیده|ارائهمیدهد|" +
        "پشتیبانیمیکنه|پشتیبانیمیکند|میتونهجواببده|میتواندپاسخبدهد|میتونهپاسخبده";

    private static readonly Regex Grammar = Build(Verb);
    private static readonly Regex ThirdPersonGrammar = Build(ThirdPersonVerb);
    private static readonly Regex NamesTheAssistant = new("ساپیو|دستیار", RegexOptions.CultureInvariant);

    public static bool IsMatch(string? message) => Classify(message) != AssistantHelpIntent.None;

    public static AssistantHelpIntent Classify(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return AssistantHelpIntent.None;

        var words = Tokens(message);
        if (Greetings.Contains(Compact(words)))
            return AssistantHelpIntent.Greeting;

        var remaining = words.SkipWhile(LeadingWords.Contains).ToArray();
        if (remaining.Length == 0)
            return AssistantHelpIntent.None;

        if (Introductions.Contains(Compact(remaining.Where(word => !IntroductionAdverbs.Contains(word)))))
            return AssistantHelpIntent.Introduction;

        var compact = Compact(remaining);
        if (CapabilityPhrases.Contains(compact) || Grammar.IsMatch(compact) ||
            (NamesTheAssistant.IsMatch(Compact(words)) && ThirdPersonGrammar.IsMatch(compact)))
            return AssistantHelpIntent.CapabilityQuestion;

        return AssistantHelpIntent.None;
    }

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(AssistantHelpCapability.Code, "whole-message-help-phrase", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            AiDialogueOutcomePolicy.DetectReplyLanguage(message),
            [new CapabilityCandidate(AssistantHelpCapability.Code, registryVersion, confidence, [evidence])],
            [],
            [],
            null,
            null,
            null,
            [],
            [],
            confidence,
            [evidence],
            registryVersion,
            InterpretationConfidencePolicy.Band(confidence));
    }

    private static Regex Build(string verb) => new(
        $"^(?:{Filler})*(?:{Preposition})?(?:{Filler})*(?:{QuestionWord})(?:{Noun})?(?:{Filler})*(?:{verb})(?:{Filler})*$",
        RegexOptions.CultureInvariant);

    private static string[] Tokens(string text) =>
        QueryNormalization.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // Hamza seat, Arabic diacritics and «ۀ»'s hamza are dropped, so «سؤال», «سئوال», «سوال» and «دربارهٔ» compare equal.
    private static string Compact(IEnumerable<string> words)
    {
        var builder = new StringBuilder();
        foreach (var character in string.Concat(words))
        {
            switch (character)
            {
                case 'ؤ':
                    builder.Append('و');
                    break;
                case 'أ' or 'إ':
                    builder.Append('ا');
                    break;
                case 'ئ' when builder.Length > 0 && builder[^1] == 'س':
                    break;
                case >= 'ً' and <= 'ٟ':
                case 'ٰ':
                    break;
                case 'ۀ':
                    builder.Append('ه');
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        return builder.ToString();
    }

    private static HashSet<string> Keys(params string[] phrases) =>
        phrases.Select(phrase => Compact(Tokens(phrase))).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Words(params string[] words) =>
        words.Select(QueryNormalization.Normalize).ToHashSet(StringComparer.Ordinal);
}
