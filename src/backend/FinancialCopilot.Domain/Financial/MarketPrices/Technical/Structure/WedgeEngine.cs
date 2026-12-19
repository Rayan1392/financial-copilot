using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record WedgeEvidence(double Margin, double Contraction, int EvaluatedOffset);

public static class WedgeEngine
{
    public const string Version = "wedge-1";
    public const string Rising = "RisingWedge";
    public const string Falling = "FallingWedge";

    public static TriangleScan? Scan(TechnicalSeries s, IReadOnlySet<string> enabled, CancellationToken token)
    {
        if (s.Count < 27 || !(enabled.Contains(Rising) || enabled.Contains(Falling))) return null;
        var run = 0;
        for (var i = 0; i < s.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (s.Facts[i].HasFlag(BarFactFlags.PostHalt)) run = 0;
            run = StructureEngine.Usable(s,i) && s.Low[i] > 0 && s.High[i] >= s.Low[i] && s.Close[i] > 0
                ? run + 1 : 0;
            if (run >= 27)
                return TriangleEngine.EvaluateConvergence(s, StructureEngine.ConfirmedSwings(s),
                    enabled, token, wedges: true);
        }
        return null;
    }

    // Same contact, containment and contraction thresholds as triangles, disjoint slope intervals.
    internal static string? Classify(TriangleLine upper, TriangleLine lower, double flat, double apex)
    {
        if (upper.At(apex) <= 0 || lower.Slope <= upper.Slope) return null;
        if (upper.Slope > flat) return Rising;
        if (lower.Slope < -flat) return Falling;
        return null;
    }
}
