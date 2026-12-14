using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using T = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentTypes;
using P = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentParameters;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// Task 3.7 (design §6): the fallback reading with fixed rules over the whole text, used when the model fails, times out,
/// returns an invalid reading, the circuit is open, or the call budget ended. Every value it writes is a span of the text
/// (so the evidence rule holds); intents come from the complexity words. Confidence is 0.
/// </summary>
public static class OptionDeterministicExtractor
{
    private static readonly HashSet<string> CapitalCues = new(StringComparer.Ordinal) { "سرمایه", "سرمایهی", "سرمایهام", "دارایی", "داراییم", "capital" };
    private static readonly HashSet<string> BudgetCues = new(StringComparer.Ordinal) { "بودجه", "بودجهی", "budget" };
    private static readonly HashSet<string> LossCues = new(StringComparer.Ordinal) { "زیان", "ضرر", "loss" };
    private static readonly HashSet<string> MoneyUnits = new(StringComparer.Ordinal) { "تومان", "تومن", "ریال", "تومانی", "ریالی" };
    private static readonly HashSet<string> ShareUnits = new(StringComparer.Ordinal) { "سهم", "برگه", "share", "shares" };
    private static readonly HashSet<string> ContractUnits = new(StringComparer.Ordinal) { "قرارداد", "قراردادی", "contract", "contracts" };
    private static readonly HashSet<string> SymbolCues = new(StringComparer.Ordinal) { "سهم", "نماد", "روی", "شرکت" };
    /// <summary>BUG-140: «۵۰۰ هزار سهم اهرم بخرم» asks for shares to buy; «… سهم دارم» states a holding.</summary>
    private static readonly HashSet<string> BuyVerbs = new(StringComparer.Ordinal) { "بخرم", "بخریم", "بخره", "بخرد", "بگیرم", "بخرید", "خریداری" };
    private static readonly HashSet<string> HoldVerbs = new(StringComparer.Ordinal) { "دارم", "داریم", "داره", "دارد" };
    private static readonly HashSet<string> MoveWords = new(StringComparer.Ordinal) { "رشد", "افت", "افزایش", "کاهش", "ریزش", "بالا", "پایین" };

    private static readonly HashSet<string> NotSymbols = new(StringComparer.Ordinal)
    {
        "اختیار", "خرید", "فروش", "معامله", "با", "در", "از", "به", "برای", "را", "رو", "که", "و", "یا", "کدام", "کدوم", "چه",
        "سررسید", "برج", "ماه", "سهم", "نماد", "قرارداد", "پیشنهاد", "میدی", "میدهی", "بده", "اگر", "اگه", "من", "سرمایه", "بودجه",
        "این", "آن", "همین", "یک", "یه", "دارم", "داریم", "بخرم", "بفروشم", "کال", "پوت", "آپشن", "اپشن", "تومان", "ریال", "درصد"
    };

    public static IntentEnvelope Extract(string text, IntentTurnContext turn)
    {
        var words = OptionDomainDetector.Tokens(text);
        var tokens = IntentValueParsers.Tokens(text);
        var shared = new Dictionary<string, IReadOnlyList<IntentField>>(StringComparer.Ordinal);
        void Put(string name, IntentField field) =>
            shared[name] = shared.TryGetValue(name, out var existing) ? [.. existing, field] : [field];

        // Side.
        if (Pair(words, "اختیار", "فروش") || words.Contains("پوت") || words.Contains("put") || words.Contains("اختیارفروش"))
            Put(P.OptionSide, new IntentField(IntentFieldStatus.Stated, Value: "put", Evidence: Pair(words, "اختیار", "فروش") ? "اختیار فروش" : null));
        else if (Pair(words, "اختیار", "خرید") || words.Contains("کال") || words.Contains("call") || words.Contains("اختیارخرید"))
            Put(P.OptionSide, new IntentField(IntentFieldStatus.Stated, Value: "call", Evidence: Pair(words, "اختیار", "خرید") ? "اختیار خرید" : null));

        // Contract and underlying.
        var contract = words.FirstOrDefault(OptionDomainDetector.IsContractToken);
        if (contract is not null)
            Put(P.Contract, new IntentField(IntentFieldStatus.Stated, contract));
        if (Underlying(text, words, turn.KnownSubjects) is { } underlying)
            Put(P.Underlying, new IntentField(IntentFieldStatus.Stated, underlying));

        // Numbers: money, percentages, shares, contracts.
        foreach (var phrase in IntentValueParsers.NumberPhrases(tokens))
        {
            var after = phrase.End < tokens.Count ? tokens[phrase.End] : null;
            var span = string.Join(' ', tokens.Skip(phrase.Start).Take(phrase.End - phrase.Start));
            var before = tokens.Skip(Math.Max(0, phrase.Start - 4)).Take(Math.Min(4, phrase.Start)).ToArray();
            if (after is "درصد" or "%" or "درصدی")
            {
                var percentText = span + " " + after;
                if (before.Any(LossCues.Contains))
                    Put(P.Money, new IntentField(IntentFieldStatus.Stated, percentText, Role: P.MaxLoss));
                else
                {
                    var direction = tokens.Skip(phrase.End + 1).Take(2).Concat(before).FirstOrDefault(MoveWords.Contains);
                    Put(P.ExpectedMove, new IntentField(IntentFieldStatus.Stated, direction is null ? percentText : percentText + " " + direction));
                }

                continue;
            }

            if (after is not null && MoneyUnits.Contains(after))
            {
                var following = tokens.Skip(phrase.End + 1).Take(2).ToArray();
                var role = before.Any(LossCues.Contains) || following.Any(LossCues.Contains) ? P.MaxLoss
                    : before.Any(BudgetCues.Contains) ? P.OptionBudget
                    : before.Any(CapitalCues.Contains) ? P.TotalCapital
                    // BUG-142, OQ-466: «۲۰۰ میلیون تومان دارم» states the capital; other amounts keep an unknown role (G3).
                    : following.Length > 0 && HoldVerbs.Contains(following[0]) ? P.TotalCapital
                    : P.UnknownRole;
                Put(P.Money, new IntentField(IntentFieldStatus.Stated, span + " " + after, Role: role));
                continue;
            }

            if (after is not null && ShareUnits.Contains(after))
            {
                var next = tokens.Skip(phrase.End + 1).Take(3).ToArray();
                var wanted = next.Any(BuyVerbs.Contains) && !next.Any(HoldVerbs.Contains);
                Put(wanted ? P.SharesToAcquire : P.SharesHeld, new IntentField(IntentFieldStatus.Stated, span + " " + after));
                continue;
            }

            if (after is not null && ContractUnits.Contains(after))
                Put(P.ContractsQuantity, new IntentField(IntentFieldStatus.Stated, span + " " + after));
        }

        // Expiry.
        var monthIndex = words.ToList().FindIndex(word => IntentValueParsers.JalaliMonths.ContainsKey(word));
        if (monthIndex >= 0)
            Put(P.Expiry, new IntentField(IntentFieldStatus.Stated, words[monthIndex]));
        else if (words.Zip(words.Skip(1)).FirstOrDefault(pair => pair.First is "برج" or "ماه" && IntentValueParsers.JalaliMonthsOf(pair.First + " " + pair.Second).Count == 1)
                 is { First: not null } cue)
            Put(P.Expiry, new IntentField(IntentFieldStatus.Stated, cue.First + " " + cue.Second));
        else if (words.Contains("بعدی"))
            Put(P.Expiry, new IntentField(IntentFieldStatus.Stated, "بعدی", Value: "next"));

        var types = Types(text, words, contract is not null, shared.ContainsKey(P.SharesToAcquire));
        var intents = types.Select((type, index) => new IntentItem(
                type,
                index == 0 ? IntentRole.Primary : IntentRole.Secondary,
                new Dictionary<string, IReadOnlyList<IntentField>>(StringComparer.Ordinal),
                shared.Keys.Where(name => OptionIntentParameters.Types.First(spec => spec.Type == type).Parameters.Contains(name)).ToArray()))
            .ToArray();
        // BUG-140: inside an option task a message that names no underlying or contract continues it, so the previous
        // answer's values are kept (the model marks this itself; the fixed-rule reading did not).
        var followUp = turn.PreviousFrame is not null && !shared.ContainsKey(P.Underlying) && !shared.ContainsKey(P.Contract);
        return new IntentEnvelope(IntentEnvelope.CurrentSchemaVersion, shared, intents, IntentOverflow.None, followUp, [], [], 0m);
    }

    /// <summary>The intents the words ask for, the decision first; a plain option question is the chain.</summary>
    private static IReadOnlyList<string> Types(string text, IReadOnlyList<string> words, bool hasContract, bool sharesToAcquire = false)
    {
        var types = new List<string>();
        void Add(string type)
        {
            if (!types.Contains(type)) types.Add(type);
        }

        var decision = words.Any(word => word is "کدام" or "کدوم" or "پیشنهاد" or "پیشنهادی" or "مناسب" or "مناسبتر" or "بهترین" or "انتخاب"
            or "kodom" or "kodoom" or "kodum" or "which" or "best" or "pishnahad" or "monaseb");
        var covered = words.Contains("کاورد") || words.Contains("کاوردکال") || Pair(words, "covered", "call");
        var sizing = Pair(words, "چند", "قرارداد") || words.Contains("چندتا");
        if (OptionHedgeIntentRules.TryMatch(text) is not null || Pair(words, "پوشش", "ریسک") || words.Contains("هج") || words.Contains("هجینگ"))
            Add(T.Hedge);
        // A covered call or a hedge names its own decision: «کاورد کال مناسب» is not a contract selection.
        if (covered) Add(T.CoveredCall);
        // «با اختیار خرید ۵۰۰ هزار سهم بخرم» asks which contracts get those shares (BUG-140).
        if ((decision || sharesToAcquire) && !types.Contains(T.Hedge) && !covered) Add(T.ContractSelection);
        if (sizing) Add(T.PositionSizing);
        if ((words.Contains("اگر") || words.Contains("اگه")) && (words.Any(MoveWords.Contains) || words.Contains("برسد") || words.Contains("برسه")))
            Add(T.ScenarioAnalysis);
        if (words.Contains("نوسان")) Add(T.Volatility);
        if (words.Any(word => word is "ارزان" or "گران" or "ارزانتر" or "نظری")) Add(T.ValuationCompare);
        if (OptionScreenIntentRules.LooksLikeScreen(text)) Add(T.Screen);
        if (words.Contains("اعمال") && (words.Contains("بفروشم") || words.Contains("کنم"))) Add(T.ExerciseOrSell);
        if (words.Any(word => word is "اسپرد" or "استرادل" or "کالر" or "spread" or "straddle")) Add(T.StrategyCompare);
        if (types.Count == 0) Add(hasContract ? T.ContractAnalysis : T.ChainView);
        return types;
    }

    /// <summary>
    /// The underlying as written: a fixed rule's subject when one reads it, else the word after «اختیار خرید/فروش» or
    /// «سهم/نماد». BUG-142: with the listed underlyings known, a listed word anywhere in the question wins over a cue word
    /// that is not listed («… فکر میکنم وبملت ۱۵٪ رشد کند …» has no cue before «وبملت»).
    /// </summary>
    private static string? Underlying(string text, IReadOnlyList<string> words, IReadOnlyCollection<string>? known)
    {
        var listed = known is { Count: > 0 }
            ? known.Select(FinancialCopilot.Domain.Financial.Services.PersianSymbolNormalizer.Normalize)
                .Where(name => name.Length > 0)
                .ToHashSet(StringComparer.Ordinal)
            : null;
        bool IsListed(string word) =>
            listed is not null && listed.Contains(FinancialCopilot.Domain.Financial.Services.PersianSymbolNormalizer.Normalize(word));

        string? ruled = null;
        if (OptionHedgeIntentRules.TryMatch(text) is { SymbolText.Length: > 0 } hedge) ruled = hedge.SymbolText;
        else if (OptionComparisonIntentRules.TryMatch(text)?.CompanyText is { Length: > 0 } company &&
                 !OptionDomainDetector.IsContractToken(company)) ruled = company;
        if (ruled is not null && (listed is null || IsListed(ruled))) return ruled;

        string? cued = null;
        for (var index = 0; index + 1 < words.Count && cued is null; index++)
        {
            var candidate = words[index + 1];
            var cue = SymbolCues.Contains(words[index]) ||
                      words[index] is "خرید" or "فروش" && index > 0 && words[index - 1] == "اختیار";
            if (cue && Plausible(candidate))
                cued = candidate;
        }

        if (cued is not null && (listed is null || IsListed(cued))) return cued;
        if (listed is not null && words.FirstOrDefault(word => Plausible(word) && IsListed(word)) is { } anywhere) return anywhere;
        return ruled ?? cued;
    }

    private static bool Plausible(string word) =>
        word.Length >= 2 && !NotSymbols.Contains(word) && !OptionTradeVerbs.IsWord(word) && !word.Any(char.IsAsciiDigit) && !IntentValueParsers.JalaliMonths.ContainsKey(word) &&
        !MoveWords.Contains(word);

    private static bool Pair(IReadOnlyList<string> words, string first, string second) =>
        words.Zip(words.Skip(1)).Any(pair => pair.First == first && pair.Second == second);
}
