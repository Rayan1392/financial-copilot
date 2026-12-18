using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Infrastructure.Conversations;

public sealed record AnchorProof(decimal Factor, string Fingerprint);
public sealed class LayoutAnchors(TechnicalInputReader reader)
{
    public static decimal? Reprice(decimal price, AnchorProof prior, AnchorProof current)
    {
        if (prior.Fingerprint != current.Fingerprint || prior.Factor <= 0 || current.Factor <= 0) return null;
        if (prior.Factor == current.Factor) return price;
        try { return price * current.Factor / prior.Factor; }
        catch (OverflowException) { return null; }
    }

    public async Task<(ChartDocument Document, string Evidence, bool Review)> ResolveAsync(
        ChartDocument doc, string? context, string? saved, CancellationToken ct)
    {
        if (doc.Items is not { Length: > 0 } drawings) return (doc, "{}", false);
        var parts = context!.Split('/');
        var input = await reader.ReadAsync(long.Parse(parts[0]), ct);
        if (input is null) return (doc, "{}", true);
        var prior = saved is null ? null : JsonSerializer.Deserialize<Dictionary<DateOnly, AnchorProof>>(saved);
        var proof = new Dictionary<DateOnly, AnchorProof>();
        var dates = drawings.SelectMany(d => d.Points).Select(p => p.Date).ToHashSet();
        var priceDates = drawings.Where(d => d.Tool != "dateRange")
            .SelectMany(d => d.Points).Select(p => p.Date).ToHashSet();
        var groups = input.Bars.GroupBy(b => parts[1] switch
        {
            "Weekly" => TechnicalRatingVotes.WeekStart(b.TradingDate).DayNumber,
            "Monthly" => TechnicalSeries.ShamsiMonthKey(b.TradingDate),
            _ => b.TradingDate.DayNumber
        }).ToArray();
        var indices = new Dictionary<DateOnly,int>();
        for (var n = 0; n < groups.Length; n++)
        {
            var group = groups[n];
            var date = group.Last().TradingDate;
            if (!dates.Contains(date)) continue;
            indices[date] = n;
            if (parts[2] == "Raw" || !priceDates.Contains(date)) { proof[date] = new(1, "raw"); continue; }
            var factor = group.First().Factor;
            if (factor <= 0 || group.Any(b => b.Factor != factor || b.Raw.Close <= 0))
            {
                if (saved is not null) return (doc, "{}", true);
                proof[date] = new(0, "mixed");
                continue;
            }
            var raw = string.Join("|", group.Select(b => FormattableString.Invariant(
                $"{b.TradingDate:yyyyMMdd}/{b.Raw.Open:G29}/{b.Raw.High:G29}/{b.Raw.Low:G29}/{b.Raw.Close:G29}")));
            proof[date] = new(factor, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))));
        }
        if (proof.Count != dates.Count) return (doc, "{}", true);
        foreach (var drawing in drawings)
        {
            if (drawing.Tool == "dateRange") continue;
            var points = drawing.Points;
            for (int j = 0; j < points.Length && prior is not null; j++)
            {
                var point = points[j];
                if (!prior.TryGetValue(point.Date, out var old) ||
                    Reprice(point.Price, old, proof[point.Date]) is not decimal price) return (doc, "{}", true);
                points[j] = point with { Price = price };
            }
            if (!doc.ValidDrawing(drawing)) return (doc, "{}", true);
            if (drawing.Tool == "parallelStraightLine")
            {
                var (a,b,c) = (points[0],points[1],points[2]);
                if ((indices[b.Date]-indices[a.Date])*(c.Price-a.Price) ==
                    (indices[c.Date]-indices[a.Date])*(b.Price-a.Price)) return (doc, "{}", true);
            }
        }
        return (doc, JsonSerializer.Serialize(proof), false);
    }
}
