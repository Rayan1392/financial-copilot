using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.GreenValuationRanking;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class GreenValuationRankingCapability
{
    public const string Code = "green_valuation_ranking";
}

/// <summary>
/// Feature 190 requirement 5: the fixed rules of «سه سهم سه‌سبز اول رو بگو» / «کدام سهم‌ها سه‌سبزند؟». A message matches
/// when, folded as the Feature 184 rules fold it, it has
/// <list type="bullet">
/// <item>the Feature 184 green phrase (<see cref="GreenValueBuyersIntentRules.IsGreenPhrase"/>, shared),</item>
/// <item>no buyer, fund or major-shareholder word (those belong to the buyer answers), and</item>
/// <item>a list word («کدام», «فهرست», «رتبه», «اول», «سهم‌ها», «سهمی … نشون بده», «معرفی کن» …), a count («سه سهم», «۵ تا») or a row range
/// («ردیف ۶ تا ۱۰», change «paged-paid-list»).</item>
/// </list>
/// The list word keeps a one-share question («اخابر سه‌سبز است؟») with the valuation gauges answer.
/// </summary>
public static class GreenValuationRankingIntentRules
{
    private static readonly string[] ListWords =
    [
        "کدام", "کدوم", "چهسهم", "چهسهام", "فهرست", "لیست", "رتبه", "مرتب", "اول", "برتر", "بهترین", "ارزانترین",
        "سهمها", "سهمهای", "سهامسه", "نمادها", "which", "list", "rank", "top", "sort",
        // BUG-170: «سهمی رو نشون بده که سه گیجش سبز باشه», «سهم‌هایی … را معرفی کن», «سهامی با سه عقربهٔ سبز بیار».
        "سهمی", "سهامی", "نشونبده", "نشانبده", "نشونم", "نشانم", "معرفیکن", "بیار", "پیداکن"
    ];

    private static readonly string[] WeakestWords = ["ضعیفترین", "کمترینفاصله", "weakest"];
    private static readonly string[] SortWords = ["مرتب", "براساس", "رتبه", "sort", "rank", "orderby"];
    private static readonly string[] PeWords = ["p/e", "pe", "پیای", "پیئی"];
    private static readonly string[] PsWords = ["p/s", "ps", "پیاس"];
    private static readonly string[] EquilibriumWords = ["تعادلی"];

    /// <summary>Words a count stands before: «سه سهم», «۵ تا», «ده نماد».</summary>
    private static readonly HashSet<string> CountedWords = new(StringComparer.Ordinal) { "سهم", "سهام", "تا", "نماد", "شرکت" };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["یک"] = 1, ["دو"] = 2, ["سه"] = 3, ["چهار"] = 4, ["پنج"] = 5, ["شش"] = 6, ["شیش"] = 6, ["هفت"] = 7, ["هشت"] = 8,
        ["نه"] = 9, ["ده"] = 10, ["یازده"] = 11, ["دوازده"] = 12, ["سیزده"] = 13, ["چهارده"] = 14, ["پانزده"] = 15,
        ["پونزده"] = 15, ["شانزده"] = 16, ["هفده"] = 17, ["هجده"] = 18, ["هیجده"] = 18, ["نوزده"] = 19, ["بیست"] = 20
    };

    /// <summary>The order and count of a ranking question, or null when the rules do not match.</summary>
    public static GreenRankingRequest? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > GreenValueBuyersIntentRules.MaxMessageLength) return null;
        var text = GreenValueBuyersIntentRules.Fold(message);
        if (!GreenValueBuyersIntentRules.IsGreenPhrase(text) || GreenValueBuyersIntentRules.HasBuyerOrOwnerWord(text)) return null;
        var order = OrderOf(text);
        if (RangeOf(message) is var (from, to)) return GreenRankingRequest.Range(order, from, to);
        var count = CountOf(message);
        if (count is null && !ListWords.Any(text.Contains)) return null;
        return GreenRankingRequest.FirstPage(order, count);
    }

    private static readonly System.Text.RegularExpressions.Regex RangePattern = new(
        @"(?:^|[^0-9])(?:ردیف(?:\s*های)?\s*)?([0-9]{1,3})\s*(?:تا|-|–)\s*([0-9]{1,3})(?![0-9])",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// Change «paged-paid-list»: «ردیف ۶ تا ۱۰» or «۶ تا ۱۰» (digits in any script) → rows 6–10. Null when the message
    /// names no range, or the range is empty (a start of 0 or an end before the start).
    /// </summary>
    internal static (int From, int To)? RangeOf(string message)
    {
        var match = RangePattern.Match(FinancialStatementTableIntentRules.NormalizeText(message));
        if (!match.Success) return null;
        var from = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var to = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        return from >= 1 && to >= from ? (from, to) : null;
    }

    /// <summary>
    /// «ضعیف‌ترین» → weakest gauge; one gauge named with a sort word («مرتب بر اساس P/E») → that gauge; else the average.
    /// </summary>
    internal static ValuationDiscountOrder OrderOf(string folded)
    {
        if (WeakestWords.Any(folded.Contains)) return ValuationDiscountOrder.Weakest;
        if (!SortWords.Any(folded.Contains)) return ValuationDiscountOrder.Average;
        var pe = PeWords.Any(folded.Contains);
        var ps = PsWords.Any(folded.Contains);
        var equilibrium = EquilibriumWords.Any(folded.Contains);
        return (pe, ps, equilibrium) switch
        {
            (true, false, false) => ValuationDiscountOrder.Pe,
            (false, true, false) => ValuationDiscountOrder.Ps,
            (false, false, true) => ValuationDiscountOrder.Equilibrium,
            _ => ValuationDiscountOrder.Average
        };
    }

    /// <summary>
    /// A number (digits in any script, or a Persian number word up to twenty) right before «سهم», «سهام», «تا», «نماد» or
    /// «شرکت». «سه‌سبز», «هر سه عقربه» and «سه‌تا سبز» are not counts. Null when the message names no count.
    /// </summary>
    internal static int? CountOf(string message)
    {
        var tokens = FinancialStatementTableIntentRules.NormalizeText(message)
            .Split([' ', '؟', '?', '،', ',', '.', '!', ':'], StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index + 1 < tokens.Length; index++)
        {
            if (!CountedWords.Contains(tokens[index + 1])) continue;
            if (tokens[index + 1] == "تا" && index + 2 < tokens.Length && tokens[index + 2].StartsWith("سبز", StringComparison.Ordinal)) continue;
            if (int.TryParse(tokens[index], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var digits) && digits > 0)
                return digits;
            if (NumberWords.TryGetValue(tokens[index], out var word)) return word;
        }

        return null;
    }
}

/// <summary>
/// Feature 190: today's all-green shares in the order the question names. No model and no provider call; no green share
/// → one free sentence.
/// </summary>
public sealed class GreenValuationRankingCapabilityExecutor(
    IGetGreenValuationRankingUseCase useCase,
    IGreenValueBuyersObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string LogKind = "ranking";

    /// <summary>Change «paged-paid-list»: the rows asked lie past the end of today's list (free).</summary>
    public const string PageOutOfRangeReasonCode = "green_ranking_page_out_of_range";

    public string CapabilityCode => GreenValuationRankingCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var request = GreenValuationRankingIntentRules.TryMatch(frame.Interpretation.OriginalText) ?? GreenRankingRequest.Default;
        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(request, cancellationToken);
        // Requirement 14: the period column carries «order/count»; buyers are not part of this answer.
        observer?.Answered(new GreenValueBuyersAnswerLog(
            LogKind,
            $"{GreenRankingOrders.Code(request.Order)}/{request.Offset + 1}-{request.Offset + request.Size}",
            result.Screen.Coverage.Green,
            0,
            result.Card?.Rows.Count ?? 0,
            result.Card is null ? GreenValueBuyersFailure.NoGreenShares.ToString()
                : result.Card.HasRows() ? GreenValueBuyersFailure.None.ToString() : PageOutOfRangeReasonCode,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId));

        if (result.Card is { } card)
            return card.HasRows()
                ? SemanticExecutionResultFactory.Success(frame, card)
                : new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                    PageOutOfRangeReasonCode,
                    GreenValuationRankingTextComposer.PageOutOfRangeText(request, card.GreenShares));
        return new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                GreenValueFundBuyersCapabilityExecutor.NoGreenSharesReasonCode,
                GreenValuationRankingTextComposer.NoGreenSharesText(result.Screen));
    }
}

/// <summary>
/// Feature 190 requirement 12, change «paged-paid-list» (OQ-425): a page that lists a share settles at
/// <see cref="GreenValuationRankingPricing.CreditsPerPage"/>; no green share, or a page past the end, is free.
/// </summary>
public static class GreenValuationRankingBillingPolicy
{
    public const decimal CreditsPerPage = GreenValuationRankingPricing.CreditsPerPage;
    public const string AnsweredStatus = "GreenValuationRankingAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerPage : null;
}
