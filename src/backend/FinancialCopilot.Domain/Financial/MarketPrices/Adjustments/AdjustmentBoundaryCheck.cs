namespace FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

/// <summary>Two readings of the provider's adjustment date (Feature 169, design 5.6, OQ-203).</summary>
public enum AdjustmentBoundaryHypothesis
{
    /// <summary>H1: the source date is the last trading day before the event; the ex-date is the next trading day.</summary>
    SourceDateIsLastDayBeforeEvent,

    /// <summary>H2: the source date is the ex-date itself.</summary>
    SourceDateIsExDate
}

public enum AdjustmentBoundaryVerdict
{
    Undecided,
    SourceDateIsLastDayBeforeEvent,
    SourceDateIsExDate
}

/// <summary>
/// One stored event with the raw daily trade values around its source date, as stored for the same
/// instrument code. A null value means no stored trade row.
/// </summary>
public sealed record AdjustmentBoundaryObservation(
    long InsCode,
    DateOnly SourceDate,
    decimal AdjustedPrice,
    decimal UnadjustedPrice,
    decimal? CloseOnSourceDate,
    decimal? PriceYesterdayOnSourceDate,
    DateOnly? PreviousTradingDate,
    decimal? PreviousClose,
    DateOnly? NextTradingDate,
    decimal? NextPriceYesterday);

/// <param name="Checked">Events that had the trade rows this hypothesis needs.</param>
/// <param name="BothSidesMatched">Both prices matched within the tolerance.</param>
/// <param name="OnlyCloseMatched">Only the unadjusted price matched the raw close.</param>
/// <param name="OnlyPriceYesterdayMatched">Only the adjusted price matched the exchange's base price.</param>
/// <param name="NeitherMatched">Neither price matched.</param>
public sealed record AdjustmentBoundaryHypothesisResult(
    AdjustmentBoundaryHypothesis Hypothesis,
    int Checked,
    int BothSidesMatched,
    int OnlyCloseMatched,
    int OnlyPriceYesterdayMatched,
    int NeitherMatched)
{
    public decimal MatchRate => Checked == 0 ? 0 : Math.Round((decimal)BothSidesMatched / Checked, 4);
}

/// <param name="EventsConsidered">Stored events with positive prices.</param>
/// <param name="EventsWithoutTradeOnSourceDate">Events whose source date has no stored trade row (older history, or not a trading day in our data).</param>
/// <param name="PriceChangingEvents">Results over events whose adjusted and unadjusted prices differ; the verdict uses these.</param>
/// <param name="FactorOneEvents">Results over events with equal prices, reported separately.</param>
/// <param name="Mismatches">Price-changing events that neither hypothesis fully explains (bounded sample).</param>
public sealed record AdjustmentBoundaryCheckReport(
    int EventsConsidered,
    int EventsWithoutTradeOnSourceDate,
    int PriceChangingEventCount,
    int FactorOneEventCount,
    IReadOnlyList<AdjustmentBoundaryHypothesisResult> PriceChangingEvents,
    IReadOnlyList<AdjustmentBoundaryHypothesisResult> FactorOneEvents,
    decimal RequiredMatchRate,
    int MinimumCheckedEvents,
    AdjustmentBoundaryVerdict Verdict,
    IReadOnlyList<AdjustmentBoundaryObservation> Mismatches);

/// <summary>
/// Decides from stored data which reading of the provider's adjustment date holds (design 5.6):
/// <list type="bullet">
/// <item>H1: close(source date) = unadjusted price and base price (PriceYesterday) of the next trading day = adjusted price.</item>
/// <item>H2: base price of the source date = adjusted price and close of the previous trading day = unadjusted price.</item>
/// </list>
/// Each comparison allows <see cref="ToleranceRials"/>. A hypothesis wins when at least
/// <see cref="RequiredMatchRate"/> of the checked price-changing events match on both sides, at least
/// <see cref="MinimumCheckedEvents"/> were checked, and the other hypothesis does not also pass.
/// </summary>
public static class AdjustmentBoundaryCheck
{
    public const decimal ToleranceRials = 1m;
    public const decimal RequiredMatchRate = 0.99m;
    public const int MinimumCheckedEvents = 30;
    public const int MaximumMismatchSamples = 25;

    public static AdjustmentBoundaryCheckReport Evaluate(IReadOnlyCollection<AdjustmentBoundaryObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);

        var considered = observations.Where(item => item.AdjustedPrice > 0 && item.UnadjustedPrice > 0).ToArray();
        var withTrade = considered.Where(item => item.CloseOnSourceDate is > 0).ToArray();
        var changing = withTrade.Where(item => item.AdjustedPrice != item.UnadjustedPrice).ToArray();
        var factorOne = withTrade.Where(item => item.AdjustedPrice == item.UnadjustedPrice).ToArray();

        var changingResults = new[]
        {
            Tally(AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent, changing),
            Tally(AdjustmentBoundaryHypothesis.SourceDateIsExDate, changing)
        };
        var factorOneResults = new[]
        {
            Tally(AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent, factorOne),
            Tally(AdjustmentBoundaryHypothesis.SourceDateIsExDate, factorOne)
        };

        var passing = changingResults
            .Where(result => result.Checked >= MinimumCheckedEvents && result.MatchRate >= RequiredMatchRate)
            .ToArray();
        var verdict = passing.Length != 1
            ? AdjustmentBoundaryVerdict.Undecided
            : passing[0].Hypothesis == AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent
                ? AdjustmentBoundaryVerdict.SourceDateIsLastDayBeforeEvent
                : AdjustmentBoundaryVerdict.SourceDateIsExDate;

        var mismatches = changing
            .Where(item =>
                Match(AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent, item) != SideMatch.Both &&
                Match(AdjustmentBoundaryHypothesis.SourceDateIsExDate, item) != SideMatch.Both)
            .OrderBy(item => item.InsCode).ThenBy(item => item.SourceDate)
            .Take(MaximumMismatchSamples)
            .ToArray();

        return new AdjustmentBoundaryCheckReport(
            considered.Length,
            considered.Length - withTrade.Length,
            changing.Length,
            factorOne.Length,
            changingResults,
            factorOneResults,
            RequiredMatchRate,
            MinimumCheckedEvents,
            verdict,
            mismatches);
    }

    private static AdjustmentBoundaryHypothesisResult Tally(
        AdjustmentBoundaryHypothesis hypothesis,
        IReadOnlyCollection<AdjustmentBoundaryObservation> observations)
    {
        int both = 0, onlyClose = 0, onlyBase = 0, neither = 0;
        foreach (var item in observations)
        {
            switch (Match(hypothesis, item))
            {
                case SideMatch.NotCheckable: continue;
                case SideMatch.Both: both++; break;
                case SideMatch.CloseOnly: onlyClose++; break;
                case SideMatch.BaseOnly: onlyBase++; break;
                default: neither++; break;
            }
        }

        return new AdjustmentBoundaryHypothesisResult(
            hypothesis, both + onlyClose + onlyBase + neither, both, onlyClose, onlyBase, neither);
    }

    private enum SideMatch { NotCheckable, Both, CloseOnly, BaseOnly, Neither }

    private static SideMatch Match(AdjustmentBoundaryHypothesis hypothesis, AdjustmentBoundaryObservation item)
    {
        var (close, basePrice) = hypothesis == AdjustmentBoundaryHypothesis.SourceDateIsLastDayBeforeEvent
            ? (item.CloseOnSourceDate, item.NextPriceYesterday)
            : (item.PreviousClose, item.PriceYesterdayOnSourceDate);
        if (close is not > 0 || basePrice is not > 0) return SideMatch.NotCheckable;

        var closeMatches = Math.Abs(close.Value - item.UnadjustedPrice) <= ToleranceRials;
        var baseMatches = Math.Abs(basePrice.Value - item.AdjustedPrice) <= ToleranceRials;
        return (closeMatches, baseMatches) switch
        {
            (true, true) => SideMatch.Both,
            (true, false) => SideMatch.CloseOnly,
            (false, true) => SideMatch.BaseOnly,
            _ => SideMatch.Neither
        };
    }
}
