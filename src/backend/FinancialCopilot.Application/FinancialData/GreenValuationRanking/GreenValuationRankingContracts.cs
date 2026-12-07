using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.FinancialData.GreenValuationRanking;

/// <summary>Feature 190 requirement 12: the switch of the answer. Off means the question is not taken.</summary>
public sealed class GreenValuationRankingOptions
{
    public const string SectionName = "GreenValuationRanking";

    public bool Enabled { get; set; }
}

/// <summary>The order codes the card carries (the frontend sorts by the same codes).</summary>
public static class GreenRankingOrders
{
    public const string Average = "average";
    public const string Weakest = "weakest";
    public const string Pe = "pe";
    public const string Ps = "ps";
    public const string Equilibrium = "equilibrium";

    public static string Code(ValuationDiscountOrder order) => order switch
    {
        ValuationDiscountOrder.Average => Average,
        ValuationDiscountOrder.Weakest => Weakest,
        ValuationDiscountOrder.Pe => Pe,
        ValuationDiscountOrder.Ps => Ps,
        ValuationDiscountOrder.Equilibrium => Equilibrium,
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "Unknown order.")
    };

    public static ValuationDiscountOrder Parse(string? code) => code switch
    {
        Weakest => ValuationDiscountOrder.Weakest,
        Pe => ValuationDiscountOrder.Pe,
        Ps => ValuationDiscountOrder.Ps,
        Equilibrium => ValuationDiscountOrder.Equilibrium,
        _ => ValuationDiscountOrder.Average
    };

    /// <summary>The sort line's label («مرتب‌شده بر اساس: …»).</summary>
    public static string LabelFa(ValuationDiscountOrder order) => order switch
    {
        ValuationDiscountOrder.Average => "میانگین فاصله از میانگین تاریخی",
        ValuationDiscountOrder.Weakest => "ضعیف‌ترین عقربه",
        ValuationDiscountOrder.Pe => "فاصلهٔ P/E از میانگین",
        ValuationDiscountOrder.Ps => "فاصلهٔ P/S از میانگین",
        ValuationDiscountOrder.Equilibrium => "فاصله از قیمت تعادلی",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "Unknown order.")
    };
}

/// <summary>
/// Feature 190 requirements 2 and 4: the order of the list and how many shares the text names.
/// </summary>
/// <param name="Count">1–<see cref="MaximumCount"/>; the question's number, else <see cref="DefaultCount"/> (OQ-415).</param>
public sealed record GreenRankingRequest(ValuationDiscountOrder Order, int Count)
{
    public const int DefaultCount = 10;
    public const int MaximumCount = 20;

    public static GreenRankingRequest Default { get; } = new(ValuationDiscountOrder.Average, DefaultCount);

    public static int Clamp(int count) => Math.Clamp(count, 1, MaximumCount);
}

// ---- Card payload (schema version 1). Discounts are fractions (0.382 = 38.2% below the middle). ----

/// <summary>One all-green share with its gauges and its discounts.</summary>
/// <param name="Rank">Position in the card's <see cref="GreenValuationRankingCard.Order"/>, from 1.</param>
public sealed record GreenValuationRankingRow(
    int Rank,
    string Symbol,
    string CompanyName,
    string Isin,
    GreenValueGauges Gauges,
    DateOnly? PriceDate,
    decimal PeDiscount,
    decimal PsDiscount,
    decimal EquilibriumDiscount,
    decimal AverageDiscount,
    decimal WeakestDiscount);

/// <param name="Order"><see cref="GreenRankingOrders"/> code of the rows' order.</param>
/// <param name="Count">How many of the first rows the question asked for.</param>
/// <param name="GreenShares">All green shares today (rows plus <paramref name="MoreRows"/>).</param>
public sealed record GreenValuationRankingCard(
    int SchemaVersion,
    string Order,
    int Count,
    DateTimeOffset ValuedAtUtc,
    string ValuedOnJalali,
    DateTimeOffset? GaugesFetchedAtUtc,
    int GreenShares,
    GreenValuationCoverage Coverage,
    IReadOnlyList<GreenValuationRankingRow> Rows,
    int MoreRows)
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>A card is charged when it lists at least one share (requirement 12).</summary>
    public bool HasRows() => Rows.Count > 0;
}

/// <param name="Screen">The screen read (for the no-data sentence and the log).</param>
public sealed record GreenValuationRankingResult(GreenValuationRankingCard? Card, GreenValuationScreenResult Screen);

/// <summary>Feature 190: today's all-green shares in the requested order.</summary>
public interface IGetGreenValuationRankingUseCase
{
    Task<GreenValuationRankingResult> ExecuteAsync(GreenRankingRequest request, CancellationToken cancellationToken);
}

/// <summary>Feature 190 requirement 3: reads the Feature 184 screen (no new source), orders it and builds the card.</summary>
public sealed class GetGreenValuationRankingUseCase(IGreenValuationScreen screen) : IGetGreenValuationRankingUseCase
{
    public async Task<GreenValuationRankingResult> ExecuteAsync(GreenRankingRequest request, CancellationToken cancellationToken)
    {
        var green = await screen.ReadAsync(cancellationToken);
        return new GreenValuationRankingResult(
            green.Shares.Count == 0 ? null : GreenValuationRankingCardBuilder.Build(green, request),
            green);
    }
}
