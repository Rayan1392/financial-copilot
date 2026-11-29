using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// The parameters of a scenario question (Feature 171) as they travel in the task state: the stance and entry price
/// (null = not given), and the axes the user asked for. Empty axes mean the defaults.
/// </summary>
public sealed record OptionScenarioSpec(
    OptionStance? Stance,
    decimal? EntryPrice,
    IReadOnlyList<decimal> Moves,
    IReadOnlyList<decimal> TargetPrices,
    IReadOnlyList<int> Days,
    IReadOnlyList<decimal> VolatilityShifts)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static readonly OptionScenarioSpec Default = new(null, null, [], [], [], []);

    public bool HasAxes => Moves.Count > 0 || TargetPrices.Count > 0 || Days.Count > 0 || VolatilityShifts.Count > 0;

    /// <summary>«pos=short;entry=800;moves=0.1|-0.05;targets=3000;days=20;dvol=10»; empty parts are left out.</summary>
    public string SlotParts => string.Join(';', new[]
    {
        Stance is { } stance ? "pos=" + OptionAnalyticsCodes.Of(stance) : null,
        EntryPrice is { } entry ? "entry=" + entry.ToString(Invariant) : null,
        List("moves", Moves.Select(value => value.ToString(Invariant))),
        List("targets", TargetPrices.Select(value => value.ToString(Invariant))),
        List("days", Days.Select(value => value.ToString(Invariant))),
        List("dvol", VolatilityShifts.Select(value => value.ToString(Invariant)))
    }.Where(part => part is not null));

    /// <summary>Reads the scenario parts of a slot; unknown or malformed parts are ignored.</summary>
    public static OptionScenarioSpec Parse(string? slot)
    {
        var spec = Default;
        foreach (var part in (slot ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, text) = (part[..separator], part[(separator + 1)..]);
            spec = key switch
            {
                "pos" => spec with { Stance = text switch { "long" => OptionStance.Long, "short" => OptionStance.Short, "covered" => OptionStance.Covered, _ => spec.Stance } },
                "entry" => spec with { EntryPrice = decimal.TryParse(text, NumberStyles.Number, Invariant, out var entry) && entry > 0 ? entry : spec.EntryPrice },
                "moves" => spec with { Moves = Decimals(text) },
                "targets" => spec with { TargetPrices = Decimals(text).Where(value => value > 0).ToArray() },
                "days" => spec with { Days = text.Split('|').Select(value => int.TryParse(value, NumberStyles.None, Invariant, out var day) ? day : -1).Where(day => day >= 0).ToArray() },
                "dvol" => spec with { VolatilityShifts = Decimals(text) },
                _ => spec
            };
        }

        return spec;
    }

    /// <summary>A follow-up keeps the position (stance, entry price) of the earlier answer and asks for new axes.</summary>
    public OptionScenarioSpec FollowedBy(OptionScenarioSpec followUp) => followUp with
    {
        Stance = followUp.Stance ?? Stance,
        EntryPrice = followUp.EntryPrice ?? EntryPrice
    };

    private static string? List(string key, IEnumerable<string> values)
    {
        var text = string.Join('|', values);
        return text.Length == 0 ? null : key + "=" + text;
    }

    private static decimal[] Decimals(string text) =>
        text.Split('|')
            .Select(value => decimal.TryParse(value, NumberStyles.Number, Invariant, out var parsed) ? parsed : (decimal?)null)
            .OfType<decimal>()
            .ToArray();
}

/// <summary>
/// Recognizes scenario questions (Feature 171): one contract symbol with scenario wording — «اگر اخابر ۱۰٪ بالا برود
/// ضمخا۹۰۲۱ چقدر سود می‌دهد؟»، «سود و زیان ضمخا۹۰۲۱ در سررسید»، «سناریوی ضمخا۹۰۲۱»، «ضمخا۹۰۲۱ را با قیمت ۸۰۰
/// خریدم، اگر ۲۰ روز بگذرد چه می‌شود؟» — with position words («فروختم»، «کاورد کال»), a quantity («۵ قرارداد»), a
/// change («۱۰٪ بالا»), a target price («به ۳۰۰۰ برسد»), a number of days and a volatility shift («نوسان ضمنی ۱۰ واحد
/// بالا»). Follow-ups («اگر ۲۰ روز بگذرد؟»، «در سررسید؟») carry the same parts without a contract. Advice wording keeps its
/// own route, and a number the rules cannot place makes the question not a scenario.
/// </summary>
public static class OptionScenarioIntentRules
{
    public const int MaxMessageLength = 160;

    /// <summary>A direct question may name the underlying too («اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ …»).</summary>
    private const int MaxUnplacedWords = 1;

    private static readonly Regex DecimalPoint = new(@"(\d)[\.٫/](\d)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly HashSet<string> ScenarioWords = new(StringComparer.Ordinal)
    {
        "سود", "زیان", "ضرر", "سودوزیان", "سناریو", "سناریوی", "سناریوهای", "payoff", "scenario", "pnl"
    };

    private static readonly HashSet<string> IfWords = new(StringComparer.Ordinal) { "اگر", "اگه", "if", "فرض" };

    private static readonly HashSet<string> ExpiryWords = new(StringComparer.Ordinal) { "سررسید", "انقضا", "expiry" };

    private static readonly HashSet<string> UpWords = new(StringComparer.Ordinal) { "بالا", "رشد", "افزایش", "بیشتر", "زیاد", "up" };

    private static readonly HashSet<string> DownWords = new(StringComparer.Ordinal) { "پایین", "افت", "کاهش", "کمتر", "کم", "ریزش", "down" };

    private static readonly HashSet<string> PercentWords = new(StringComparer.Ordinal) { "درصد", "percent" };

    private static readonly HashSet<string> PointWords = new(StringComparer.Ordinal) { "واحد", "point", "points" };

    private static readonly HashSet<string> VolatilityWords = new(StringComparer.Ordinal) { "نوسان", "نوسانات", "ضمنی", "iv", "volatility" };

    private static readonly HashSet<string> ReachWords = new(StringComparer.Ordinal)
    {
        "برسد", "برسه", "رسید", "شود", "بشه", "شد", "بشود"
    };

    private static readonly HashSet<string> LongWords = new(StringComparer.Ordinal) { "خریدم", "خریدار", "خریده", "long" };

    private static readonly HashSet<string> ShortWords = new(StringComparer.Ordinal) { "فروختم", "فروشنده", "فروخته", "نوشتم", "short", "writer" };

    private static readonly HashSet<string> CoveredWords = new(StringComparer.Ordinal) { "کاورد", "covered", "پوشش", "پوششی", "پوششدار" };

    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "چقدر", "چقدره", "چه", "چی", "میشه", "میشود", "می", "دهد", "میدهد", "میده", "ده", "کند", "میکند", "میکنه", "کنه",
        "برود", "بره", "رود", "بیاید", "بیاد", "بگذرد", "بگذره", "گذشت", "بگذرد", "دیگر", "دیگه", "بعد", "تا", "من", "ام",
        "یک", "یه", "هر", "موقعیت", "پوزیشن", "position", "کال", "پوت", "قیمت", "پایه", "آن", "اون", "این", "حالا", "باشد",
        "باشه", "چطور", "وضعیت", "وضعیتم", "کنم", "کن", "زمان", "روز", "روزها", "هفته", "دار", "داشت", "خواهد", "خواهم",
        "اختیارم", "دارایی", "پرتفوی", "شرایط", "مقدار", "میزان", "سهامم", "سودم", "زیانم", "ضررم", "میکنم", "بشود",
        "برسد", "برسه", "رسید", "شود", "بشه", "شد", "کنید"
    };

    /// <summary>A direct scenario question about one contract, or null.</summary>
    public static OptionAnalyticsRequest? TryMatch(string? message)
    {
        if (Parse(message, followUp: false) is not { } parsed || parsed.Contract is null) return null;
        return new OptionAnalyticsRequest(OptionAnalyticsKind.Scenario, parsed.Contract, parsed.Quantity, null, parsed.Spec);
    }

    /// <summary>A scenario follow-up without a contract («اگر ۲۰ روز بگذرد؟»، «در سررسید؟»), or null.</summary>
    public static (OptionScenarioSpec Spec, int? Quantity)? TryMatchFollowUp(string? message) =>
        Parse(message, followUp: true) is { Contract: null } parsed ? (parsed.Spec, parsed.QuantityGiven ? parsed.Quantity : null) : null;

    private sealed record Parsed(string? Contract, int Quantity, bool QuantityGiven, OptionScenarioSpec Spec);

    private static Parsed? Parse(string? message, bool followUp)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var prepared = DecimalPoint.Replace(AsciiDigits(message), "$1point$2")
            .Replace("٪", " درصد ", StringComparison.Ordinal)
            .Replace("%", " درصد ", StringComparison.Ordinal);
        var tokens = OptionComparisonIntentRules.Tokens(prepared);
        if (tokens.Count == 0 || tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains))
            return null;

        var consumed = new bool[tokens.Count];
        var moves = new List<decimal>();
        var targets = new List<decimal>();
        var days = new List<int>();
        var shifts = new List<decimal>();
        decimal? entry = null;
        OptionStance? stance = null;
        int quantity = 1;
        var quantityGiven = false;
        var hasScenarioWord = false;
        var hasIfWord = false;
        var hasExpiryWord = false;

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (Number(token) is not { } number)
            {
                if (ScenarioWords.Contains(token)) { hasScenarioWord = true; consumed[index] = true; }
                else if (IfWords.Contains(token)) { hasIfWord = true; consumed[index] = true; }
                else if (ExpiryWords.Contains(token)) { hasExpiryWord = true; consumed[index] = true; }
                else if (ShortWords.Contains(token)) { stance = OptionStance.Short; consumed[index] = true; }
                else if (CoveredWords.Contains(token)) { stance = OptionStance.Covered; consumed[index] = true; }
                else if (LongWords.Contains(token)) { stance ??= OptionStance.Long; consumed[index] = true; }
                continue;
            }

            consumed[index] = true;
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            if (next is "قرارداد")
            {
                if (number != decimal.Truncate(number) || number is < 1 or > ContractAnalyticsCalculator.MaxQuantity) return null;
                quantity = (int)number;
                quantityGiven = true;
                consumed[++index] = true;
                continue;
            }

            if (next is "روز" or "هفته")
            {
                if (number != decimal.Truncate(number) || number > 3650) return null;
                days.Add((int)number * (next == "هفته" ? 7 : 1));
                consumed[++index] = true;
                continue;
            }

            var volatilityContext = Near(tokens, index, VolatilityWords, before: 3, after: 0);
            if (next is not null && (PercentWords.Contains(next) || PointWords.Contains(next) && volatilityContext))
            {
                consumed[index + 1] = true;
                var direction = Direction(tokens, consumed, index + 2, index - 1);
                if (direction == 0) return null;
                if (volatilityContext) shifts.Add(direction * number);
                else moves.Add(direction * number / 100m);
                index++;
                continue;
            }

            // «به ۳۰۰۰ برسد»، «قیمت ۳۰۰۰ شود»: a target; «با قیمت ۸۰۰»: the entry price.
            var reaches = Near(tokens, index, ReachWords, before: 0, after: 2);
            var afterPrice = index > 0 && tokens[index - 1] is "قیمت";
            if (reaches && (afterPrice || index > 0 && tokens[index - 1] is "به"))
            {
                targets.Add(number);
                continue;
            }

            if (afterPrice && !reaches)
            {
                entry = number;
                continue;
            }

            // A number the rules cannot place: not a scenario question.
            return null;
        }

        var hasAxis = moves.Count > 0 || targets.Count > 0 || days.Count > 0 || shifts.Count > 0;
        var triggered = hasScenarioWord || hasIfWord && hasAxis || hasExpiryWord && (hasAxis || followUp);
        if (!triggered) return null;

        var contracts = tokens.Where((token, index) => !consumed[index] && OptionAnalyticsIntentRules.IsContractLike(token)).ToArray();
        var unplaced = tokens.Where((token, index) =>
            !consumed[index] && !OptionAnalyticsIntentRules.IsContractLike(token) &&
            !Fillers.Contains(token) && !OptionAnalyticsIntentRules.Fillers.Contains(token) &&
            !UpWords.Contains(token) && !DownWords.Contains(token) && !VolatilityWords.Contains(token)).ToArray();
        if (followUp ? contracts.Length != 0 || unplaced.Length != 0 : contracts.Length != 1 || unplaced.Length > MaxUnplacedWords)
            return null;

        return new Parsed(
            contracts.SingleOrDefault(),
            quantity,
            quantityGiven,
            new OptionScenarioSpec(stance, entry, moves, targets, days, shifts));
    }

    /// <summary>+1 for a rise, −1 for a fall: the first direction word after the number (3 tokens), else just before it.</summary>
    private static int Direction(List<string> tokens, bool[] consumed, int from, int before)
    {
        for (var index = from; index < Math.Min(tokens.Count, from + 3); index++)
        {
            if (UpWords.Contains(tokens[index])) { consumed[index] = true; return 1; }
            if (DownWords.Contains(tokens[index])) { consumed[index] = true; return -1; }
        }

        if (before >= 0 && UpWords.Contains(tokens[before])) { consumed[before] = true; return 1; }
        if (before >= 0 && DownWords.Contains(tokens[before])) { consumed[before] = true; return -1; }
        return 0;
    }

    private static bool Near(List<string> tokens, int index, HashSet<string> words, int before, int after)
    {
        for (var offset = -before; offset <= after; offset++)
        {
            var at = index + offset;
            if (offset != 0 && at >= 0 && at < tokens.Count && words.Contains(tokens[at])) return true;
        }

        return false;
    }

    private static decimal? Number(string token)
    {
        if (token.Length == 0 || !char.IsAsciiDigit(token[0])) return null;
        var text = token.Replace("point", ".", StringComparison.Ordinal);
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string AsciiDigits(string text) => string.Concat(text.Select(character => character switch
    {
        >= '۰' and <= '۹' => (char)('0' + character - '۰'),
        >= '٠' and <= '٩' => (char)('0' + character - '٠'),
        _ => character
    }));
}

/// <summary>Why a scenario answer has no grid; rendered as one sentence and not charged.</summary>
public sealed record OptionScenarioUnavailable(string Subject, OptionScenarioFailure Failure, ScenarioAxesRejection Rejection);

/// <summary>
/// Feature 171: the P&amp;L grid of one position. The dialogue gate looked the contract up and put it, the quantity and
/// the scenario parameters in the metricSet slot. Reads stored data only; no model call produces a figure.
/// </summary>
public sealed class OptionScenarioCapabilityExecutor(IOptionScenarioUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.ScenarioCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var slot = frame.Value(QuerySlotType.MetricSet);
        var (quantity, contractSymbol) = OptionAnalyticsRequest.ParseSlot(slot);
        if (contractSymbol is null)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var spec = OptionScenarioSpec.Parse(slot);
        var outcome = await useCase.ExecuteAsync(
            new OptionScenarioQuery(
                contractSymbol,
                spec.Stance ?? OptionStance.Long,
                quantity,
                spec.EntryPrice,
                spec.Moves,
                spec.TargetPrices,
                spec.Days,
                spec.VolatilityShifts),
            cancellationToken);
        var payload = outcome.Analysis is { } analysis
            ? new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: analysis)
            : null;
        return payload is not null && payload.HasFigures()
            ? Success(frame, payload)
            : NoData(frame, new OptionScenarioUnavailable(
                contractSymbol,
                outcome.Failure == OptionScenarioFailure.None ? OptionScenarioFailure.UnknownContract : outcome.Failure,
                outcome.Rejection));
    }
}
