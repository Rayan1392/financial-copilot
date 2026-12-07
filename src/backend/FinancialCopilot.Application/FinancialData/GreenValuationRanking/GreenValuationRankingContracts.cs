using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.FinancialData.GreenValuationRanking;

/// <summary>Feature 190 requirement 12: the switch of the answer. Off means the question is not taken.</summary>
public sealed class GreenValuationRankingOptions
{
    public const string SectionName = "GreenValuationRanking";

    public bool Enabled { get; set; }
}

/// <summary>Change «paged-paid-list»: the price of one page of the list (one owner for billing, card and text).</summary>
public static class GreenValuationRankingPricing
{
    public const int CreditsPerPage = 3;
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
        ValuationDiscountOrder.Weakest => "کمترین فاصله از سه عقربه",
        ValuationDiscountOrder.Pe => "فاصلهٔ P/E از میانگین",
        ValuationDiscountOrder.Ps => "فاصلهٔ P/S از میانگین",
        ValuationDiscountOrder.Equilibrium => "فاصله از قیمت تعادلی",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "Unknown order.")
    };
}

/// <summary>
/// Feature 190 requirements 2 and 4, change «paged-paid-list»: the order of the list and the page the question asks
/// for. A page holds at most <see cref="PageSize"/> rows; <paramref name="Offset"/> counts the rows before it.
/// </summary>
/// <param name="Size">1–<see cref="PageSize"/>: the question's count, else <see cref="PageSize"/> (OQ-422).</param>
public sealed record GreenRankingRequest(ValuationDiscountOrder Order, int Offset, int Size)
{
    public const int PageSize = 5;

    public static GreenRankingRequest Default { get; } = new(ValuationDiscountOrder.Average, 0, PageSize);

    /// <summary>The first page with the question's count (cut to <see cref="PageSize"/>).</summary>
    public static GreenRankingRequest FirstPage(ValuationDiscountOrder order, int? count) =>
        new(order, 0, ClampSize(count ?? PageSize));

    /// <summary>Rows <paramref name="from"/>–<paramref name="to"/> (from 1, inclusive), cut to one page from its start.</summary>
    public static GreenRankingRequest Range(ValuationDiscountOrder order, int from, int to) =>
        new(order, Math.Max(0, from - 1), ClampSize(to - from + 1));

    public static int ClampSize(int size) => Math.Clamp(size, 1, PageSize);
}

/// <summary>
/// Change «paged-paid-list»: the one wording of the questions the card and the text offer (next page, another order).
/// The intent rules read the same wording back (<c>GreenValuationRankingIntentRules.TryMatch</c>).
/// </summary>
public static class GreenRankingQuestions
{
    public const string Subject = "سهام سه‌سبز";

    /// <summary>«سهام سه‌سبز، ردیف ۶ تا ۱۰» plus the order words when the order is not the default.</summary>
    public static string Page(ValuationDiscountOrder order, int from, int to)
    {
        var text = from == 1 && to == GreenRankingRequest.PageSize
            ? Subject
            : $"{Subject}، ردیف {Digits(from)} تا {Digits(to)}";
        return OrderWords(order) is { } words ? $"{text} {words}" : text;
    }

    /// <summary>The words that make the rules read <paramref name="order"/>; null for the default (average).</summary>
    public static string? OrderWords(ValuationDiscountOrder order) => order switch
    {
        ValuationDiscountOrder.Weakest => "به ترتیب کمترین فاصله",
        ValuationDiscountOrder.Pe => "مرتب بر اساس P/E",
        ValuationDiscountOrder.Ps => "مرتب بر اساس P/S",
        ValuationDiscountOrder.Equilibrium => "مرتب بر اساس قیمت تعادلی",
        _ => null
    };

    public static string Digits(int value) =>
        string.Concat(value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            .Select(character => (char)('۰' + character - '0')));
}

// ---- Card payload (schema version 2). Discounts are fractions (0.382 = 38.2% below the middle). ----

/// <summary>One all-green share with its gauges and its discounts.</summary>
/// <param name="Rank">Position in the whole list in the card's <see cref="GreenValuationRankingCard.Order"/>, from 1.</param>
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

/// <summary>Change «paged-paid-list» (OQ-423): a chip that asks the first page in another order.</summary>
public sealed record GreenRankingOrderChoice(string Order, string Label, string Question);

/// <param name="Order"><see cref="GreenRankingOrders"/> code of the rows' order.</param>
/// <param name="Offset">Rows before this page in the whole list.</param>
/// <param name="GreenShares">All green shares today; the page holds only <paramref name="Rows"/>.</param>
/// <param name="NextQuestion">The question of the next page; null on the last page.</param>
/// <param name="CreditsPerPage">The price of one page, shown on the next button and the order chips.</param>
public sealed record GreenValuationRankingCard(
    int SchemaVersion,
    string Order,
    int Offset,
    DateTimeOffset ValuedAtUtc,
    string ValuedOnJalali,
    DateTimeOffset? GaugesFetchedAtUtc,
    int GreenShares,
    GreenValuationCoverage Coverage,
    IReadOnlyList<GreenValuationRankingRow> Rows,
    string? NextQuestion,
    IReadOnlyList<GreenRankingOrderChoice> OrderChoices,
    int CreditsPerPage)
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>A page is charged when it lists at least one share (OQ-425); a page past the end is free.</summary>
    public bool HasRows() => Rows.Count > 0;

    public bool HasNext => NextQuestion is not null;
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
