using System.Text;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Technical.Overview;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

/// <summary>
/// Feature 199 phase 1 (G2): the list answer of a technical screen in chat. Field names are the wire contract of the web
/// card. <see cref="Rows"/> holds at most <see cref="TechnicalScreenQuery.MaxTake"/> rows; <see cref="Total"/> counts all.
/// </summary>
/// <param name="Scope">"Market" or "Watchlist".</param>
/// <param name="FundamentalConditions">
/// A combined screen (FR-9): the fundamental, valuation or Codal conditions the general scanner applied first, as Persian
/// lines; the technical conditions ran only on the symbols that passed them. Null for a technical-only screen.
/// </param>
public sealed record TechnicalScreenCard(
    string TitleFa,
    DateOnly AsOf,
    string Scope,
    IReadOnlyList<string> Conditions,
    IReadOnlyList<TechnicalScreenRow> Rows,
    int Total,
    int Ineligible,
    string Disclaimer,
    IReadOnlyList<string>? FundamentalConditions = null,
    string? EmptyHint = null)
{
    [JsonIgnore]
    public bool IsCombined => FundamentalConditions is { Count: > 0 } && Conditions.Count > 0;

    /// <summary>A list by P/E or P/S alone (owner 2026-12-15): valuation conditions and no technical one.</summary>
    [JsonIgnore]
    public bool IsValuationOnly => FundamentalConditions is { Count: > 0 } && Conditions.Count == 0;

    public static TechnicalScreenCard From(
        TechnicalScreenResult result, bool watchlist, IReadOnlyList<string>? fundamentalConditions = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var combined = fundamentalConditions is { Count: > 0 };
        var valuationOnly = combined && result.Conditions.Count == 0;
        var title = valuationOnly
            ? watchlist ? "فیلتر ارزش‌گذاری روی واچ‌لیست من" : "فیلتر ارزش‌گذاری بازار"
            : (watchlist, combined) switch
        {
            (true, true) => "فیلتر بنیادی و تکنیکال روی واچ‌لیست من",
            (true, false) => "فیلتر تکنیکال روی واچ‌لیست من",
            (false, true) => "فیلتر بنیادی و تکنیکال بازار",
            _ => "فیلتر تکنیکال بازار"
        };
        return new TechnicalScreenCard(
            title, result.AsOf ?? default, watchlist ? "Watchlist" : "Market", result.Conditions, result.Rows, result.Total,
            result.Ineligible, result.Disclaimer, combined ? fundamentalConditions : null, result.EmptyHint);
    }
}

/// <summary>One Persian text of the list (Telegram, Bale, history).</summary>
public static class TechnicalScreenTextComposer
{
    public const int TextRows = 15;

    public static string Compose(TechnicalScreenCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var text = new StringBuilder();
        text.Append("🔎 ").Append(card.TitleFa).Append(" — پس از معاملات ").AppendLine(TechnicalFa.Date(card.AsOf));
        if (card.IsValuationOnly)
            text.AppendLine("شرط‌ها: " + string.Join(" و ", card.FundamentalConditions!));
        else
        {
            if (card.IsCombined)
                text.AppendLine("شرط‌های بنیادی: " + string.Join(" و ", card.FundamentalConditions!));
            text.AppendLine((card.IsCombined ? "شرط‌های تکنیکال: " : "شرط‌ها: ") + string.Join(" و ", card.Conditions));
        }
        if (card.Total == 0)
        {
            text.AppendLine().AppendLine("هیچ نمادی همهٔ شرط‌ها را ندارد.");
            if (card.EmptyHint is { } hint)
                text.AppendLine(hint);
        }
        else
        {
            text.AppendLine().Append(TechnicalFa.Integer(card.Total)).AppendLine(" نماد:");
            var index = 0;
            foreach (var row in card.Rows.Take(TextRows))
            {
                index++;
                text.Append(TechnicalFa.Integer(index)).Append(". ").Append(row.Symbol);
                if (row.SummaryLabel is { } label)
                    text.Append(" — خلاصه: ").Append(TechnicalFa.Label(label));
                text.AppendLine();
                foreach (var reason in row.Explanations)
                    text.Append("   • ").AppendLine(reason);
            }

            if (card.Total > TextRows)
                text.Append("… و ").Append(TechnicalFa.Integer(card.Total - TextRows)).AppendLine(" نماد دیگر");
        }

        if (card.Ineligible > 0)
            text.Append(TechnicalFa.Integer(card.Ineligible))
                .AppendLine(" نماد کم‌معامله یا متوقف هم شرط‌ها را داشتند و کنار گذاشته شدند.");
        text.AppendLine().Append(card.Disclaimer);
        return text.ToString().TrimEnd();
    }
}
