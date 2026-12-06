using System.Globalization;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Feature 185 rollout: Off changes nothing, Shadow only logs, Enforced charges and shows the note.</summary>
public enum FundFairUseMode
{
    Off,
    Shadow,
    Enforced
}

/// <summary>Which line, if any, goes under a fund answer (Feature 185, OQ-383).</summary>
public enum FundFairUseNoteKind
{
    None,
    NearLimit,
    LastNormalPrice,
    OverLimit
}

/// <summary>A user's fund answers today and the plan's daily limit; null limit means the plan has no limit.</summary>
public sealed record FundFairUseStanding(int AnsweredToday, int? DailyLimit, string? PlanCode);

/// <summary>The price of one fund answer under the fair-use rule.</summary>
public sealed record FundFairUseDecision(
    int Ordinal,
    int? DailyLimit,
    decimal Multiplier,
    decimal Credits,
    bool Multiplied,
    FundFairUseNoteKind Note);

/// <summary>Reads a billing account's fund fair-use standing for the current Tehran day.</summary>
public interface IFundFairUseStandingReader
{
    Task<FundFairUseStanding> ReadAsync(Guid customerAccountId, CancellationToken cancellationToken);
}

/// <summary>
/// Feature 185 (OQ-379–386, Gate B 2026-12-06): each plan gets a daily number of fund answers at the normal price
/// (plan feature <see cref="LimitCapabilityCode"/>); every further fund answer that day costs its normal price × the
/// multiplier. A plan without a limit (Max) is never multiplied. Nothing is blocked.
/// </summary>
public static class FundFairUsePolicy
{
    public const string LimitCapabilityCode = "FundQuestions.FairUseDaily";
    public const decimal MinimumMultiplier = 1m;
    public const decimal MaximumMultiplier = 10m;

    /// <summary>The near-limit line shows for this many last normal-price answers.</summary>
    public const int NearLimitWindow = 2;

    /// <summary>Charged answers that count toward the limit (OQ-381). Free outcomes never reach these statuses.</summary>
    public static IReadOnlySet<string> CountedStatuses { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        FundPortfolioBillingPolicy.AnsweredStatus,
        FundHoldersBillingPolicy.AnsweredStatus,
        // Feature 184 slice 1: «کدام صندوق‌ها سهام سه‌سبز خریدند؟».
        GreenValueBuyersBillingPolicy.FundsAnsweredStatus
    };

    /// <summary>The capabilities whose answers settle with a counted status.</summary>
    public static IReadOnlySet<string> CapabilityCodes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        FundPortfolioCapability.Code,
        FundHoldersCapability.Code,
        GreenValueFundBuyersCapability.Code
    };

    /// <summary>The normal price of one fund answer, used for the hold before execution.</summary>
    public static decimal NormalCredits => Math.Max(Math.Max(FundPortfolioBillingPolicy.CreditsPerAnswer, FundHoldersBillingPolicy.CreditsPerAnswer),
        GreenValueBuyersBillingPolicy.CreditsPerAnswer);

    public static bool IsCounted(string? completionStatus) =>
        completionStatus is not null && CountedStatuses.Contains(completionStatus);

    public static bool IsValidMultiplier(decimal multiplier) => multiplier is >= MinimumMultiplier and <= MaximumMultiplier;

    /// <summary>Plan limits are stored as decimals; a negative or fractional value is read down to a whole count.</summary>
    public static int? ToDailyLimit(decimal? storedLimit) =>
        storedLimit is { } limit ? (int)Math.Max(0m, decimal.Floor(limit)) : null;

    /// <summary>The hold a fund turn needs before execution: the multiplied price once the day's limit is used up.</summary>
    public static decimal? RequiredHold(FundFairUseStanding standing, decimal multiplier) =>
        standing.DailyLimit is { } limit && standing.AnsweredToday >= limit ? NormalCredits * multiplier : null;

    public static FundFairUseDecision Decide(FundFairUseStanding standing, decimal multiplier, decimal normalCredits)
    {
        if (!IsValidMultiplier(multiplier))
            throw new ArgumentOutOfRangeException(nameof(multiplier), multiplier, "The fund fair-use multiplier must be between 1 and 10.");
        ArgumentOutOfRangeException.ThrowIfNegative(normalCredits);
        ArgumentOutOfRangeException.ThrowIfNegative(standing.AnsweredToday);

        var ordinal = standing.AnsweredToday + 1;
        if (standing.DailyLimit is not { } limit)
            return new(ordinal, null, multiplier, normalCredits, false, FundFairUseNoteKind.None);

        if (ordinal > limit)
            return new(ordinal, limit, multiplier, normalCredits * multiplier, true, FundFairUseNoteKind.OverLimit);

        var note = ordinal == limit
            ? FundFairUseNoteKind.LastNormalPrice
            : limit - ordinal < NearLimitWindow ? FundFairUseNoteKind.NearLimit : FundFairUseNoteKind.None;
        return new(ordinal, limit, multiplier, normalCredits, false, note);
    }

    /// <summary>The ledger audit line of a multiplied charge.</summary>
    public static string AuditDescription(FundFairUseDecision decision, string? planCode) =>
        string.Create(CultureInfo.InvariantCulture,
            $"fund-fair-use: answer {decision.Ordinal} of {decision.DailyLimit} today ({planCode ?? "unknown"}), x{decision.Multiplier:0.##}");

    /// <summary>The Persian line under the answer, or null. Numbers come from the decision that charged.</summary>
    public static string? Note(FundFairUseDecision decision)
    {
        var perAnswer = Persian(NormalCredits * decision.Multiplier);
        return decision.Note switch
        {
            FundFairUseNoteKind.NearLimit =>
                $"امروز {Persian(decision.DailyLimit!.Value - decision.Ordinal)} پرسش دیگر در بخش صندوق‌ها با نرخ عادی دارید؛ پس از آن هر پرسش {perAnswer} اعتبار کسر می‌کند.",
            FundFairUseNoteKind.LastNormalPrice =>
                $"این آخرین پرسش امروز با نرخ عادی بود؛ از این پس هر پرسش در بخش صندوق‌ها {perAnswer} اعتبار کسر می‌کند.",
            FundFairUseNoteKind.OverLimit =>
                $"از سقف استفادهٔ منصفانهٔ امروز در بخش صندوق‌ها گذشته‌اید؛ این پاسخ {Persian(decision.Credits)} اعتبار کسر کرد. سقف ساعت ۰۰:۰۰ به وقت تهران نو می‌شود.",
            _ => null
        };
    }

    private static string Persian(decimal value)
    {
        var text = value.ToString("0.##", CultureInfo.InvariantCulture);
        return string.Concat(text.Select(ch => ch is >= '0' and <= '9' ? (char)('۰' + (ch - '0')) : ch == '.' ? '٫' : ch));
    }
}
