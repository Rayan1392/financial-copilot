using FinancialCopilot.Application.FinancialData.Technical.Overview;

namespace FinancialCopilot.Application.AI.ReportDiscussion;

/// <summary>
/// Change «technical-context» (163/162, FR-3): the Feature 199 overview card of the closed session as a supporting
/// section of the company data pack. Values are copied from the stored card (only rounded for display), so the numeric
/// grounding check keeps the model from writing an indicator value that Sapio did not compute. Persian labels carry the
/// gauge words; votes are written as positive / neutral / negative, never as buy or sell.
/// </summary>
public static class TechnicalDataSetBuilder
{
    public const string PriceUnit = "share_price_rial";
    public const string NumberUnit = "number";
    public const string VotesUnit = "votes";
    public const string DaysUnit = "days";
    private const string PercentUnit = "percent";
    private const string TimesUnit = "times";
    public const string ProviderName = "Sapio technical snapshots";

    /// <summary>Crossings sent: the newest ones of the card (it keeps the last 30 days).</summary>
    public const int MaxCrossings = 5;

    /// <summary>Votes sent, in this order, when their state is usable.</summary>
    private static readonly (string Name, string LabelFa, bool Price)[] KeyVotes =
    [
        ("RSI14", "RSI(14)", false),
        ("MACD12-26-9", "MACD(12,26,9)", false),
        ("Stochastic14-3-3", "استوکاستیک %K(14,3,3)", false),
        ("ADX14", "ADX(14)", false),
        ("CCI20", "CCI(20)", false),
        ("SMA20", "میانگین متحرک ساده ۲۰", true),
        ("SMA50", "میانگین متحرک ساده ۵۰", true),
        ("SMA200", "میانگین متحرک ساده ۲۰۰", true)
    ];

    private static readonly HashSet<string> UsableStates = new(["Ok", "Converging", "Degraded"], StringComparer.Ordinal);

    /// <summary>Null when the card has no daily timeframe or the symbol is not eligible (gap «no_data»).</summary>
    public static ReportDataSet? Build(TechnicalOverviewCard? card)
    {
        if (card is null || !card.Eligible) return null;
        var daily = card.Timeframes.FirstOrDefault(frame => frame.Timeframe == "Daily");
        if (daily is null) return null;
        var weekly = card.Timeframes.FirstOrDefault(frame => frame.Timeframe == "Weekly");

        var dailyPeriod = $"روزانه، جلسهٔ {TechnicalFa.Date(daily.TradingDate)}";
        var weeklyPeriod = weekly is null ? null : $"هفتگی، هفتهٔ منتهی به {TechnicalFa.Date(weekly.TradingDate)}";
        var periods = weeklyPeriod is null ? new[] { dailyPeriod } : new[] { dailyPeriod, weeklyPeriod };

        var facts = new List<ReportFact>();
        void Add(string label, string period, int rank, double? value, int decimals, string unit)
        {
            if (value is not { } number || !double.IsFinite(number)) return;
            facts.Add(new ReportFact($"F{facts.Count + 1}", label, period, Math.Round((decimal)number, decimals, MidpointRounding.AwayFromZero), unit, rank));
        }

        Add("قیمت پایانی (تعدیل‌شده)", dailyPeriod, 0, (double?)card.Close, 0, PriceUnit);
        Add("تغییر قیمت پایانی نسبت به جلسهٔ قبل", dailyPeriod, 0, (double?)card.ChangePercent, 1, PercentUnit);
        AddTimeframe(daily, dailyPeriod, 0);
        foreach (var vote in KeyVotes)
        {
            if (daily.Votes.FirstOrDefault(item => item.Name == vote.Name) is not { } found || !UsableStates.Contains(found.State))
                continue;
            Add($"{vote.LabelFa} — سیگنال {SignalFa(found.Signal)}", dailyPeriod, 0, found.Value, vote.Price ? 0 : 1,
                vote.Price ? PriceUnit : NumberUnit);
        }

        foreach (var indicator in daily.Indicators.Where(item => UsableStates.Contains(item.State)))
        {
            switch (indicator.Code)
            {
                case "ATR_PERCENT":
                    Add("ATR(14) به درصد قیمت (نوسان روزانه)", dailyPeriod, 0, indicator.Value, 1, PercentUnit);
                    break;
                case "MFI":
                    Add("MFI(14)", dailyPeriod, 0, indicator.Value, 1, NumberUnit);
                    break;
                case "RVOL":
                    Add("حجم نسبی (حجم امروز به میانگین ۲۰ روز)", dailyPeriod, 0, indicator.Value, 1, TimesUnit);
                    break;
                case "SUPERTREND" when indicator.Direction is { } direction:
                    var since = indicator.Since is { } date ? $" از {TechnicalFa.Date(date)}" : string.Empty;
                    Add($"جهت سوپرترند (۱ صعودی، ۱− نزولی){since}", dailyPeriod, 0, direction, 0, NumberUnit);
                    break;
            }
        }

        if (weekly is not null) AddTimeframe(weekly, weeklyPeriod!, 1);

        if (card.Pivots.FirstOrDefault(set => set.Period == "Monthly") is { } pivot)
        {
            var basis = $"پیوت کلاسیک ماهانه (بر پایهٔ {TechnicalFa.Date(pivot.BasedOnFrom)} تا {TechnicalFa.Date(pivot.BasedOnTo)})";
            foreach (var name in new[] { "S1", "P", "R1" })
            {
                if (pivot.Levels.FirstOrDefault(level => level.Name == name) is { } level)
                    Add($"{basis} — سطح مرجع {name}", dailyPeriod, 0, level.Value, 0, PriceUnit);
            }
        }

        foreach (var crossing in card.RecentCrossings.Take(MaxCrossings))
        {
            var label = $"{TechnicalFa.SignalName(crossing.SignalType)} {(crossing.Direction == "Up" ? "رو به بالا" : "رو به پایین")} " +
                        $"({TechnicalFa.Timeframe(crossing.Timeframe)}) در {TechnicalFa.Date(crossing.OccurredOn)}، " +
                        $"{CrossingStateFa(crossing.State)} — فاصلهٔ کنونی قیمت";
            Add(label, dailyPeriod, 0, crossing.DistancePercent, 1, PercentUnit);
        }

        if (facts.Count == 0) return null;
        return new ReportDataSet(
            ReportFamily.TechnicalOverview,
            card.Symbol,
            card.Name,
            Scope(card),
            ProviderName,
            periods,
            facts,
            []);

        void AddTimeframe(TechnicalOverviewTimeframe frame, string period, int rank)
        {
            AddGauge("جمع‌بندی تکنیکال", frame.Summary, period, rank);
            AddGauge("نوسانگرها", frame.Oscillators, period, rank);
            AddGauge("میانگین‌های متحرک", frame.MovingAverages, period, rank);
            Add("رأی‌های مثبت جمع‌بندی", period, rank, frame.Summary.Positive, 0, VotesUnit);
            Add("رأی‌های خنثی جمع‌بندی", period, rank, frame.Summary.Neutral, 0, VotesUnit);
            Add("رأی‌های منفی جمع‌بندی", period, rank, frame.Summary.Negative, 0, VotesUnit);
            Add("فاصلهٔ قیمت از میانگین متحرک ساده ۲۰۰", period, rank, frame.DistanceToSma200Percent, 1, PercentUnit);
        }

        void AddGauge(string name, TechnicalOverviewGauge gauge, string period, int rank)
        {
            if (gauge.Value is null || gauge.Label is null) return;
            var coverage = gauge.ShowNeedle ? string.Empty : "، پوشش ناکافی";
            Add($"{name}: {TechnicalFa.Label(gauge.Label)} (مقیاس ۱− تا ۱{coverage})", period, rank, gauge.Value, 2, NumberUnit);
        }
    }

    private static string Scope(TechnicalOverviewCard card)
    {
        var scope = $"قیمت‌های تعدیل‌شده، تا جلسهٔ بسته‌شدهٔ {TechnicalFa.Date(card.TradingDate)}";
        var notes = card.Notes.Where(note => note.Code != "index").Select(note => note.TextFa).ToArray();
        return notes.Length == 0 ? scope : scope + "؛ " + string.Join(" ", notes);
    }

    private static string SignalFa(string? signal) => signal switch
    {
        "Buy" => "مثبت",
        "Sell" => "منفی",
        _ => "خنثی"
    };

    private static string CrossingStateFa(string state) => state switch
    {
        "Confirmed" => "تأییدشده",
        "Failed" => "ناموفق",
        _ => "در انتظار تأیید"
    };
}
