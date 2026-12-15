using System.Globalization;
using System.Text;

namespace FinancialCopilot.Application.FinancialData.Technical.Overview;

/// <summary>
/// Feature 199 phase 1 D1: the one text rendering of the technical overview card (API text, stored message, Telegram
/// caption). The web card renders the same fields; wording here and in the card follows the approved mockups.
/// </summary>
public static class TechnicalOverviewTextComposer
{
    public static string Compose(TechnicalOverviewCard card)
    {
        var text = new StringBuilder();
        text.Append("خلاصهٔ تکنیکال ").Append(card.Symbol);
        if (!string.IsNullOrWhiteSpace(card.Name) && card.Name != card.Symbol)
            text.Append(" (").Append(card.Name).Append(')');
        text.Append(" — ").Append(TechnicalFa.Date(card.TradingDate));
        if (card.Close is { } close)
        {
            text.Append("\nقیمت پایانی: ").Append(TechnicalFa.Number(close, 0));
            if (card.ChangePercent is { } change)
                text.Append(" (").Append(TechnicalFa.SignedPercent((double)change)).Append(')');
        }

        if (card.LivePrice is { } live)
        {
            text.Append('\n').Append(live.Live ? "قیمت لحظه‌ای: " : "آخرین قیمت: ").Append(TechnicalFa.Number(live.Price, 0))
                .Append(" (").Append(TechnicalFa.SignedPercent((double)live.ChangePercent)).Append(')');
            if (live.TradingDate != card.TradingDate)
                text.Append(" — ").Append(TechnicalFa.Date(live.TradingDate));
            text.Append("\nگیج‌ها بر پایهٔ معاملات ").Append(TechnicalFa.Date(card.TradingDate)).Append(" است.");
        }

        foreach (var frame in card.Timeframes)
        {
            text.Append("\n\n").Append(TechnicalFa.Timeframe(frame.Timeframe)).Append(':');
            AppendGauge(text, "جمع‌بندی", frame.Summary);
            AppendGauge(text, "نوسانگرها", frame.Oscillators);
            AppendGauge(text, "میانگین‌های متحرک", frame.MovingAverages);
            if (frame.DistanceToSma200Percent is { } distance)
                text.Append("\n• فاصله از میانگین ۲۰۰: ").Append(TechnicalFa.SignedPercent(distance));
        }

        var daily = card.Timeframes.FirstOrDefault(frame => frame.Timeframe == "Daily");
        if (daily is not null)
        {
            var lines = daily.Indicators.Select(IndicatorLine).Where(line => line is not null).ToList();
            if (lines.Count > 0)
            {
                text.Append("\n\nشاخص‌های مکمل (روزانه):");
                foreach (var line in lines)
                    text.Append("\n• ").Append(line);
            }
        }

        foreach (var pivot in card.Pivots.Where(set => set.Levels.Count > 0))
        {
            text.Append("\n\nسطوح پیوت ").Append(TechnicalFa.PivotPeriod(pivot.Period)).Append(" (کلاسیک):\n");
            text.Append(string.Join(" | ", pivot.Levels.Select(level => $"{level.Name} {TechnicalFa.Number((decimal)level.Value, 0)}")));
        }

        if (card.RecentCrossings.Count > 0)
        {
            text.Append("\n\nتقاطع‌های اخیر:");
            foreach (var crossing in card.RecentCrossings)
                text.Append("\n• ").Append(CrossingLine(crossing));
        }

        foreach (var note in card.Notes)
            text.Append("\n\n⚠️ ").Append(note.TextFa);

        text.Append("\n\n").Append(card.Disclaimer);
        return text.ToString();
    }

    private static void AppendGauge(StringBuilder text, string title, TechnicalOverviewGauge gauge)
    {
        text.Append("\n• ").Append(title).Append(": ");
        text.Append(gauge.ShowNeedle && gauge.Label is { } label ? TechnicalFa.Label(label) : "بدون جمع‌بندی (رأی کافی نیست)");
        text.Append(" — ").Append(TechnicalFa.Integer(gauge.Positive)).Append(" مثبت، ")
            .Append(TechnicalFa.Integer(gauge.Neutral)).Append(" خنثی، ")
            .Append(TechnicalFa.Integer(gauge.Negative)).Append(" منفی؛ ")
            .Append(TechnicalFa.Integer(gauge.Present)).Append(" از ").Append(TechnicalFa.Integer(gauge.Applicable)).Append(" رأی");
    }

    private static string? IndicatorLine(TechnicalOverviewIndicator indicator)
    {
        if (indicator.Value is not { } value) return null;
        return indicator.Code switch
        {
            "ATR_PERCENT" => $"نوسان روزانهٔ میانگین (ATR): {TechnicalFa.Percent(value)} قیمت",
            "MFI" => $"شاخص جریان پول (MFI): {TechnicalFa.Number((decimal)value, 0)}",
            "OBV_SLOPE20" => indicator.Direction switch
            {
                > 0 => "حجم تجمعی (OBV) در ۲۰ روز: رو به بالا",
                < 0 => "حجم تجمعی (OBV) در ۲۰ روز: رو به پایین",
                _ => "حجم تجمعی (OBV) در ۲۰ روز: بدون جهت"
            },
            "BB_BANDWIDTH" => $"پهنای باند بولینگر: {TechnicalFa.Percent(value)}",
            "RVOL" => $"حجم نسبی (به میانگین ۲۰ روز): {TechnicalFa.Number((decimal)value, 2)} برابر",
            "SUPERTREND" => indicator.Direction switch
            {
                > 0 => "سوپرترند: صعودی" + Since(indicator.Since),
                < 0 => "سوپرترند: نزولی" + Since(indicator.Since),
                _ => null
            },
            _ => null
        };
    }

    private static string Since(DateOnly? since) => since is { } date ? $" از {TechnicalFa.Date(date)}" : string.Empty;

    private static string CrossingLine(TechnicalOverviewCrossing crossing)
    {
        var line = new StringBuilder();
        line.Append(TechnicalFa.SignalName(crossing.SignalType)).Append(' ')
            .Append(crossing.Direction == "Up" ? "به بالا" : "به پایین")
            .Append(" (").Append(TechnicalFa.Timeframe(crossing.Timeframe)).Append(")، ")
            .Append(TechnicalFa.Date(crossing.OccurredOn)).Append(" — ")
            .Append(crossing.State switch
            {
                "Confirmed" => "تأییدشده",
                "Failed" => "شکست‌خورده",
                _ => "در انتظار تأیید"
            });
        return line.ToString();
    }
}

/// <summary>Persian rendering shared by the overview card's text, notes and pictures.</summary>
public static class TechnicalFa
{
    private static readonly PersianCalendar Calendar = new();

    public static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(char.IsAsciiDigit(character) ? (char)('۰' + (character - '0')) : character);
        return builder.ToString();
    }

    public static string Integer(int value) => Digits(value.ToString(CultureInfo.InvariantCulture));

    public static string Number(decimal value, int decimals) =>
        Digits(Math.Round(value, decimals, MidpointRounding.AwayFromZero)
            .ToString(decimals == 0 ? "#,##0" : "#,##0." + new string('#', decimals), CultureInfo.InvariantCulture)
            .Replace('.', '٫').Replace(',', '٬').Replace("-", "−"));

    public static string Percent(double value) => Number((decimal)Math.Round(value, 2), 2) + "٪";

    public static string SignedPercent(double value)
    {
        var rounded = Math.Round(value, 2);
        if (rounded == 0) return "۰٪";
        return (rounded > 0 ? "+" : "−") + Percent(Math.Abs(rounded));
    }

    /// <summary>Shamsi date, e.g. «۱۴۰۵/۰۹/۲۳».</summary>
    public static string Date(DateOnly date)
    {
        var time = date.ToDateTime(TimeOnly.MinValue);
        return Digits(string.Create(CultureInfo.InvariantCulture,
            $"{Calendar.GetYear(time):0000}/{Calendar.GetMonth(time):00}/{Calendar.GetDayOfMonth(time):00}"));
    }

    public static string Label(string label) => label switch
    {
        "StrongPositive" => "مثبت قوی",
        "Positive" => "مثبت",
        "Neutral" => "خنثی",
        "Negative" => "منفی",
        "StrongNegative" => "منفی قوی",
        _ => label
    };

    public static string Timeframe(string timeframe) => timeframe switch
    {
        "Daily" => "روزانه",
        "Weekly" => "هفتگی",
        "Monthly" => "ماهانه",
        _ => timeframe
    };

    public static string PivotPeriod(string period) => period switch
    {
        "Daily" => "روزانه",
        "Weekly" => "هفتگی",
        "Monthly" => "ماهانه",
        _ => period
    };

    /// <summary>PRICE_X_SMA50 → «قیمت و میانگین ساده ۵۰»; SMA50_X_SMA200 → «میانگین ساده ۵۰ و ۲۰۰».</summary>
    public static string SignalName(string signalType)
    {
        var parts = signalType.Split("_X_");
        if (parts.Length != 2) return signalType;
        if (parts[0] == "PRICE") return "عبور قیمت از " + Line(parts[1]);
        return "عبور " + Line(parts[0]) + " از " + Line(parts[1]);
    }

    private static string Line(string code)
    {
        var kind = new string(code.TakeWhile(char.IsLetter).ToArray());
        var period = code[kind.Length..];
        var name = kind switch
        {
            "SMA" => "میانگین ساده",
            "EMA" => "میانگین نمایی",
            _ => kind
        };
        return $"{name} {Digits(period)}";
    }
}
