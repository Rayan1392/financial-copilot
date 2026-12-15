using System.Text;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

/// <summary>One family of the radar: its conditions (daily, the screen date) and the chat question that opens its list.</summary>
/// <param name="QuestionFa">A fixed phrasing whose screen (G2 rules) has the same conditions; a test keeps the two equal.</param>
public sealed record TechnicalRadarFamilyDefinition(
    string Code, string TitleFa, string QuestionFa, IReadOnlyList<TechnicalScreenCondition> Conditions, bool Event);

/// <param name="AverageCount">Mean daily count over the previous market dates (event families only).</param>
/// <param name="AnomalyFa">Set when the family fired on an unusual share of the market.</param>
public sealed record TechnicalRadarFamily(
    string Code, string TitleFa, string QuestionFa, int Count, double? AverageCount, string? AnomalyFa);

/// <summary>Feature 199 phase 1 H: «رادار تکنیکال بازار», today's counts per phase-1 signal family. Free (OQ-478).</summary>
/// <param name="TotalIndex">Change "index gauges": one line on the total index; null while the index switch is off.</param>
public sealed record TechnicalRadarCard(
    DateOnly AsOf, int Eligible, IReadOnlyList<TechnicalRadarFamily> Families, string Disclaimer,
    TechnicalRadarIndexLine? TotalIndex = null);

/// <summary>Change "index gauges": the three gauge labels of the total index on its newest daily snapshot.</summary>
/// <param name="Summary">StrongNegative … StrongPositive, null without enough votes; the same for the other two.</param>
/// <param name="QuestionFa">The question that opens the index card.</param>
public sealed record TechnicalRadarIndexLine(
    string NameFa, DateOnly TradingDate, string? Summary, string? MovingAverages, string? Oscillators, string QuestionFa);

/// <summary>Change "index gauges": whether the index card and the radar's index line are on.</summary>
public sealed record TechnicalIndexOverviewSettings(bool Enabled);

/// <summary>
/// Feature 199 phase 1 H1 (minimal radar, <c>TechnicalMarketRadar</c>): counts of eligible instruments per signal family on
/// the newest snapshot date, each with the question that lists them. Event families (MA crossings) also carry the mean of
/// the previous <see cref="AnomalyWindow"/> market dates; a day at least twice that mean (and at least
/// <see cref="AnomalyMinimum"/>) gets an anomaly note. Reads stored rows only.
/// </summary>
public sealed class TechnicalMarketRadarQuery(ITechnicalScreenReader reader, TechnicalIndexOverviewSettings? indexSettings = null)
{
    public const string TotalIndexNameFa = "شاخص کل";
    public const string TotalIndexQuestionFa = "تحلیل تکنیکال شاخص کل";

    public const int AnomalyWindow = 20;
    public const int AnomalyMinimum = 10;

    public const string Disclaimer =
        "این شمارش‌ها با قواعد ثابت از داده‌های پایان روز ساخته شده و فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.";

    private const TechnicalTimeframe Daily = TechnicalTimeframe.Daily;

    public static IReadOnlyList<TechnicalRadarFamilyDefinition> Families { get; } =
    [
        new("GOLDEN_CROSS", "تقاطع طلایی", "کدام سهم‌ها امروز تقاطع طلایی داشتند؟",
            [new MaCrossCondition(Daily, MaCrossCondition.GoldenCross, CrossDirection.Up)], Event: true),
        new("DEATH_CROSS", "تقاطع مرگ", "کدام سهم‌ها امروز تقاطع مرگ داشتند؟",
            [new MaCrossCondition(Daily, MaCrossCondition.GoldenCross, CrossDirection.Down)], Event: true),
        new("PRICE_X_SMA200_UP", "عبور قیمت از میانگین ۲۰۰ روزه به بالا", "سهم‌هایی که امروز از میانگین ۲۰۰ روزه به بالا عبور کردند",
            [new MaCrossCondition(Daily, "PRICE_X_SMA200", CrossDirection.Up)], Event: true),
        new("PRICE_X_SMA200_DOWN", "عبور قیمت از میانگین ۲۰۰ روزه به پایین", "سهم‌هایی که امروز از میانگین ۲۰۰ روزه به پایین عبور کردند",
            [new MaCrossCondition(Daily, "PRICE_X_SMA200", CrossDirection.Down)], Event: true),
        new("PRICE_X_SMA50_UP", "عبور قیمت از میانگین ۵۰ روزه به بالا", "سهم‌هایی که امروز از میانگین ۵۰ روزه به بالا عبور کردند",
            [new MaCrossCondition(Daily, "PRICE_X_SMA50", CrossDirection.Up)], Event: true),
        new("PRICE_X_SMA50_DOWN", "عبور قیمت از میانگین ۵۰ روزه به پایین", "سهم‌هایی که امروز از میانگین ۵۰ روزه به پایین عبور کردند",
            [new MaCrossCondition(Daily, "PRICE_X_SMA50", CrossDirection.Down)], Event: true),
        new("MACD_CROSS_UP", "تقاطع صعودی MACD", "سهم‌های با کراس صعودی MACD امروز",
            [new MacdCrossCondition(Daily, CrossDirection.Up)], Event: false),
        new("MACD_CROSS_DOWN", "تقاطع نزولی MACD", "سهم‌های با کراس نزولی MACD امروز",
            [new MacdCrossCondition(Daily, CrossDirection.Down)], Event: false),
        new("RSI_OVERSOLD", "RSI زیر ۳۰", "سهم‌های با RSI زیر ۳۰",
            [new RsiCondition(Daily, 30, Below: true)], Event: false),
        new("RSI_OVERBOUGHT", "RSI بالای ۷۰", "سهم‌های با RSI بالای ۷۰",
            [new RsiCondition(Daily, 70, Below: false)], Event: false),
        new("RATING_STRONG_POSITIVE", "خلاصهٔ تکنیکال مثبت قوی", "سهم‌های با تکنیکال مثبت قوی",
            [new RatingCondition(Daily, TechnicalGauge.Summary, Positive: true, StrongOnly: true)], Event: false),
        new("RATING_STRONG_NEGATIVE", "خلاصهٔ تکنیکال منفی قوی", "سهم‌های با تکنیکال منفی قوی",
            [new RatingCondition(Daily, TechnicalGauge.Summary, Positive: false, StrongOnly: true)], Event: false)
    ];

    public async Task<TechnicalRadarCard?> GetAsync(CancellationToken cancellationToken)
    {
        var dailyDates = await reader.ListDatesAsync(Daily, AnomalyWindow + 1, cancellationToken);
        if (dailyDates.Count == 0)
            return null;
        var asOf = dailyDates[0];
        var snapshots = await reader.ListSnapshotsAsync(Daily, dailyDates.Take(2).ToList(), cancellationToken);
        var signalTypes = Families.SelectMany(family => family.Conditions).SelectMany(condition => condition.SignalTypes).Distinct().ToList();
        var signals = await reader.ListSignalsAsync(signalTypes, dailyDates[^1], cancellationToken);

        var calendar = new TechnicalScreenCalendar(new Dictionary<TechnicalTimeframe, IReadOnlyList<DateOnly>> { [Daily] = dailyDates });
        var signalsByCode = signals.ToLookup(signal => signal.InsCode);
        var eligible = snapshots.Where(snapshot => snapshot.TradingDate == asOf && snapshot.Eligible).Select(snapshot => snapshot.InsCode).ToHashSet();
        var instruments = snapshots.Where(snapshot => eligible.Contains(snapshot.InsCode))
            .GroupBy(snapshot => snapshot.InsCode)
            .Select(group => new TechnicalScreenInstrument(group.Key, group.ToList(), signalsByCode[group.Key].ToList(), calendar))
            .ToList();

        var families = Families.Select(family =>
        {
            var count = instruments.Count(instrument => family.Conditions.All(condition => condition.Evaluate(instrument, calendar) is not null));
            double? average = null;
            string? anomaly = null;
            if (family.Event && dailyDates.Count > 1)
            {
                var history = dailyDates.Skip(1).Select(date => signals.Count(signal =>
                        signal.OccurredOn == date && eligible.Contains(signal.InsCode) && !signal.Failed &&
                        family.Conditions.OfType<MaCrossCondition>().Any(condition =>
                            condition.SignalType == signal.SignalType && condition.Direction == signal.Direction && condition.Timeframe == signal.Timeframe)))
                    .ToList();
                average = Math.Round(history.Average(), 1);
                if (count >= AnomalyMinimum && count >= 2 * average)
                    anomaly = $"امروز {TechnicalFa.Integer(count)} نماد؛ بیش از دو برابر میانگین {TechnicalFa.Integer(history.Count)} روز قبل ({TechnicalFa.Number((decimal)average.Value, 1)}).";
            }

            return new TechnicalRadarFamily(family.Code, family.TitleFa, family.QuestionFa, count, average, anomaly);
        }).ToList();

        var index = indexSettings?.Enabled == true ? await reader.TotalIndexSnapshotAsync(cancellationToken) : null;
        return new TechnicalRadarCard(asOf, eligible.Count, families, Disclaimer, index is null ? null : IndexLine(index));
    }

    /// <summary>Pure; public for tests.</summary>
    public static TechnicalRadarIndexLine IndexLine(TechnicalScreenSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var rating = snapshot.Payload.Rating;
        static string? Label(Domain.Financial.MarketPrices.Technical.Engine.GroupRating group) =>
            group.ShowNeedle ? group.Label?.ToString() : null;
        return new TechnicalRadarIndexLine(TotalIndexNameFa, snapshot.TradingDate, Label(rating.Summary), Label(rating.MovingAverages),
            Label(rating.Oscillators), TotalIndexQuestionFa);
    }
}

/// <summary>One Persian text of the radar (Telegram, Bale, history).</summary>
public static class TechnicalRadarTextComposer
{
    public static string Compose(TechnicalRadarCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var text = new StringBuilder();
        text.Append("📡 رادار تکنیکال بازار — پس از معاملات ").AppendLine(TechnicalFa.Date(card.AsOf));
        text.Append("از ").Append(TechnicalFa.Integer(card.Eligible)).AppendLine(" نماد پرمعامله:");
        foreach (var family in card.Families)
        {
            text.Append("• ").Append(family.TitleFa).Append(": ").Append(TechnicalFa.Integer(family.Count)).AppendLine(" نماد");
            if (family.AnomalyFa is { } anomaly)
                text.Append("   ⚠️ ").AppendLine(anomaly);
        }

        if (card.TotalIndex is { } index)
        {
            text.Append("• ").Append(index.NameFa).Append(": خلاصه ").Append(LabelFa(index.Summary))
                .Append("، میانگین‌ها ").Append(LabelFa(index.MovingAverages))
                .Append("، نوسان‌نماها ").Append(LabelFa(index.Oscillators));
            if (index.TradingDate != card.AsOf)
                text.Append(" (").Append(TechnicalFa.Date(index.TradingDate)).Append(')');
            text.AppendLine();
        }

        text.AppendLine().AppendLine("برای دیدن فهرست هر مورد، همان را بپرسید؛ مثلاً «" + card.Families[0].QuestionFa + "».");
        text.Append(card.Disclaimer);
        return text.ToString();
    }

    private static string LabelFa(string? label) => label is null ? "نامشخص" : TechnicalFa.Label(label);
}
