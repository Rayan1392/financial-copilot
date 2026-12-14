using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Engine;

/// <summary>Why a confirmed InsCode link was not joined into an instrument's engine input.</summary>
public enum HistoryJoinSkip
{
    /// <summary>The old code has no adjusted bars (an orphan code or a code not built yet).</summary>
    OldCodeNotBuilt,

    /// <summary>The old code's bars overlap the new code's (the link is inconsistent).</summary>
    Overlap,

    /// <summary>The new code's first bar does not continue the old code's last adjusted close within the allowed jump.</summary>
    PriceDiscontinuity
}

public sealed record HistoryJoin(long OldInsCode, int Bars, DateOnly From, DateOnly To);

public sealed record HistoryJoinSkipped(long OldInsCode, HistoryJoinSkip Reason, string Detail);

/// <summary>
/// The engine input of one instrument: its own current adjusted bars, preceded by the bars of confirmed older codes.
/// <paramref name="Bars"/> are oldest first.
/// </summary>
public sealed record TechnicalInput(
    long InsCode,
    IReadOnlyList<AdjustedDailyBar> Bars,
    IReadOnlyList<HistoryJoin> Joined,
    IReadOnlyList<HistoryJoinSkipped> Skipped);

/// <param name="MaxBars">Newest bars read per code (design: ≤ 3,000 for MA 200 on weekly plus warm-up).</param>
/// <param name="MaxJoinJumpPercent">
/// Largest allowed move from the old code's last adjusted close to the new code's first adjusted close. A confirmed link
/// can still be dropped from the engine input when the prices do not continue (reported, the stored link is untouched).
/// </param>
public sealed record TechnicalInputSettings(int MaxBars = 3000, decimal MaxJoinJumpPercent = 25m);

/// <summary>
/// Feature 199 phase 1 B1. Stored bars are never changed: the old code's adjusted bars are rescaled in memory by the new
/// code's factor on its first day, so a later event on the new code also adjusts the older history (backward adjustment
/// across the code change). Only links the owner confirmed are joined, oldest code first; a chain (A → B → C) is followed.
/// </summary>
public sealed class TechnicalInputReader(IAdjustedBarStore bars, IInsCodeLinkStore links, TechnicalInputSettings settings)
{
    private IReadOnlyList<InsCodeLink>? _confirmed;

    public async Task<TechnicalInput?> ReadAsync(long insCode, CancellationToken cancellationToken)
    {
        var own = (await bars.ReadCurrentAsync(insCode, settings.MaxBars, cancellationToken)).Select(ToBar).ToList();
        if (own.Count == 0)
            return null;

        _confirmed ??= await links.ListAsync(InsCodeLinkStatus.Confirmed, cancellationToken);
        var joined = new List<HistoryJoin>();
        var skipped = new List<HistoryJoinSkipped>();
        var result = own;
        var current = insCode;
        var visited = new HashSet<long> { insCode };
        while (result.Count < settings.MaxBars
               && _confirmed.Where(link => link.NewInsCode == current).OrderByDescending(link => link.OldLastDay).FirstOrDefault() is { } link
               && visited.Add(link.OldInsCode))
        {
            var older = (await bars.ReadCurrentAsync(link.OldInsCode, settings.MaxBars - result.Count, cancellationToken)).Select(ToBar).ToList();
            var outcome = Join(link.OldInsCode, older, result, settings.MaxJoinJumpPercent);
            if (outcome.Skipped is { } skip)
            {
                skipped.Add(skip);
                break;
            }

            result = outcome.Bars;
            joined.Add(outcome.Joined!);
            current = link.OldInsCode;
        }

        return new TechnicalInput(insCode, result, joined, skipped);
    }

    /// <summary>Prepends <paramref name="older"/> to <paramref name="newer"/>, rescaled by the newer series' first factor.</summary>
    public static (List<AdjustedDailyBar> Bars, HistoryJoin? Joined, HistoryJoinSkipped? Skipped) Join(
        long oldInsCode,
        IReadOnlyList<AdjustedDailyBar> older,
        IReadOnlyList<AdjustedDailyBar> newer,
        decimal maxJumpPercent)
    {
        if (older.Count == 0)
            return ([.. newer], null, new HistoryJoinSkipped(oldInsCode, HistoryJoinSkip.OldCodeNotBuilt, "no adjusted bars"));
        if (older[^1].TradingDate >= newer[0].TradingDate)
            return ([.. newer], null, new HistoryJoinSkipped(oldInsCode, HistoryJoinSkip.Overlap,
                $"old ends {older[^1].TradingDate:yyyy-MM-dd}, new starts {newer[0].TradingDate:yyyy-MM-dd}"));

        var scale = newer[0].Factor;
        var lastOld = older[^1].Close * scale;
        var jump = Math.Abs(newer[0].Close - lastOld) / lastOld * 100;
        if (jump > maxJumpPercent)
            return ([.. newer], null, new HistoryJoinSkipped(oldInsCode, HistoryJoinSkip.PriceDiscontinuity,
                $"first close moved {jump:0.##}% from the old code's last close"));

        var rescaled = older.Select(bar => Rescale(bar, scale)).ToList();
        rescaled.AddRange(newer);
        return (rescaled, new HistoryJoin(oldInsCode, older.Count, older[0].TradingDate, older[^1].TradingDate), null);
    }

    public static AdjustedDailyBar ToBar(AdjustedDailyBarView view)
    {
        var raw = new RawDailyBar(view.TradingDate, view.RawOpen, view.RawHigh, view.RawLow, view.RawClose, view.RawLast, null, view.RawVolume);
        var volumeFactor = view.Volume == 0 || view.RawVolume == 0 ? 1m : (decimal)view.RawVolume / view.Volume;
        return new AdjustedDailyBar(raw, view.Factor, view.Open, view.High, view.Low, view.Close, view.Last, volumeFactor, view.Volume,
            Enum.Parse<BarFactFlags>(view.Facts), Enum.Parse<BarDefectFlags>(view.Defects));
    }

    private static AdjustedDailyBar Rescale(AdjustedDailyBar bar, decimal scale)
    {
        if (scale == 1m)
            return bar;
        return bar with
        {
            Factor = bar.Factor * scale,
            Open = bar.Open * scale,
            High = bar.High * scale,
            Low = bar.Low * scale,
            Close = bar.Close * scale,
            Last = bar.Last * scale
        };
    }
}
