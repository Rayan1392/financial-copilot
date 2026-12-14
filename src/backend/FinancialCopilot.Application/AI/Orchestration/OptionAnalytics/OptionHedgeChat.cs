using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.Domain.Financial.Services;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>The unit a money value was written in; <see cref="None"/> is asked once, free (OQ-403).</summary>
public enum OptionHedgeMoneyUnit
{
    None,
    Rial,
    Toman
}

/// <summary>A money value as written in chat.</summary>
public sealed record OptionHedgeMoney(decimal Value, OptionHedgeMoneyUnit Unit)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Whole rial, or null while the unit is unknown or the value is out of range.</summary>
    public long? Rial => Unit switch
    {
        OptionHedgeMoneyUnit.Rial => Whole(Value),
        OptionHedgeMoneyUnit.Toman => Whole(Value * 10),
        _ => null
    };

    /// <summary>The value as written, whole (for a unitless price read by the use case).</summary>
    public long? Written => Whole(Value);

    public string Code => Value.ToString(Invariant) + ":" + Unit switch
    {
        OptionHedgeMoneyUnit.Rial => "r",
        OptionHedgeMoneyUnit.Toman => "t",
        _ => "n"
    };

    public static OptionHedgeMoney? Parse(string text)
    {
        var separator = text.LastIndexOf(':');
        if (separator <= 0 ||
            !decimal.TryParse(text[..separator], NumberStyles.AllowDecimalPoint, Invariant, out var value) || value <= 0)
            return null;
        OptionHedgeMoneyUnit? unit = text[(separator + 1)..] switch
        {
            "r" => OptionHedgeMoneyUnit.Rial,
            "t" => OptionHedgeMoneyUnit.Toman,
            "n" => OptionHedgeMoneyUnit.None,
            _ => null
        };
        return unit is { } known ? new OptionHedgeMoney(value, known) : null;
    }

    private static long? Whole(decimal value) =>
        value is > 0 and < 1e15m ? (long)Math.Round(value, MidpointRounding.AwayFromZero) : null;
}

/// <summary>
/// The inputs of a hedge question (Feature 188 part B) as they travel in the task state (metricSet slot), so a
/// follow-up («با بودجهٔ ۵ میلیون تومان»، «فقط سررسید اسفند»، the answer to the holding question) keeps the rest.
/// <see cref="Problem"/> is set when the message held a number the rules could not place.
/// </summary>
public sealed record OptionHedgeSpec(
    long? Shares = null,
    OptionHedgeMoney? Amount = null,
    OptionHedgeAmountReading? Reading = null,
    OptionHedgeMoney? EntryPrice = null,
    OptionHedgeMoney? Budget = null,
    decimal? LossPercent = null,
    OptionHedgeMoney? LossAmount = null,
    HedgeBaseline? LossBaseline = null,
    IReadOnlyList<int>? ExpiryMonths = null,
    OptionHedgeMoneyUnit? UnitAnswer = null,
    bool SharesAnswer = false,
    string? Problem = null)
{
    public const string UnplacedNumberProblem = "unplaced_number";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public bool HasHolding => Shares is not null || Amount is not null;

    /// <summary>True when the message carried anything a hedge follow-up can use.</summary>
    public bool IsEmpty =>
        !HasHolding && Reading is null && EntryPrice is null && Budget is null && LossPercent is null && LossAmount is null &&
        ExpiryMonths is not { Count: > 0 } && UnitAnswer is null && !SharesAnswer && Problem is null;

    /// <summary>«sh=1875000;ep=1400:r;bud=5000000:t;em=12»; empty parts are left out.</summary>
    public string SlotParts => string.Join(';', new[]
    {
        Shares is { } shares ? "sh=" + shares.ToString(Invariant) : null,
        Amount is { } amount ? "amt=" + amount.Code : null,
        Reading is { } reading ? "rd=" + (reading == OptionHedgeAmountReading.AcquisitionCost ? "ac" : "mv") : null,
        EntryPrice is { } entry ? "ep=" + entry.Code : null,
        Budget is { } budget ? "bud=" + budget.Code : null,
        LossPercent is { } percent ? "lp=" + percent.ToString(Invariant) : null,
        LossAmount is { } lossAmount ? "la=" + lossAmount.Code : null,
        LossBaseline is { } baseline ? "lb=" + (baseline == HedgeBaseline.Entry ? "entry" : "current") : null,
        ExpiryMonths is { Count: > 0 } months ? "em=" + string.Join('|', months.Select(month => month.ToString(Invariant))) : null,
        Problem is { Length: > 0 } problem ? "err=" + problem : null
    }.Where(part => part is not null));

    /// <summary>Reads the hedge parts of a slot; unknown keys and malformed values are ignored.</summary>
    public static OptionHedgeSpec Parse(string? slot)
    {
        var spec = new OptionHedgeSpec();
        foreach (var part in (slot ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, text) = (part[..separator], part[(separator + 1)..]);
            spec = key switch
            {
                "sh" when long.TryParse(text, NumberStyles.None, Invariant, out var shares) && shares > 0 => spec with { Shares = shares },
                "amt" => spec with { Amount = OptionHedgeMoney.Parse(text) },
                "rd" => spec with
                {
                    Reading = text switch
                    {
                        "ac" => OptionHedgeAmountReading.AcquisitionCost,
                        "mv" => OptionHedgeAmountReading.MarketValue,
                        _ => null
                    }
                },
                "ep" => spec with { EntryPrice = OptionHedgeMoney.Parse(text) },
                "bud" => spec with { Budget = OptionHedgeMoney.Parse(text) },
                "lp" when decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Invariant, out var percent) => spec with { LossPercent = percent },
                "la" => spec with { LossAmount = OptionHedgeMoney.Parse(text) },
                "lb" => spec with { LossBaseline = text == "entry" ? HedgeBaseline.Entry : HedgeBaseline.Current },
                "em" => spec with
                {
                    ExpiryMonths = text.Split('|')
                        .Select(month => int.TryParse(month, NumberStyles.None, Invariant, out var value) ? value : 0)
                        .Where(month => month is >= 1 and <= 12)
                        .Distinct()
                        .ToArray()
                },
                "err" => spec with { Problem = text },
                _ => spec
            };
        }

        return spec;
    }

    /// <summary>
    /// The earlier question with a follow-up applied: a new holding replaces the old one (and its reading); a value
    /// replaces its earlier value; a bare unit («تومان») completes the first unitless amount; «سهم» turns a unitless
    /// amount into shares. The problem of the earlier message does not carry over.
    /// </summary>
    public OptionHedgeSpec FollowedBy(OptionHedgeSpec later)
    {
        var next = this with { Problem = later.Problem };
        if (later.HasHolding)
            next = next with { Shares = later.Shares, Amount = later.Amount, Reading = later.Reading };
        else if (later.Reading is { } reading)
            next = next with { Reading = reading };
        if (later.EntryPrice is { } entry) next = next with { EntryPrice = entry };
        if (later.Budget is { } budget) next = next with { Budget = budget };
        if (later.LossPercent is { } percent) next = next with { LossPercent = percent, LossAmount = null };
        if (later.LossAmount is { } lossAmount) next = next with { LossAmount = lossAmount, LossPercent = null };
        if (later.LossBaseline is { } baseline) next = next with { LossBaseline = baseline };
        if (later.ExpiryMonths is { Count: > 0 } months) next = next with { ExpiryMonths = months };

        if (later.SharesAnswer && next.Amount is { Unit: OptionHedgeMoneyUnit.None } count && count.Written is { } whole)
            next = next with { Shares = whole, Amount = null, Reading = null };
        if (later.UnitAnswer is { } unit)
        {
            if (next.Amount is { Unit: OptionHedgeMoneyUnit.None } amount) next = next with { Amount = amount with { Unit = unit } };
            else if (next.Budget is { Unit: OptionHedgeMoneyUnit.None } budgetValue) next = next with { Budget = budgetValue with { Unit = unit } };
            else if (next.LossAmount is { Unit: OptionHedgeMoneyUnit.None } loss) next = next with { LossAmount = loss with { Unit = unit } };
            else if (next.EntryPrice is { Unit: OptionHedgeMoneyUnit.None } price) next = next with { EntryPrice = price with { Unit = unit } };
        }

        return next;
    }

    /// <summary>The first input that needs a free question before the optimizer can run, or null.</summary>
    public OptionHedgeQuestion? PendingQuestion() =>
        Problem == UnplacedNumberProblem ? OptionHedgeQuestion.UnplacedNumber
        : !HasHolding ? OptionHedgeQuestion.Holding
        : Amount is { Unit: OptionHedgeMoneyUnit.None } ? OptionHedgeQuestion.AmountUnit
        : Budget is { Unit: OptionHedgeMoneyUnit.None } ? OptionHedgeQuestion.BudgetUnit
        : LossAmount is { Unit: OptionHedgeMoneyUnit.None } ? OptionHedgeQuestion.LossUnit
        : Reading == OptionHedgeAmountReading.AcquisitionCost && EntryPrice is null ? OptionHedgeQuestion.EntryForCost
        : null;

    /// <summary>
    /// BUG-131 (OQ-446): a loss target with no baseline said is measured from the entry price when one is given (capital
    /// preservation), else from today's price.
    /// </summary>
    public HedgeBaseline LossBaselineOrDefault => LossBaseline ?? (EntryPrice is not null ? HedgeBaseline.Entry : HedgeBaseline.Current);

    /// <summary>The use-case query, once <see cref="PendingQuestion"/> is null.</summary>
    public OptionHedgeQuery ToQuery(string underlying) => new(
        underlying,
        Shares is { } shares
            ? new OptionHedgeHolding(shares)
            : new OptionHedgeHolding(null, Amount?.Rial, Reading),
        EntryPrice is { Unit: OptionHedgeMoneyUnit.None } unitless ? unitless.Written : EntryPrice?.Rial,
        Budget?.Rial,
        LossPercent is { } percent
            ? new OptionHedgeLossLimitInput(percent, null, LossBaselineOrDefault)
            : LossAmount?.Rial is { } lossRial
                ? new OptionHedgeLossLimitInput(null, lossRial, LossBaselineOrDefault)
                : null,
        null,
        EntryPrice is { Unit: OptionHedgeMoneyUnit.None },
        ExpiryMonths is { Count: > 0 } months ? months : null);
}

/// <summary>A free question asked before the optimizer runs (B.1: only the holding is asked by default).</summary>
public enum OptionHedgeQuestion
{
    Holding,
    AmountUnit,
    BudgetUnit,

    /// <summary>BUG-131: the holding and targets were read, the symbol is missing; the rest is kept.</summary>
    SymbolForHolding,
    LossUnit,
    EntryForCost,
    AmountReading,
    EntryPriceUnit,
    UnplacedNumber,
    /// <summary>«پوشش ریسک» with no symbol (owner, 2026-12-08): how to ask, and where the hedge form is.</summary>
    Symbol
}

/// <summary>The question text of a hedge turn; a clarification, never charged.</summary>
public sealed record OptionHedgeClarification(string Underlying, OptionHedgeQuestion Question);

/// <summary>
/// Recognizes protective put hedge questions (Feature 188 part B), tried before Feature 168's put route:
/// <list type="bullet">
/// <item>a hedge word («پوشش ریسک»، «هج»، «hedge»، «بیمهٔ سهم») and an underlying: «پوشش ریسک شستا»،
/// «هج ۱۰۰ هزار سهم فملی با قیمت خرید ۵۰۰۰ تومان»;</item>
/// <item>a put, a protection word and a holding: «۱۰۰ هزار سهم فملی دارم؛ با اختیار فروش جلوی ضرر را بگیرم».</item>
/// </list>
/// Advice wording without a hedge word keeps its own route. The holding, entry price, budget, loss limit and expiry
/// month are read here; a number the rules cannot place makes the answer a free question instead of a guess.
/// </summary>
public static class OptionHedgeIntentRules
{
    public const int MaxMessageLength = 220;
    public const int MaxFollowUpLength = 80;
    private const int MaxSymbolTokens = 3;
    private const int CueWindow = 3;

    private static readonly HashSet<string> HedgeWords = new(StringComparer.Ordinal)
    {
        "هج", "هجینگ", "هجکردن", "hedge", "hedging", "بیمه", "بیمهی"
    };

    private static readonly HashSet<string> RiskWords = new(StringComparer.Ordinal) { "ریسک", "ریسکش", "ریسکم", "ریسکشو", "ریسکشان", "risk" };
    private static readonly HashSet<string> CoverWords = new(StringComparer.Ordinal) { "پوشش", "پوشاندن", "cover" };

    private static readonly HashSet<string> PutWords = new(StringComparer.Ordinal) { "پوت", "put", "puts", "اختیارفروش" };
    private static readonly HashSet<string> OptionWords = new(StringComparer.Ordinal) { "اختیار", "اختیارهای", "آپشن", "اپشن", "option", "options" };
    private static readonly HashSet<string> SellWords = new(StringComparer.Ordinal) { "فروش", "فروشهای", "فروشی" };

    /// <summary>
    /// «برای وبملت چه اختیار فروشی بخرم» (owner, 2026-12-08): buying a put on a share is a hedge question. These words
    /// are advice words elsewhere; next to a put they route here, and the answer stays the neutral hedge analysis.
    /// </summary>
    private static readonly HashSet<string> BuyWords = new(StringComparer.Ordinal)
    {
        "بخرم", "بخریم", "بخرد", "بگیرم", "بگیریم", "بخر", "خرید", "buy"
    };

    /// <summary>BUG-151: words that ask which contract to take.</summary>
    private static readonly HashSet<string> ChoiceWords = new(StringComparer.Ordinal)
    {
        "کدام", "کدوم", "کدامیک", "کدومش", "کدامش", "چه", "چی", "which"
    };

    private static readonly HashSet<string> ProtectionWords = new(StringComparer.Ordinal)
    {
        "ضرر", "ضررم", "زیان", "زیانم", "ریزش", "افت", "محافظت", "حفاظت", "loss", "protect", "protection", "downside"
    };

    private static readonly HashSet<string> HoldingWords = new(StringComparer.Ordinal)
    {
        "دارم", "داریم", "سهامم", "سهمم", "سهمامم", "پرتفوی", "پرتفو", "پورتفوی", "portfolio", "holding", "own"
    };

    private static readonly HashSet<string> ShareUnits = new(StringComparer.Ordinal) { "سهم", "سهام", "برگه", "عدد", "share", "shares", "واحد" };
    private static readonly HashSet<string> TomanUnits = new(StringComparer.Ordinal) { "تومان", "تومن", "toman", "tomans" };
    private static readonly HashSet<string> RialUnits = new(StringComparer.Ordinal) { "ریال", "rial", "rials", "irr" };
    private static readonly HashSet<string> PercentWords = new(StringComparer.Ordinal) { "درصد", "percent" };

    private static readonly HashSet<string> EntryCues = new(StringComparer.Ordinal) { "میانگین", "ورود", "entry", "خرید" };
    private static readonly HashSet<string> BoughtWords = new(StringComparer.Ordinal) { "خریدم", "خریدهام", "خریدیم", "خریده", "bought" };
    private static readonly HashSet<string> BudgetCues = new(StringComparer.Ordinal) { "بودجه", "بودجهی", "budget", "هزینه", "هزینهی" };
    private static readonly HashSet<string> LossCues = new(StringComparer.Ordinal) { "ضرر", "زیان", "loss", "ضررم", "زیانم" };
    private static readonly HashSet<string> ExpiryCues = new(StringComparer.Ordinal) { "سررسید", "سررسیدهای", "ماه", "expiry" };

    /// <summary>Words that carry no meaning for the hedge rules.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "برای", "با", "من", "که", "را", "رو", "چطور", "چطوری", "چگونه", "چه", "چی", "کنم", "کنیم", "کن", "بدهم", "بدم", "بده",
        "بدهید", "دهم", "میخواهم", "میخوام", "میخواهیم", "از", "در", "و", "تا", "میشه", "می", "شود", "شه", "است", "هست", "نکنم",
        "نشم", "نشوم", "نخورم", "بخورم", "حداکثر", "حداقل", "کمتر", "بیشتر", "بیش", "تعداد", "تمام", "شده", "روز", "قیمت", "به",
        "اگر", "اگه", "بریزد", "بریزه", "چقدر", "دارد", "داره", "کدام", "کدوم", "فقط", "فعلا", "لطفا", "لطفاً", "ها", "های", "ی",
        "ام", "ش", "م", "مان", "شان", "این", "آن", "اون", "سهام", "سهم", "سهمها", "اختیار", "فروش", "ارزش", "بها", "بهای",
        "فعلی", "بازار", "روزش", "جلوی", "جلو", "بگیرم", "بگیریم", "بشه", "باشد", "باشه", "نسبت", "پایه", "ریسک", "پوشش",
        "بازه", "خودم", "خود", "میزان", "مقدار", "بالا", "اینکه", "حالا", "الان", "ممکن", "کرد", "کردم", "کنید", "بدید", "بکنم",
        "the", "my", "with", "for", "of", "and", "to", "how", "i", "a", "at", "price", "value", "using", "on", "in", "is",
        "per", "max", "maximum", "only", "تومانی", "ریالی", "برگهی", "قرارداد", "قراردادهای", "خرج", "سرمایه", "گذاری",
        "گذاشتم", "پول", "مبلغ", "چند", "حساب", "سود", "هر", "each",
        // «پوشش ریسک نماد دبالک رو بررسی کن» (owner, 2026-12-08).
        "نماد", "نمادهای", "بررسی", "چک", "ببین", "ببینم", "بکن", "کنی", "نمادی", "symbol", "check",
        // BUG-139: «۲۰۰۰۰۰۰ سهم روی قیمت ۹۹ تومان».
        "روی"
    };

    /// <summary>A hedge question and its underlying as written, or null.</summary>
    public static OptionHedgeMatch? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(OptionChatNumbers.Prepare(message));
        if (tokens.Count == 0 || tokens.Any(OptionAnalyticsIntentRules.IsContractLike))
            return null;

        var strong = tokens.Any(HedgeWords.Contains) ||
                     tokens.Any(CoverWords.Contains) && tokens.Any(RiskWords.Contains);
        var hasPut = tokens.Any(PutWords.Contains) ||
                     tokens.Select((token, index) => OptionWords.Contains(token) && index + 1 < tokens.Count && SellWords.Contains(tokens[index + 1])).Any(found => found);
        // «چه اختیار فروشی بخرم»: buying a put, with no other advice word.
        var buysPut = hasPut && tokens.Any(BuyWords.Contains) &&
                      !tokens.Any(token => OptionAnalyticsIntentRules.AdviceWords.Contains(token) && !BuyWords.Contains(token));
        if (!strong && !buysPut && tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains))
            return null;
        var (spec, rest, sawHolding) = Read(tokens);
        // BUG-151 (owner, 2026-12-14): «با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟» names money and asks which
        // contract, but says nothing about owning the share: it is a contract selection with a budget, not a hedge. With a
        // holding («۱۰۰ هزار سهم وبملت دارم»، «… خریدم») or a hedge word it stays here.
        if (!strong && buysPut && IsContractChoiceWithoutHolding(tokens, spec))
            return null;
        // BUG-131 (OQ-445): a holding with a maximum-loss target («۱۹۰۰۰۰۰ سهم وبملت … حداکثر زیان ۱۰ درصد») is a hedge
        // question even without a hedge or put word; the gate still requires listed options for the symbol.
        var lossTarget = spec.HasHolding && (spec.LossPercent is not null || spec.LossAmount is not null) && tokens.Any(LossCues.Contains);
        if (!strong && !buysPut && !lossTarget && !(hasPut && tokens.Any(ProtectionWords.Contains)))
            return null;
        if (!strong && !buysPut && !sawHolding && !spec.HasHolding)
            return null;
        // «پوشش ریسک» alone: the answer says how to ask (OptionHedgeQuestion.Symbol).
        // «پوشش ریسک پرتفوی» (a holding word, no symbol) keeps its route.
        if (rest.Length == 0 && strong && !sawHolding && spec.IsEmpty)
            return new OptionHedgeMatch(string.Empty, spec, strong);
        // BUG-131 (owner, 2026-12-08): the question without its symbol («۱ میلیون و ۹۰۰ هزار سهم قیمت خرید ۱۶۰۰ ریال حداکثر
        // زیان ۱۰ درصد») is understood first; the symbol is asked and the rest is kept for the answer.
        if (rest.Length == 0 && spec.HasHolding && spec.Problem is null)
            return new OptionHedgeMatch(string.Empty, spec, strong);
        if (rest.Length is 0 or > MaxSymbolTokens)
            return null;
        return new OptionHedgeMatch(string.Join(' ', rest), spec, strong);
    }

    /// <summary>
    /// A short follow-up to a hedge answer or question: only hedge inputs («۱۰۰ هزار سهم»، «با بودجهٔ ۵ میلیون تومان»،
    /// «فقط سررسید اسفند»، «تومان»، «ارزش روز»), no other word. Null otherwise.
    /// </summary>
    public static OptionHedgeSpec? TryMatchFollowUp(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxFollowUpLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(OptionChatNumbers.Prepare(message));
        if (tokens.Count == 0 || tokens.Any(OptionAnalyticsIntentRules.IsContractLike) ||
            tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains))
            return null;
        var (spec, rest, _) = Read(tokens);
        return rest.Length == 0 && !spec.IsEmpty ? spec : null;
    }

    /// <summary>
    /// BUG-131: the answer to «نماد سهم را بنویسید» after a hedge question without its symbol: one to three words, no
    /// advice word, optionally more hedge inputs («وبملت»، «وبملت با بودجهٔ ۳۰ میلیون تومان»). Returns the symbol text and
    /// those inputs, or null.
    /// </summary>
    public static (string SymbolText, OptionHedgeSpec Spec)? TryMatchSymbolAnswer(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxFollowUpLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(OptionChatNumbers.Prepare(message));
        if (tokens.Count == 0 || tokens.Any(OptionAnalyticsIntentRules.IsContractLike) ||
            tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains))
            return null;
        var (spec, rest, _) = Read(tokens);
        // BUG-151: «با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟» inside a hedge task is a new selection question.
        if (tokens.Any(BuyWords.Contains) && IsContractChoiceWithoutHolding(tokens, spec))
            return null;
        return rest.Length is 0 or > MaxSymbolTokens || spec.Problem is not null ? null : (string.Join(' ', rest), spec);
    }

    /// <summary>
    /// BUG-139: a follow-up that also names the hedge's own underlying («۲ میلیون سهم اخابر قیمت خرید ۹۹ تومان» after a
    /// hedge question about اخابر) is still a follow-up. Another symbol is not. Returns the inputs, or null.
    /// </summary>
    public static OptionHedgeSpec? TryMatchFollowUpNaming(string? message, string underlying)
    {
        if (TryMatchSymbolAnswer(message) is not { } answer || answer.Spec.IsEmpty)
            return null;
        return PersianSymbolNormalizer.Normalize(answer.SymbolText) == PersianSymbolNormalizer.Normalize(underlying)
            ? answer.Spec
            : null;
    }

    /// <summary>The request the dialogue gate routes: kind Hedge, the underlying as subject, the inputs in the slot.</summary>
    public static OptionAnalyticsRequest ToRequest(string underlying, OptionHedgeSpec spec) =>
        new(OptionAnalyticsKind.Hedge, underlying, Hedge: spec);

    /// <summary>Reads the inputs; the tokens left over are the underlying.</summary>
    private static (OptionHedgeSpec Spec, string[] Leftover, bool SawHolding) Read(List<string> tokens)
    {
        var consumed = new bool[tokens.Count];
        var spec = new OptionHedgeSpec();
        var sawHolding = false;
        var monthCue = tokens.Any(ExpiryCues.Contains);
        var months = new List<int>();

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (OptionChatNumbers.Number(token) is not { } number)
                continue;
            consumed[index] = true;
            var at = index + 1;
            var scaled = false;
            if (at < tokens.Count && OptionChatNumbers.Multipliers.TryGetValue(tokens[at], out var multiplier))
            {
                number *= multiplier;
                consumed[at++] = true;
                scaled = true;
                // BUG-131: «۱ میلیون و ۹۰۰ هزار», «۲ میلیارد و ۵۰۰ میلیون» are one number.
                while (at + 2 < tokens.Count && tokens[at] == "و" &&
                       OptionChatNumbers.Number(tokens[at + 1]) is { } part &&
                       OptionChatNumbers.Multipliers.TryGetValue(tokens[at + 2], out var smaller) && smaller < multiplier)
                {
                    number += part * smaller;
                    multiplier = smaller;
                    consumed[at] = consumed[at + 1] = consumed[at + 2] = true;
                    at += 3;
                }
            }

            var unit = at < tokens.Count ? tokens[at] : null;
            if (unit is not null && PercentWords.Contains(unit))
            {
                consumed[at] = true;
                spec = spec with { LossPercent = number };
                index = at;
                continue;
            }

            if (unit is not null && ShareUnits.Contains(unit))
            {
                consumed[at] = true;
                // BUG-131: a second holding never overwrites the first silently.
                if (number < 1 || number != decimal.Truncate(number) || number > HedgeScale.MaxHoldingShares || spec.HasHolding)
                    return (spec with { Problem = OptionHedgeSpec.UnplacedNumberProblem }, [], true);
                spec = spec with { Shares = (long)number, Amount = null };
                sawHolding = true;
                index = at;
                continue;
            }

            var moneyUnit = unit is null ? OptionHedgeMoneyUnit.None
                : TomanUnits.Contains(unit) ? OptionHedgeMoneyUnit.Toman
                : RialUnits.Contains(unit) ? OptionHedgeMoneyUnit.Rial
                : OptionHedgeMoneyUnit.None;
            if (moneyUnit != OptionHedgeMoneyUnit.None)
                consumed[at++] = true;
            var money = new OptionHedgeMoney(number, moneyUnit);
            var after = at < tokens.Count ? tokens[at] : null;

            if (Before(tokens, index, BudgetCues))
                spec = spec with { Budget = money };
            else if (Before(tokens, index, LossCues) || after is not null && LossCues.Contains(after))
                spec = spec with { LossAmount = money };
            else if (Before(tokens, index, EntryCues))
                spec = spec with { EntryPrice = money };
            else if (spec.HasHolding && index > 0 && tokens[index - 1] is "قیمت" or "price")
                // BUG-139: «۲۰۰۰۰۰۰ سهم روی قیمت ۹۹ تومان»: a price right after the holding is its entry price.
                spec = spec with { EntryPrice = money };
            else if (After(tokens, at, BoughtWords))
            {
                // «۵۰۰۰ تومان خریدم» after a holding is the entry price; «۵۰ میلیون تومان فملی خریدم» is the amount at cost.
                spec = spec.HasHolding
                    ? spec with { EntryPrice = money }
                    : spec with { Amount = money, Shares = null, Reading = OptionHedgeAmountReading.AcquisitionCost };
                sawHolding = true;
            }
            else if (!spec.HasHolding && (scaled || moneyUnit != OptionHedgeMoneyUnit.None || number >= 1))
            {
                spec = spec with { Amount = money };
                sawHolding = true;
            }
            else
                return (spec with { Problem = OptionHedgeSpec.UnplacedNumberProblem }, [], true);

            index = at - 1;
        }

        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;

            // «ارزش روز»، «ارزش فعلی»، «ارزش بازار»: the amount is today's value; «بهای تمام شده»، «بهای خرید»: its cost.
            if (token == "ارزش" && next is "روز" or "فعلی" or "بازار" or "امروز")
            {
                spec = spec with { Reading = OptionHedgeAmountReading.MarketValue };
                consumed[index] = consumed[index + 1] = true;
                continue;
            }

            if (token is "بها" or "بهای" && next is "تمام" or "خرید")
            {
                spec = spec with { Reading = OptionHedgeAmountReading.AcquisitionCost };
                consumed[index] = consumed[index + 1] = true;
                continue;
            }

            if (token is "market" && next is "value")
            {
                spec = spec with { Reading = OptionHedgeAmountReading.MarketValue };
                consumed[index] = consumed[index + 1] = true;
                continue;
            }

            if (monthCue && OptionComparisonIntentRules.JalaliMonths.TryGetValue(token, out var month))
            {
                if (!months.Contains(month)) months.Add(month);
                consumed[index] = true;
                continue;
            }

            // «از قیمت خرید»، «نسبت به قیمت خرید»: the loss limit is on the entry baseline.
            if (token == "خرید" && (spec.LossPercent is not null || spec.LossAmount is not null) && index >= 2 &&
                (tokens[index - 1] == "قیمت" && tokens[index - 2] is "از" or "به" || tokens[index - 1] == "از"))
                spec = spec with { LossBaseline = HedgeBaseline.Entry };

            if (TomanUnits.Contains(token)) { spec = spec with { UnitAnswer = OptionHedgeMoneyUnit.Toman }; consumed[index] = true; continue; }
            if (RialUnits.Contains(token)) { spec = spec with { UnitAnswer = OptionHedgeMoneyUnit.Rial }; consumed[index] = true; continue; }
            if (ShareUnits.Contains(token) && !spec.HasHolding) spec = spec with { SharesAnswer = true };

            if (HoldingWords.Contains(token)) { sawHolding = true; consumed[index] = true; continue; }
            if (HedgeWords.Contains(token) || RiskWords.Contains(token) || CoverWords.Contains(token) || PutWords.Contains(token) ||
                OptionWords.Contains(token) || SellWords.Contains(token) || ProtectionWords.Contains(token) ||
                EntryCues.Contains(token) || BoughtWords.Contains(token) || BuyWords.Contains(token) || BudgetCues.Contains(token) || ExpiryCues.Contains(token) ||
                ShareUnits.Contains(token) || PercentWords.Contains(token) || Fillers.Contains(token))
                consumed[index] = true;
        }

        if (months.Count > 0)
            spec = spec with { ExpiryMonths = months };
        // A unit word next to its number is not an answer about another number.
        if (spec.UnitAnswer is not null && (spec.Amount is not null || spec.Budget is not null || spec.EntryPrice is not null || spec.LossAmount is not null))
            spec = spec with { UnitAnswer = null };
        if (spec.SharesAnswer && spec.HasHolding)
            spec = spec with { SharesAnswer = false };

        return (spec, tokens.Where((_, index) => !consumed[index]).ToArray(), sawHolding);
    }

    /// <summary>
    /// BUG-151 (owner, 2026-12-14): money and a choice word («کدام»، «چه») with no holding said: which contract to take
    /// with a budget, not a hedge of shares the user owns.
    /// </summary>
    private static bool IsContractChoiceWithoutHolding(List<string> tokens, OptionHedgeSpec spec) =>
        spec.Amount is not null && spec.Shares is null && spec.Reading is null && tokens.Any(ChoiceWords.Contains) &&
        !tokens.Any(HoldingWords.Contains) && !tokens.Any(BoughtWords.Contains);

    /// <summary>A cue within <see cref="CueWindow"/> tokens after <paramref name="index"/>, before any other number.</summary>
    private static bool After(List<string> tokens, int index, HashSet<string> cues)
    {
        for (var at = index; at < tokens.Count && at < index + CueWindow; at++)
        {
            if (cues.Contains(tokens[at])) return true;
            if (OptionChatNumbers.Number(tokens[at]) is not null) return false;
        }

        return false;
    }

    private static bool Before(List<string> tokens, int index, HashSet<string> cues)
    {
        for (var offset = 1; offset <= CueWindow && index - offset >= 0; offset++)
        {
            var token = tokens[index - offset];
            if (cues.Contains(token)) return true;
            if (OptionChatNumbers.Number(token) is not null) return false;
        }

        return false;
    }
}

/// <param name="SymbolText">The underlying as written.</param>
/// <param name="Strong">A hedge word was present (not only a put, a protection word and a holding).</param>
public sealed record OptionHedgeMatch(string SymbolText, OptionHedgeSpec Spec, bool Strong);

/// <summary>
/// Feature 188 part B: the protective put hedge optimizer in chat. A missing holding (or a unitless amount, an
/// ambiguous reading or price) is one free question; otherwise the use case runs and the answer is the hedge payload.
/// Billing follows B.4.7 (<see cref="OptionHedgeAnalysis.IsChargeable"/>).
/// </summary>
public sealed class OptionHedgeCapabilityExecutor(
    IProtectivePutHedgeUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.HedgeCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (string.IsNullOrWhiteSpace(symbolText))
            return Ask(frame, string.Empty,
                OptionHedgeSpec.Parse(frame.Value(QuerySlotType.MetricSet)).HasHolding ? OptionHedgeQuestion.SymbolForHolding : OptionHedgeQuestion.Symbol);
        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
            entity = resolved.Entity;
        var underlying = entity?.DisplaySymbol ?? symbolText;

        var spec = OptionHedgeSpec.Parse(frame.Value(QuerySlotType.MetricSet));
        if (spec.PendingQuestion() is { } question)
            return Ask(frame, underlying, question);

        OptionHedgeOutcome outcome;
        try
        {
            outcome = await useCase.ExecuteAsync(spec.ToQuery(underlying), cancellationToken);
        }
        catch (TimeoutException)
        {
            return new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion,
                CapabilityExecutionStatus.TemporarilyUnavailable, DialogueOutcomeReasonCodes.ProviderOrToolTimeout);
        }

        return outcome switch
        {
            { Analysis: { } analysis } => Success(frame, new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Hedge, Hedge: analysis)),
            { Failure: OptionHedgeFailure.AmountReadingNeeded } => Ask(frame, underlying, OptionHedgeQuestion.AmountReading),
            { Failure: OptionHedgeFailure.EntryPriceUnitNeeded } => Ask(frame, underlying, OptionHedgeQuestion.EntryPriceUnit),
            { Failure: OptionHedgeFailure.InvalidInput } => NoData(frame, new OptionHedgeUnavailable(underlying, OptionHedgeFailure.InvalidInput)),
            { Failure: OptionHedgeFailure.NoExpiryInHorizon } => NoData(frame, new OptionHedgeUnavailable(underlying, OptionHedgeFailure.NoExpiryInHorizon)),
            { Failure: OptionHedgeFailure.NoUnderlyingPrice } => NoData(frame, new OptionAnalyticsUnavailable(underlying, OptionAnalyticsKind.Hedge, OptionAnalyticsFailure.NoUnderlyingPrice)),
            _ => NoData(frame, new OptionHedgeUnavailable(underlying, OptionHedgeFailure.NoOptionContracts))
        };
    }

    private static CapabilityExecutionResult Ask(ValidatedQueryFrame frame, string underlying, OptionHedgeQuestion question) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired,
            DialogueOutcomeReasonCodes.RequiredInputMissing, new OptionHedgeClarification(underlying, question));
}

/// <summary>Why a hedge answer has no plan; one sentence, not charged.</summary>
public sealed record OptionHedgeUnavailable(string Underlying, OptionHedgeFailure Failure);
