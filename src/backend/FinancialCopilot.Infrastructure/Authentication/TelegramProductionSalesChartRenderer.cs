using System.Globalization;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Change 077 «production-sales-quantity-chart»: the default view as a Telegram picture. Two panels, production above
/// sales, with one vertical scale; gray is the previous year and emerald the current one, as on the web card.
/// </summary>
internal static class TelegramProductionSalesChartRenderer
{
    internal const string RenderVersion = "production-sales-chart-v1";
    internal const string CurrentColor = "#047857";
    internal const string PreviousColor = "#A1A1AA";
    private const string NeutralColor = "#3F3F46";
    private const string NegativeColor = "#BE123C";
    private const int MaximumLineLength = 120;
    private const int PanelHeight = 290;
    private const int TickCount = 4;
    private const float PlotLeft = 250;
    private const float PlotRight = TelegramMonthlyTrendChartRenderer.Width - 90;
    // The shared browser text layer keeps 0–220 for the title and legend and starts the explanations at 1015.
    private static readonly float[] PanelTops = [262, 634];

    internal static (byte[] Background, int Height, MonthlyTrendBrowserText.Content Content) Draw(ProductionSalesTrendResult result)
    {
        var content = BuildContent(result);
        var height = 1057 + content.Explanations.Length * 42 + 60;
        using var regular = TelegramMonthlyTrendChartRenderer.LoadRegularTypeface();
        using var bold = TelegramMonthlyTrendChartRenderer.LoadBoldTypeface();
        using var surface = SKSurface.Create(new SKImageInfo(
                TelegramMonthlyTrendChartRenderer.Width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Unable to allocate the Telegram production image surface.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.Parse("#FAFAFA"));

        var (minimum, maximum) = Scale(result);
        DrawPanel(canvas, result, "تولید", month => month.Production, PanelTops[0], minimum, maximum, regular, bold);
        DrawPanel(canvas, result, "فروش", month => month.Sales, PanelTops[1], minimum, maximum, regular, bold);

        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 92)
            ?? throw new InvalidOperationException("Unable to encode the Telegram production image as PNG.");
        return (encoded.ToArray(), height, content);
    }

    internal static MonthlyTrendBrowserText.Content BuildContent(ProductionSalesTrendResult result)
    {
        var company = string.IsNullOrWhiteSpace(result.CompanyName)
            ? result.CompanySymbol : $"{result.CompanyName} ({result.CompanySymbol})";
        var first = result.Pairs[0];
        MonthlyTrendBrowserText.Label[] legend = result.LastMonths is null
            ?
            [
                new(Digits(first.Current.Year), CurrentColor),
                new(Digits(first.Previous.Year), PreviousColor)
            ]
            : [new("دورهٔ اخیر", CurrentColor), new("ماه‌های مشابه سال قبل", PreviousColor)];

        var lines = new List<MonthlyTrendBrowserText.Explanation>();
        if (result.Notice is not null) AddText(lines, result.Notice);
        var latest = ProductionSalesTrendTextComposer.Month(result.LatestYear, result.LatestMonth);
        AddFigure(lines, $"تولید {latest}", result.LatestProduction.Value,
            result.LatestProduction.SameMonthPreviousYearChangePercent, "نسبت به ماه مشابه سال قبل");
        AddFigure(lines, $"فروش {latest}", result.LatestSales.Value,
            result.LatestSales.SameMonthPreviousYearChangePercent, "نسبت به ماه مشابه سال قبل");
        if (result.Cumulative.From != result.Cumulative.To)
        {
            var period = ProductionSalesTrendTextComposer.CumulativeTitle(result);
            AddFigure(lines, $"تولید {period}", result.Cumulative.Production.Current,
                result.Cumulative.Production.ChangePercent, "نسبت به دورهٔ مشابه سال قبل");
            AddFigure(lines, $"فروش {period}", result.Cumulative.Sales.Current,
                result.Cumulative.Sales.ChangePercent, "نسبت به دورهٔ مشابه سال قبل");
        }

        if (result.Cumulative.CurrentSalesToProductionPercent is { } ratio)
            AddText(lines, "نسبت فروش به تولید: " + ProductionSalesTrendTextComposer.Percent(ratio) +
                           (result.Cumulative.PreviousSalesToProductionPercent is { } previous
                               ? $" (دورهٔ مشابه سال قبل: {ProductionSalesTrendTextComposer.Percent(previous)})"
                               : string.Empty));
        foreach (var note in result.Notes) AddText(lines, note);
        return new($"تولید و فروش ماهانه — {company}", $"واحد: {result.Unit}", legend, lines.ToArray());
    }

    private static void AddFigure(
        List<MonthlyTrendBrowserText.Explanation> lines, string label, decimal? value, decimal? change, string basis)
    {
        var text = $"{label}: {(value is { } amount ? ProductionSalesTrendTextComposer.Quantity(amount) : "—")}";
        if (change is not { } percent)
        {
            AddText(lines, text);
            return;
        }

        lines.Add(new(text + "، ", ProductionSalesTrendTextComposer.Change(percent), " " + basis,
            percent > 0m ? CurrentColor : percent < 0m ? NegativeColor : NeutralColor));
    }

    /// <summary>The picture has no text wrapping of its own.</summary>
    private static void AddText(List<MonthlyTrendBrowserText.Explanation> lines, string text)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > MaximumLineLength)
            {
                lines.Add(new(line, null, string.Empty, NeutralColor));
                line = word;
            }
            else
            {
                line = line.Length == 0 ? word : $"{line} {word}";
            }
        }

        if (line.Length > 0) lines.Add(new(line, null, string.Empty, NeutralColor));
    }

    private static void DrawPanel(
        SKCanvas canvas,
        ProductionSalesTrendResult result,
        string title,
        Func<ProductionSalesMonth, decimal?> value,
        float top,
        decimal minimum,
        decimal maximum,
        SKTypeface regularTypeface,
        SKTypeface boldTypeface)
    {
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = new(63, 63, 70, 71), StrokeWidth = 1 };
        using var text = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#18181B") };
        using var regular = new SKFont(regularTypeface, 18);
        using var bold = new SKFont(boldTypeface, 22);
        using var regularShaper = new SKShaper(regularTypeface);
        using var boldShaper = new SKShaper(boldTypeface);
        var bottom = top + PanelHeight;
        float Y(decimal amount) => bottom - (float)((amount - minimum) / (maximum - minimum)) * PanelHeight;

        canvas.DrawShapedText(boldShaper, title, PlotRight, top - 14, SKTextAlign.Right, bold, text);
        text.Color = SKColor.Parse(NeutralColor);
        for (var tick = 0; tick <= TickCount; tick++)
        {
            var amount = minimum + (maximum - minimum) * tick / TickCount;
            canvas.DrawLine(PlotLeft, Y(amount), PlotRight, Y(amount), stroke);
            // Digits only: the mixed-direction text of the picture belongs to the browser text layer.
            canvas.DrawText(ProductionSalesTrendTextComposer.Quantity(amount).Replace("‎", string.Empty, StringComparison.Ordinal),
                PlotLeft - 16, Y(amount) + 6, SKTextAlign.Right, regular, text);
        }

        var slot = (PlotRight - PlotLeft) / result.Pairs.Count;
        var width = Math.Min(34f, slot * 0.3f);
        for (var index = 0; index < result.Pairs.Count; index++)
        {
            var pair = result.Pairs[index];
            var center = PlotLeft + slot * index + slot / 2;
            Bar(value(pair.Previous), center - width - 2, PreviousColor);
            Bar(value(pair.Current), center + 2, CurrentColor);
            canvas.DrawShapedText(regularShaper, ProductionSalesNotes.MonthName(pair.Current.Month), center, bottom + 30,
                SKTextAlign.Center, regular, text);
        }

        void Bar(decimal? amount, float left, string color)
        {
            // A missing value is a gap; it is never drawn as zero.
            if (amount is not { } number || number == 0m) return;
            fill.Color = SKColor.Parse(color);
            var (from, to) = (Y(Math.Max(number, 0m)), Y(Math.Min(number, 0m)));
            canvas.DrawRect(left, from, width, to - from, fill);
        }
    }

    private static (decimal Minimum, decimal Maximum) Scale(ProductionSalesTrendResult result)
    {
        var values = result.Pairs
            .SelectMany(pair => new[] { pair.Current.Production, pair.Current.Sales, pair.Previous.Production, pair.Previous.Sales })
            .OfType<decimal>()
            .ToArray();
        var lowest = Math.Min(values.DefaultIfEmpty(0m).Min(), 0m);
        var highest = Math.Max(values.DefaultIfEmpty(0m).Max(), 0m);
        var step = NiceStep((highest - lowest) / TickCount);
        // The zero line stays on a tick: grow the step until the four intervals cover both ends.
        while (Math.Ceiling(highest / step) + Math.Ceiling(-lowest / step) > TickCount) step = NiceStep(step * 1.01m);
        var minimum = -Math.Ceiling(-lowest / step) * step;
        return (minimum, minimum + step * TickCount);
    }

    private static decimal NiceStep(decimal value)
    {
        if (value <= 0m) return 1m;
        var magnitude = 1m;
        while (magnitude * 10m <= value) magnitude *= 10m;
        while (magnitude > value) magnitude /= 10m;
        foreach (var factor in (decimal[])[1m, 1.5m, 2m, 2.5m, 3m, 4m, 5m, 6m, 8m])
            if (magnitude * factor >= value) return magnitude * factor;
        return magnitude * 10m;
    }

    private static string Digits(int value) =>
        ProductionSalesNotes.Digits(value.ToString(CultureInfo.InvariantCulture));
}
