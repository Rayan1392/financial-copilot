using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using P = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentParameters;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// One money value with its role. <see cref="IsFirm"/> follows Gate B addition G3: a value is used as firm only with one
/// number, a known unit (or a percentage), a known role and no ambiguity; anything else is shown as unresolved or asked.
/// </summary>
public sealed record OptionMoney(
    string Text,
    string Role,
    IntentAmount? Amount,
    IntentPercent? Percent,
    IntentValueProblem Problem,
    bool Ambiguous)
{
    public bool IsFirm => Problem == IntentValueProblem.None && !Ambiguous && Role != P.UnknownRole &&
                          (Percent is not null || Amount is { Unit: not IntentMoneyUnit.None });

    /// <summary>Why the value is not firm, for the answer and the corpus.</summary>
    public string? Issue => IsFirm ? null
        : Ambiguous ? "ambiguous"
        : Problem != IntentValueProblem.None ? Problem.ToString()
        : Role == P.UnknownRole ? "role_unknown"
        : "unit_missing";
}

/// <summary>One asked intent with its parsed, validated values (C1: each intent has its own).</summary>
public sealed record OptionIntentReading(
    string Type,
    IntentRole Role,
    string? Underlying,
    string? Contract,
    string? OptionSide,
    string? TradeSide,
    IReadOnlyList<OptionMoney> Money,
    long? SharesHeld,
    long? ContractsQuantity,
    IReadOnlyList<int> ExpiryMonths,
    IntentRelativeExpiry RelativeExpiry,
    string? Direction,
    IntentPercent? MovePercent,
    IntentAmount? TargetPrice,
    string? RiskAppetite,
    string? Goal,
    IntentAmount? EntryPrice,
    IReadOnlyList<string> Problems,
    long? SharesToAcquire = null)
{
    public OptionMoney? MoneyOf(string role) => Money.FirstOrDefault(money => money.Role == role);

    /// <summary>The move as a signed fraction («۱۵ درصد رشد» → 0.15), when its direction is known.</summary>
    public decimal? SignedMoveFraction => MovePercent?.Signed is { } signed ? signed / 100m
        : MovePercent is { Sign: null } percent && Direction is "up" or "down" ? (Direction == "up" ? 1 : -1) * percent.Magnitude / 100m
        : null;
}

public sealed record OptionsReading(
    IReadOnlyList<OptionIntentReading> Intents,
    IntentPlanMode Mode,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> UnsupportedParts,
    bool IsFollowUp,
    OptionDecisionFrame? PreviousFrame,
    bool RunRest) : IntentPackReading;

/// <summary>
/// Task 3.4: the options pack's rules after the shared schema and evidence checks. Values are parsed by the backend;
/// money roles are never upgraded; a fall below zero is invalid; a maximum loss above the stated capital is a problem;
/// follow-ups take only what the frame holds and the message does not change (task 3.6).
/// </summary>
public static class OptionsReadingRules
{
    private static readonly HashSet<string> SymbolFillers = new(StringComparer.Ordinal)
    {
        "نماد", "سهم", "سهام", "شرکت", "صندوق", "symbol", "روی", "در", "برای"
    };

    public static OptionsReading Read(IntentEnvelope envelope, IntentTurnContext turn, IList<IntentDroppedField> dropped)
    {
        var frame = OptionDecisionFrame.Parse(turn.PreviousFrame);
        var runRest = frame is { Pending.Count: > 0 } && IsRunRest(turn.Message);
        var readings = new List<OptionIntentReading>();
        foreach (var intent in envelope.Intents)
            readings.Add(ReadIntent(intent, envelope, dropped, envelope.IsFollowUp ? frame : null));

        if (runRest)
            readings = frame!.Pending.Select(type => FromFrame(type, frame)).ToList();

        var mode = IntentPlanMode.Alternatives;
        var modeField = envelope.Shared.TryGetValue(P.PlanMode, out var shared) ? shared.FirstOrDefault()
            : envelope.Intents.SelectMany(intent => intent.Values(P.PlanMode, envelope)).FirstOrDefault();
        // G1: allocation only when the user said the positions are taken together (the evidence rule already checked it).
        if (modeField is { Value: "allocation", Status: IntentFieldStatus.Stated, Evidence.Length: > 0 })
            mode = IntentPlanMode.Allocation;

        var assumptions = new List<string>();
        foreach (var reading in readings)
            if (reading.Type is OptionIntentTypes.ContractSelection or OptionIntentTypes.ChainView && reading.OptionSide is null &&
                reading.Goal != "protect_holding")
                assumptions.Add("option_side_call_assumed");

        return new OptionsReading(readings, mode, assumptions.Distinct().ToArray(), envelope.UnsupportedParts, envelope.IsFollowUp, frame, runRest);
    }

    private static OptionIntentReading ReadIntent(IntentItem intent, IntentEnvelope envelope, IList<IntentDroppedField> dropped, OptionDecisionFrame? frame)
    {
        var problems = new List<string>();
        string? Text(string name) => intent.First(name, envelope) is { HasValue: true } field ? field.Text ?? field.Value : null;
        string? Value(string name) => intent.First(name, envelope).Value;
        IntentField Field(string name) => intent.First(name, envelope);

        var underlying = CleanSymbol(Text(P.Underlying));
        var contract = CleanSymbol(Text(P.Contract));
        if (underlying is not null && OptionDomainDetector.IsContractToken(underlying) && contract is null)
        {
            contract = underlying;
            underlying = null;
        }

        if (contract is not null && !OptionDomainDetector.IsContractToken(contract))
        {
            dropped.Add(new IntentDroppedField(intent.Type, P.Contract, "not_a_contract_symbol"));
            underlying ??= contract;
            contract = null;
        }

        var money = new List<OptionMoney>();
        foreach (var field in intent.Values(P.Money, envelope).Where(field => field.HasValue))
        {
            var role = field.Role ?? P.UnknownRole;
            var text = field.Text ?? string.Empty;
            if (IntentValueParsers.IsPercent(text))
            {
                var percent = IntentValueParsers.Percent(text);
                money.Add(new OptionMoney(text, role, null, percent.Value, percent.Problem, field.Status == IntentFieldStatus.Ambiguous));
            }
            else
            {
                var amount = IntentValueParsers.Amount(text);
                money.Add(new OptionMoney(text, role, amount.Value, null, amount.Problem, field.Status == IntentFieldStatus.Ambiguous));
            }
        }

        foreach (var item in money.Where(item => !item.IsFirm))
            problems.Add("money_" + item.Role + ":" + item.Issue);

        // A maximum loss above the stated capital cannot be met.
        if (money.FirstOrDefault(item => item.Role == P.MaxLoss && item.IsFirm && item.Amount is not null) is { Amount.Rial: { } lossRial } &&
            money.FirstOrDefault(item => item.Role == P.TotalCapital && item.IsFirm && item.Amount is not null) is { Amount.Rial: { } capitalRial } &&
            lossRial > capitalRial)
            problems.Add("max_loss_above_capital");

        long? Count(string name)
        {
            if (Text(name) is not { } text) return null;
            var parsed = IntentValueParsers.Count(text);
            if (parsed.Ok && Field(name).Status != IntentFieldStatus.Ambiguous) return parsed.Value!.Value;
            problems.Add(name + ":" + (Field(name).Status == IntentFieldStatus.Ambiguous ? "ambiguous" : parsed.Problem.ToString()));
            return null;
        }

        var shares = Count(P.SharesHeld);
        var sharesWanted = Count(P.SharesToAcquire);
        var quantity = Count(P.ContractsQuantity);

        var expiryField = Field(P.Expiry);
        var months = expiryField.Text is { } expiryText ? IntentValueParsers.JalaliMonthsOf(expiryText) : [];
        var relative = expiryField.Value switch
        {
            "next" => IntentRelativeExpiry.Next,
            "nearest" => IntentRelativeExpiry.Nearest,
            "same_as_before" => IntentRelativeExpiry.SameAsBefore,
            _ => expiryField.Text is { } relativeText ? IntentValueParsers.RelativeExpiry(relativeText) : IntentRelativeExpiry.None
        };
        if (expiryField.HasValue && months.Count == 0 && relative == IntentRelativeExpiry.None)
            problems.Add("expiry_unread");

        var direction = Value(P.Direction);
        IntentPercent? move = null;
        IntentAmount? target = null;
        if (Text(P.ExpectedMove) is { } moveText)
        {
            if (IntentValueParsers.IsPercent(moveText))
            {
                var percent = IntentValueParsers.Percent(moveText);
                if (percent.Ok) move = percent.Value;
                else problems.Add("expected_move:" + percent.Problem);
            }
            else
            {
                var amount = IntentValueParsers.Amount(moveText);
                if (amount.Ok && amount.Value!.Unit != IntentMoneyUnit.None) target = amount.Value;
                else problems.Add("expected_move:" + (amount.Ok ? "unit_missing" : amount.Problem.ToString()));
            }
        }

        var signedMove = move?.Signed ?? (move is not null && direction is "up" or "down" ? (direction == "up" ? 1 : -1) * move.Magnitude : null);
        if (signedMove is <= -100m)
        {
            problems.Add("move_below_zero");
            move = null;
        }
        else if (move is { Sign: null } && direction is null)
            problems.Add("move_direction_unknown");

        IntentAmount? entry = null;
        if (Text(P.EntryPrice) is { } entryText)
        {
            var amount = IntentValueParsers.Amount(entryText);
            if (amount.Ok) entry = amount.Value;
            else problems.Add("entry_price:" + amount.Problem);
        }

        var reading = new OptionIntentReading(
            intent.Type,
            intent.Role,
            underlying,
            contract,
            Value(P.OptionSide),
            Value(P.TradeSide),
            money,
            shares,
            quantity,
            months,
            relative,
            direction,
            move,
            target,
            Value(P.RiskAppetite),
            Value(P.Goal),
            entry,
            problems,
            sharesWanted);
        return frame is null ? reading : frame.Fill(reading);
    }

    private static OptionIntentReading FromFrame(string type, OptionDecisionFrame frame) =>
        frame.Fill(new OptionIntentReading(type, IntentRole.Primary, null, null, null, null, [], null, null, [],
            IntentRelativeExpiry.None, null, null, null, null, null, null, []));

    /// <summary>«بقیه را هم انجام بده»، «بقیه رو هم بگو»: run the steps the last answer did not.</summary>
    public static bool IsRunRest(string message)
    {
        var tokens = OptionDomainDetector.Tokens(message);
        return tokens.Count <= 8 && tokens.Contains("بقیه") ||
               tokens.Contains("باقی") && tokens.Count <= 8 ||
               tokens.Count <= 6 && tokens.Contains("rest");
    }

    private static string? CleanSymbol(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // BUG-151: a model span «بگیرم» (or «وبملت را بگیرم») never becomes the underlying.
        var tokens = OptionDomainDetector.Tokens(text);
        var verbs = OptionTradeVerbs.Mark(tokens);
        var words = tokens.Where((word, index) => !verbs[index] && !SymbolFillers.Contains(word)).ToArray();
        return words.Length == 0 ? null : string.Join(' ', words);
    }
}
