using System.Globalization;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.FinancialData.Options;
using P = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentParameters;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// Task 3.6: the compact, versioned frame of the last option answer: what a follow-up may inherit, and the steps the
/// answer did not run («بقیه را هم انجام بده»). The same text is the "previous frame" the extractor reads, so inherited
/// words pass the evidence rule. No market data and no figures computed by the model.
/// </summary>
public sealed record OptionDecisionFrame(
    string? Capability,
    string? Underlying,
    string? Contract,
    string? OptionSide,
    IReadOnlyList<int> ExpiryMonths,
    IReadOnlyList<(string Role, decimal Value, IntentMoneyUnit Unit, bool Percent)> Money,
    decimal? MoveFraction,
    string? RiskAppetite,
    string? Goal,
    long? SharesHeld,
    IReadOnlyList<string> Pending,
    long? SharesToAcquire = null)
{
    public const string Version = "v1";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public string Text => string.Join(';', new[]
    {
        Version,
        Capability is { Length: > 0 } capability ? "capability=" + capability : null,
        Underlying is { Length: > 0 } underlying ? "underlying=" + underlying : null,
        Contract is { Length: > 0 } contract ? "contract=" + contract : null,
        OptionSide is { Length: > 0 } side ? "option_side=" + side : null,
        ExpiryMonths.Count > 0 ? "expiry_months=" + string.Join('|', ExpiryMonths.Select(month => month.ToString(Invariant))) : null,
        Money.Count > 0
            ? "money=" + string.Join('|', Money.Select(item => item.Role + ":" + item.Value.ToString(Invariant) + ":" +
                                                               (item.Percent ? "pct" : item.Unit == IntentMoneyUnit.Rial ? "rial" : "toman")))
            : null,
        MoveFraction is { } move ? "move=" + move.ToString(Invariant) : null,
        RiskAppetite is { Length: > 0 } risk ? "risk=" + risk : null,
        Goal is { Length: > 0 } goal ? "goal=" + goal : null,
        SharesHeld is { } shares ? "shares=" + shares.ToString(Invariant) : null,
        SharesToAcquire is { } wanted ? "shares_wanted=" + wanted.ToString(Invariant) : null,
        Pending.Count > 0 ? "pending=" + string.Join('|', Pending) : null
    }.Where(part => part is not null));

    public static OptionDecisionFrame? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0] != Version) return null;
        string? capability = null, underlying = null, contract = null, side = null, risk = null, goal = null;
        var months = new List<int>();
        var money = new List<(string, decimal, IntentMoneyUnit, bool)>();
        decimal? move = null;
        long? shares = null;
        long? wanted = null;
        IReadOnlyList<string> pending = [];
        foreach (var part in parts.Skip(1))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, value) = (part[..separator], part[(separator + 1)..]);
            switch (key)
            {
                case "capability": capability = value; break;
                case "underlying": underlying = value; break;
                case "contract": contract = value; break;
                case "option_side" when value is "call" or "put": side = value; break;
                case "expiry_months":
                    months.AddRange(value.Split('|').Select(item => int.TryParse(item, NumberStyles.None, Invariant, out var month) ? month : 0)
                        .Where(month => month is >= 1 and <= 12));
                    break;
                case "money":
                    foreach (var item in value.Split('|'))
                    {
                        var pieces = item.Split(':');
                        if (pieces.Length == 3 && decimal.TryParse(pieces[1], NumberStyles.Number, Invariant, out var amount) && amount > 0)
                            money.Add((pieces[0], amount, pieces[2] == "rial" ? IntentMoneyUnit.Rial : IntentMoneyUnit.Toman, pieces[2] == "pct"));
                    }

                    break;
                case "move" when decimal.TryParse(value, NumberStyles.Number, Invariant, out var fraction): move = fraction; break;
                case "risk": risk = value; break;
                case "goal": goal = value; break;
                case "shares" when long.TryParse(value, NumberStyles.None, Invariant, out var held): shares = held; break;
                case "shares_wanted" when long.TryParse(value, NumberStyles.None, Invariant, out var asked) && asked > 0: wanted = asked; break;
                case "pending": pending = value.Split('|', StringSplitOptions.RemoveEmptyEntries); break;
            }
        }

        return new OptionDecisionFrame(capability, underlying, contract, side, months, money, move, risk, goal, shares, pending, wanted);
    }

    /// <summary>
    /// The frame of the active option task as the task state keeps it today (capability, the symbol slot and the request
    /// slot of Features 168/170/171/172/188). Null when the active task is not an option task.
    /// </summary>
    public static OptionDecisionFrame? FromTaskState(string? activeCapability, string? symbol, string? requestSlot)
    {
        if (!OptionDomainDetector.IsOptionCapability(activeCapability))
            return null;
        string? side = null;
        var months = new List<int>();
        long? shares = null;
        var (_, contract) = OptionAnalyticsRequest.ParseSlot(requestSlot);
        if (activeCapability == OptionComparisonCapability.Code)
        {
            var comparison = OptionComparisonRequest.ParseSlot(requestSlot, symbol);
            side = comparison.View == OptionComparisonView.Put ? "put" : "call";
            if (comparison.ExpiryMonth is { } month) months.Add(month);
            contract ??= comparison.ContractSymbol;
        }
        else if (activeCapability == OptionAnalyticsCapability.HedgeCode)
        {
            var hedge = OptionHedgeSpec.Parse(requestSlot);
            side = "put";
            shares = hedge.Shares;
            if (hedge.ExpiryMonths is { Count: > 0 } hedgeMonths) months.AddRange(hedgeMonths);
        }

        else if (activeCapability == OptionsDomainHandover.SelectionCode)
        {
            // BUG-140: a follow-up of a selection answer keeps its side, months, money, move, goal and shares.
            var spec = FinancialCopilot.Application.AI.Orchestration.OptionSelectionSpec.Parse(requestSlot);
            var selectionMoney = new List<(string, decimal, IntentMoneyUnit, bool)>();
            if (spec.CapitalRial is { } capital) selectionMoney.Add((P.TotalCapital, capital, IntentMoneyUnit.Rial, false));
            if (spec.AllocationRial is { } allocation) selectionMoney.Add((P.OptionBudget, allocation, IntentMoneyUnit.Rial, false));
            if (spec.MaxLossRial is { } loss) selectionMoney.Add((P.MaxLoss, loss, IntentMoneyUnit.Rial, false));
            return new OptionDecisionFrame(activeCapability, symbol, contract, spec.Right == FinancialCopilot.Domain.Financial.Options.Pricing.OptionRight.Put ? "put" : "call",
                spec.ExpiryMonths ?? [], selectionMoney, spec.ExpectedMove,
                spec.Appetite switch
                {
                    FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.Low => "low",
                    FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.Medium => "medium",
                    FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.High => "high",
                    _ => null
                },
                spec.GoalStated
                    ? spec.Goal == FinancialCopilot.Domain.Financial.Options.Selection.SelectionGoal.AcquireUnderlying ? "acquire_underlying" : "trade_profit"
                    : null,
                spec.SharesHeld, [], spec.SharesToAcquire);
        }

        // A frame this pack wrote (slice 2 keeps it in the request slot after «f196=»).
        if (requestSlot?.IndexOf("f196=", StringComparison.Ordinal) is { } at and >= 0 &&
            Parse(requestSlot[(at + 5)..].Replace(',', ';')) is { } own)
            return own with { Capability = activeCapability, Underlying = own.Underlying ?? symbol };

        return new OptionDecisionFrame(activeCapability, symbol, contract, side, months, [], null, null, null, shares, []);
    }

    /// <summary>A follow-up keeps what it does not change: explicit new values replace, the rest is inherited.</summary>
    public OptionIntentReading Fill(OptionIntentReading reading)
    {
        var money = reading.Money.Count > 0
            ? reading.Money
            : Money.Select(item => new OptionMoney(
                    "(" + item.Role + ")",
                    item.Role,
                    item.Percent ? null : new IntentAmount(item.Value, item.Unit),
                    item.Percent ? new IntentPercent(item.Value, null) : null,
                    IntentValueProblem.None,
                    false))
                .ToArray();
        var move = reading.MovePercent;
        var direction = reading.Direction;
        if (move is null && MoveFraction is { } fraction && reading.TargetPrice is null)
        {
            move = new IntentPercent(Math.Abs(fraction) * 100m, Math.Sign(fraction) is var sign && sign != 0 ? sign : null);
            direction ??= fraction > 0 ? "up" : fraction < 0 ? "down" : "flat";
        }

        return reading with
        {
            Underlying = reading.Underlying ?? (reading.Contract is null ? Underlying : null),
            Contract = reading.Contract ?? (reading.Underlying is null ? Contract : null),
            OptionSide = reading.OptionSide ?? OptionSide,
            ExpiryMonths = reading.ExpiryMonths.Count > 0 || reading.RelativeExpiry != IntentRelativeExpiry.None ? reading.ExpiryMonths : ExpiryMonths,
            Money = money,
            MovePercent = move,
            Direction = direction,
            RiskAppetite = reading.RiskAppetite ?? RiskAppetite,
            Goal = reading.Goal ?? Goal,
            SharesHeld = reading.SharesHeld ?? SharesHeld,
            SharesToAcquire = reading.SharesToAcquire ?? SharesToAcquire
        };
    }

    /// <summary>The frame a plan leaves for the next turn (slice 2 stores it; slice 1 uses it in tests and telemetry).</summary>
    public static OptionDecisionFrame FromReading(OptionsReading reading, IntentPlan plan, string? capability)
    {
        var primary = reading.Intents.FirstOrDefault(intent => intent.Role == IntentRole.Primary) ?? reading.Intents.FirstOrDefault();
        var money = primary?.Money.Where(item => item.IsFirm)
            .Select(item => (item.Role, item.Percent?.Magnitude ?? item.Amount!.Value, item.Amount?.Unit ?? IntentMoneyUnit.None, item.Percent is not null))
            .ToArray() ?? [];
        return new OptionDecisionFrame(
            capability,
            primary?.Underlying,
            primary?.Contract,
            primary?.OptionSide,
            primary?.ExpiryMonths ?? [],
            money,
            primary?.SignedMoveFraction,
            primary?.RiskAppetite,
            primary?.Goal,
            primary?.SharesHeld,
            plan.NotExecuted.Select(step => step.IntentType).Distinct().ToArray(),
            primary?.SharesToAcquire);
    }
}
