import { toPersianNumerals } from "@/lib/format/persian";
import type { ChartBarsPage } from "@/lib/chart/types";
import { cn } from "@/lib/utils";

/** Last price and change: the live price during the session, otherwise the newest bar's close. */
export function PriceSummary({
  page,
  livePrice,
  changePercent,
  className,
}: {
  page: ChartBarsPage;
  livePrice: number | null;
  changePercent: number | null;
  className?: string;
}) {
  const bars = page.bars;
  const last = bars.at(-1);
  if (!last) return null;
  const price = livePrice ?? last.close;
  const previous = bars.at(-2)?.close;
  const change =
    (livePrice != null ? changePercent : null) ??
    (previous ? ((last.close - previous) / previous) * 100 : null);
  const tone =
    change === null || change === 0
      ? "text-muted-foreground"
      : change > 0
        ? "text-emerald"
        : "text-rose";
  return (
    <div className={cn("flex items-baseline gap-2 font-fanum tabular-nums", className)}>
      {livePrice != null && <span className="text-xs text-muted-foreground">لحظه‌ای</span>}
      <span className="font-bold">
        {toPersianNumerals(Math.round(price).toLocaleString("en-US"))}
      </span>
      {change !== null && (
        <span dir="ltr" className={cn("text-xs", tone)}>
          {toPersianNumerals(`${change > 0 ? "+" : ""}${change.toFixed(2)}%`)}
        </span>
      )}
    </div>
  );
}
