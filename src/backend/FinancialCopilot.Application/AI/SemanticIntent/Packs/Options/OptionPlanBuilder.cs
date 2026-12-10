using System.Globalization;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using T = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentTypes;
using P = FinancialCopilot.Application.AI.SemanticIntent.Packs.Options.OptionIntentParameters;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>The request an option step carries to an existing executor (Features 168/170/171/172/188).</summary>
public sealed record OptionStepPayload(OptionAnalyticsRequest? Analytics, OptionComparisonRequest? Comparison) : IntentStepPayload
{
    public string CapabilityCode => Analytics?.CapabilityCode ?? OptionComparisonCapability.Code;
}

/// <summary>
/// Task 3.5 (design §7): every validated intent becomes a step on an existing request; intents no tool answers yet are
/// kept and announced with their parameters. Pure and table-driven.
/// </summary>
public static class OptionPlanBuilder
{
    public const string SelectionNotYet = "selection_not_available";
    public const string NotSupportedYet = "not_supported_yet";
    public const string GeneralRoute = "general_route";
    public const string ScreenUnread = "screen_filters_unread";

    private const int AnswerCredits = 1;
    private const int HedgeCredits = 3;
    private const int SelectionCredits = 3;

    public static IntentPlan Build(OptionsReading reading, IntentTurnContext turn, int executionLimit, IReadOnlyList<IntentDroppedField> dropped)
    {
        var ordered = reading.Intents
            .OrderBy(intent => intent.Role == IntentRole.Primary ? 0 : 1)
            .ToArray();
        var steps = ordered.Select(intent => Step(intent, turn)).ToArray();
        var assumptions = reading.Assumptions.ToList();
        if (ordered.Any(intent => intent.RelativeExpiry == IntentRelativeExpiry.Next))
            assumptions.Add("relative_expiry_all_listed");
        var plan = IntentPlan.Create(OptionsIntentPack.PackCode, steps, reading.Mode, executionLimit, assumptions.Distinct().ToArray(), dropped,
            reading.UnsupportedParts);
        return WithNotRunAnnounced(plan);
    }

    /// <summary>
    /// Feature 196 S2 (C1, design §9.2 item 6): a selection answer lists the asked parts of the same question that did not
    /// run, so they travel with its request.
    /// </summary>
    private static IntentPlan WithNotRunAnnounced(IntentPlan plan)
    {
        var steps = plan.Steps.ToArray();
        for (var index = 0; index < steps.Length; index++)
        {
            if (steps[index] is not { Status: IntentStepStatus.Execute, Payload: OptionStepPayload { Analytics.Selection: { } spec } payload } step)
                continue;
            var notRun = plan.NotExecuted
                .Select(other => new OptionSelectionNotRunStep(other.IntentType, other.Reason ?? other.Status.ToString().ToLowerInvariant()))
                .ToArray();
            if (notRun.Length == 0) continue;
            steps[index] = step with { Payload = payload with { Analytics = payload.Analytics! with { Selection = spec with { NotRun = notRun } } } };
        }

        return plan with { Steps = steps };
    }

    private static IntentPlanStep Step(OptionIntentReading intent, IntentTurnContext turn)
    {
        var parameters = Display(intent);
        IntentPlanStep Run(string capability, OptionStepPayload payload, int credits, IReadOnlyList<string>? missing = null) =>
            new(0, intent.Type, capability, IntentStepStatus.Execute, parameters, null, credits, payload, missing);
        IntentPlanStep NotRun(IntentStepStatus status, string? capability, string reason, IReadOnlyList<string>? missing = null) =>
            new(0, intent.Type, capability, status, parameters, reason, 0, null, missing);

        var hasSubject = intent.Underlying is not null || intent.Contract is not null && T.ContractIsEnough(intent.Type);
        // BUG-142: a selection without its symbol runs too: the selection answer asks for the symbol free of charge and keeps
        // the understood values, so the bare symbol reply completes it (as the hedge does, BUG-131).
        if (T.NeedsUnderlying(intent.Type) && !hasSubject &&
            intent.Type is not (T.ChainView or T.CoveredCall or T.Hedge or T.ContractSelection or T.PositionSizing or T.ScenarioAnalysis))
            return NotRun(IntentStepStatus.NeedsInput, CapabilityOf(intent.Type), "underlying_missing", [P.Underlying]);

        var month = intent.ExpiryMonths.Count == 1 ? intent.ExpiryMonths[0] : (int?)null;
        var quantity = intent.ContractsQuantity is { } count and >= 1 and <= ContractAnalyticsCalculator.MaxQuantity ? (int)count : 1;
        switch (intent.Type)
        {
            case T.ChainView:
            case T.CoveredCall:
            {
                var view = intent.Type == T.CoveredCall ? OptionComparisonView.CoveredCall
                    : intent.OptionSide == "put" ? OptionComparisonView.Put
                    : OptionComparisonView.Call;
                var request = new OptionComparisonRequest(view, intent.Underlying ?? intent.Contract, quantity, month,
                    NearestExpiryOnly: intent.RelativeExpiry == IntentRelativeExpiry.Nearest);
                return Run(OptionComparisonCapability.Code, new OptionStepPayload(null, request), AnswerCredits,
                    intent.Underlying is null && intent.Contract is null ? [P.Underlying] : null);
            }

            case T.ContractAnalysis:
                return intent.Contract is { } contract
                    ? Run(OptionAnalyticsCapability.ContractAnalysisCode,
                        new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.ContractAnalysis, contract, quantity), null), AnswerCredits)
                    : NotRun(IntentStepStatus.NeedsInput, OptionAnalyticsCapability.ContractAnalysisCode, "contract_missing", [P.Contract]);

            case T.Volatility:
                return Run(OptionAnalyticsCapability.VolatilityCode,
                    new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.Volatility, intent.Underlying ?? intent.Contract!), null), AnswerCredits);

            case T.ScenarioAnalysis when intent.Contract is { } scenarioContract:
                return Run(OptionAnalyticsCapability.ScenarioCode,
                    new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.Scenario, scenarioContract, quantity, null, Scenario(intent)), null),
                    AnswerCredits);

            case T.ScenarioAnalysis:
            case T.ContractSelection:
            case T.PositionSizing:
                // Feature 196 S2: many contracts under the user's criteria is the selection engine.
                return Run(OptionAnalyticsCapability.SelectionCode,
                    new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.Selection, intent.Underlying ?? string.Empty,
                        Selection: Selection(intent)), null), SelectionCredits,
                    intent.Underlying is null ? [P.Underlying] : null);

            case T.ValuationCompare:
            {
                var values = new OptionScreenRequestValues(
                    Right: intent.OptionSide switch { "call" => OptionRight.Call, "put" => OptionRight.Put, _ => null },
                    SortKey: OptionScreenSortKey.Difference,
                    SortDirection: OptionScreenSortDirection.Descending);
                var underlying = intent.Underlying ?? string.Empty;
                return Run(OptionAnalyticsCapability.ScreenCode,
                    new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.Screen, underlying, Screen: new OptionScreenSpec(values, intent.Underlying)), null),
                    AnswerCredits);
            }

            case T.Screen:
                return OptionScreenIntentRules.TryMatch(turn.Message) is { } screen
                    ? Run(OptionAnalyticsCapability.ScreenCode, new OptionStepPayload(screen, null), AnswerCredits)
                    : NotRun(IntentStepStatus.Unsupported, OptionAnalyticsCapability.ScreenCode, ScreenUnread);

            case T.UnderlyingsList:
            {
                var side = intent.OptionSide switch { "put" => OptionUnderlyingsSide.Puts, "call" => OptionUnderlyingsSide.Calls, _ => OptionUnderlyingsSide.Any };
                return Run(OptionAnalyticsCapability.UnderlyingsCode,
                    new OptionStepPayload(new OptionAnalyticsRequest(OptionAnalyticsKind.Underlyings, string.Empty, UnderlyingsSide: side), null), 0);
            }

            case T.Hedge:
                return Run(OptionAnalyticsCapability.HedgeCode,
                    new OptionStepPayload(OptionHedgeIntentRules.ToRequest(intent.Underlying ?? string.Empty, Hedge(intent)), null), HedgeCredits,
                    intent.Underlying is null ? [P.Underlying] : null);

            case T.Education:
                return NotRun(IntentStepStatus.Unsupported, null, GeneralRoute);

            default:
                return NotRun(IntentStepStatus.Unsupported, null, NotSupportedYet);
        }
    }

    private static string? CapabilityOf(string type) => type switch
    {
        T.ContractSelection or T.PositionSizing or T.ScenarioAnalysis => OptionsDomainHandover.SelectionCode,
        T.Volatility => OptionAnalyticsCapability.VolatilityCode,
        T.Hedge => OptionAnalyticsCapability.HedgeCode,
        T.ChainView or T.CoveredCall => OptionComparisonCapability.Code,
        _ => null
    };

    /// <summary>
    /// Feature 171's spec from the reading. A move whose direction was not said is shown both ways rather than guessed; a
    /// target price is used only with its unit (G3).
    /// </summary>
    private static OptionScenarioSpec Scenario(OptionIntentReading intent)
    {
        OptionStance? stance = intent.TradeSide switch { "write" => OptionStance.Short, "buy" or "hold" => OptionStance.Long, _ => null };
        var moves = new List<decimal>();
        if (intent.SignedMoveFraction is { } move)
            moves.Add(move);
        else if (intent.MovePercent is { } unsigned)
        {
            moves.Add(unsigned.Magnitude / 100m);
            moves.Add(-unsigned.Magnitude / 100m);
        }

        var targets = intent.TargetPrice?.Rial is { } rial ? new[] { rial } : [];
        var entry = intent.EntryPrice?.Rial;
        return new OptionScenarioSpec(stance, entry, moves, targets, [], []);
    }

    /// <summary>
    /// Feature 196 S2: the selection inputs. Only firm money is used (G3), each in its own role; capital is never an
    /// allocation (OQ-449 rev 2); a percentage loss is not turned into an amount here (its base is not certain).
    /// </summary>
    private static OptionSelectionSpec Selection(OptionIntentReading intent)
    {
        decimal? Firm(string role) => intent.MoneyOf(role) is { IsFirm: true, Amount.Rial: { } rial } && rial > 0 ? rial : null;
        // Shares to buy through the options (BUG-140, OQ-463) state the acquisition goal by themselves.
        var acquiring = intent.Goal == "acquire_underlying" || intent.Goal is null && intent.SharesToAcquire is > 0;
        var goalStated = intent.Goal is "trade_profit" or "acquire_underlying" || acquiring;
        return new OptionSelectionSpec(
            intent.OptionSide == "put" ? OptionRight.Put : OptionRight.Call,
            intent.ExpiryMonths.Count > 0 ? intent.ExpiryMonths : null,
            acquiring
                ? FinancialCopilot.Domain.Financial.Options.Selection.SelectionGoal.AcquireUnderlying
                : FinancialCopilot.Domain.Financial.Options.Selection.SelectionGoal.TradeProfit,
            goalStated,
            Firm(P.TotalCapital),
            Firm(P.OptionBudget),
            Firm(P.MaxLoss),
            intent.SignedMoveFraction is { } move && move > -1m ? move : null,
            intent.TargetPrice?.Rial is { } target && target > 0 ? target : null,
            intent.RiskAppetite switch
            {
                "low" => FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.Low,
                "medium" => FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.Medium,
                "high" => FinancialCopilot.Domain.Financial.Options.Selection.RiskLevel.High,
                _ => null
            },
            intent.SharesHeld is > 0 ? intent.SharesHeld : null,
            SharesToAcquire: intent.SharesToAcquire is > 0 ? intent.SharesToAcquire : null,
            // «سررسید بعدی» (owner 2026-12-09): all listed expiries stay; the nearest is marked as the one asked.
            NextExpiryAsked: intent.ExpiryMonths.Count == 0 && intent.RelativeExpiry is IntentRelativeExpiry.Next or IntentRelativeExpiry.Nearest);
    }

    private static OptionHedgeSpec Hedge(OptionIntentReading intent)
    {
        static OptionHedgeMoney? Money(IntentAmount? amount) => amount is null
            ? null
            : new OptionHedgeMoney(amount.Value, amount.Unit switch
            {
                IntentMoneyUnit.Rial => OptionHedgeMoneyUnit.Rial,
                IntentMoneyUnit.Toman => OptionHedgeMoneyUnit.Toman,
                _ => OptionHedgeMoneyUnit.None
            });

        var budget = intent.MoneyOf(P.OptionBudget);
        var loss = intent.MoneyOf(P.MaxLoss);
        var holding = intent.MoneyOf(P.HoldingValue);
        // A number the rules could not read as one value is never placed (BUG-131 rule, G3).
        var unplaced = intent.Money.Any(item => item.Problem is IntentValueProblem.SeveralNumbers or IntentValueProblem.ConflictingUnits || item.Ambiguous);
        return new OptionHedgeSpec(
            Shares: intent.SharesHeld,
            Amount: intent.SharesHeld is null ? Money(holding?.Amount) : null,
            EntryPrice: Money(intent.EntryPrice),
            Budget: Money(budget?.Amount),
            LossPercent: loss?.Percent?.Magnitude,
            LossAmount: Money(loss?.Amount),
            LossBaseline: intent.EntryPrice is not null && loss is not null ? FinancialCopilot.Domain.Financial.Options.Hedging.HedgeBaseline.Entry : null,
            ExpiryMonths: intent.ExpiryMonths.Count > 0 ? intent.ExpiryMonths : null,
            Problem: unplaced ? OptionHedgeSpec.UnplacedNumberProblem : null);
    }

    /// <summary>The understood values as display pairs (chips, the not-executed list and the corpus).</summary>
    private static IReadOnlyDictionary<string, string> Display(OptionIntentReading intent)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) values[name] = value;
        }

        Add(P.Underlying, intent.Underlying);
        Add(P.Contract, intent.Contract);
        Add(P.OptionSide, intent.OptionSide);
        Add(P.TradeSide, intent.TradeSide);
        Add(P.Expiry, intent.ExpiryMonths.Count > 0
            ? string.Join('|', intent.ExpiryMonths.Select(month => month.ToString(CultureInfo.InvariantCulture)))
            : intent.RelativeExpiry != IntentRelativeExpiry.None ? intent.RelativeExpiry.ToString().ToLowerInvariant() : null);
        foreach (var money in intent.Money)
            Add(P.Money + "." + money.Role, money.IsFirm
                ? money.Percent is { } percent ? percent.Magnitude.ToString(CultureInfo.InvariantCulture) + "%"
                : money.Amount!.Rial!.Value.ToString(CultureInfo.InvariantCulture) + " rial"
                : "unresolved:" + money.Issue);
        Add(P.SharesHeld, intent.SharesHeld?.ToString(CultureInfo.InvariantCulture));
        Add(P.SharesToAcquire, intent.SharesToAcquire?.ToString(CultureInfo.InvariantCulture));
        Add(P.ContractsQuantity, intent.ContractsQuantity?.ToString(CultureInfo.InvariantCulture));
        Add(P.ExpectedMove, intent.SignedMoveFraction?.ToString(CultureInfo.InvariantCulture) ??
                            (intent.TargetPrice?.Rial is { } rial ? rial.ToString(CultureInfo.InvariantCulture) + " rial" : null));
        Add(P.RiskAppetite, intent.RiskAppetite);
        Add(P.Goal, intent.Goal);
        return values;
    }
}
