import { formatNumber, formatPercent } from "@/lib/format/persian";
import type {
  MarketIndexObservation,
  MarketSummaryActivity,
  MarketSummarySession,
} from "@/lib/market-view.functions";
import {
  formatIndexPoints,
  sessionBadge,
  tradeValueTile,
  type SessionBadgeTone,
} from "@/lib/market/market-summary-view";
import { cn } from "@/lib/utils";

const DOT: Record<SessionBadgeTone, string> = {
  open: "bg-market-up",
  lagging: "bg-gold",
  quiet: "bg-muted-foreground/50",
};

/** Feature 213: the market's state next to the column title («باز، ۱۰:۴۲», «بسته، آخرین معامله چهارشنبه»). */
export function SessionBadgeChip({
  session,
  className,
}: {
  session: MarketSummarySession | null | undefined;
  className?: string;
}) {
  const badge = sessionBadge(session);
  if (!badge) return null;
  return (
    <span
      data-testid="market-session-badge"
      data-tone={badge.tone}
      className={cn(
        "inline-flex min-w-0 items-center gap-1.5 truncate rounded-full bg-background/60 px-2 py-0.5 text-[11px] font-medium tabular-nums font-fanum",
        badge.tone === "lagging" ? "text-gold" : "text-muted-foreground",
        className,
      )}
    >
      <span aria-hidden="true" className={cn("size-1.5 shrink-0 rounded-full", DOT[badge.tone])} />
      <span className="truncate">{badge.text}</span>
    </span>
  );
}

/**
 * «▲ ۱۸۶٬۵۶۰ (۱٫۸۳٪)»: the glyph first (rightmost in RTL, like every change in the product), then index points and the
 * unsigned percent; the glyph with the signed percent alone when the points are unknown.
 */
export function IndexChangeLine({
  index,
  className,
}: {
  index: MarketIndexObservation;
  className?: string;
}) {
  const change = index.changePercent;
  if (change == null || !Number.isFinite(change)) {
    return <span className={cn("text-muted-foreground", className)}>–</span>;
  }
  const tone =
    change > 0 ? "text-market-up" : change < 0 ? "text-market-down" : "text-muted-foreground";
  const points = formatIndexPoints(index.changeValue);
  const direction = change > 0 ? "افزایش" : change < 0 ? "کاهش" : "بدون تغییر";
  return (
    <span
      data-testid="index-change"
      className={cn("inline-flex items-center gap-1 tabular-nums font-fanum", tone, className)}
    >
      {change !== 0 && <span aria-hidden="true">{change > 0 ? "▲" : "▼"}</span>}
      {points ? (
        <>
          <bdi dir="ltr">{points}</bdi>
          <bdi dir="ltr" className="opacity-80">
            ({formatPercent(Math.abs(change), false)})
          </bdi>
        </>
      ) : (
        <bdi dir="ltr">{formatPercent(change)}</bdi>
      )}
      <span className="sr-only">{direction}</span>
    </span>
  );
}

/**
 * Feature 213 FR-14: value traded of listed companies against its 20-session average, and the session's breadth.
 * A tile whose data is missing is left out.
 */
export function MarketActivityTiles({
  activity,
  session,
  className,
}: {
  activity: MarketSummaryActivity | null | undefined;
  session: MarketSummarySession | null | undefined;
  className?: string;
}) {
  const value = tradeValueTile(activity, session);
  const breadthTotal = activity ? activity.advancing + activity.declining + activity.unchanged : 0;
  if (!value && breadthTotal === 0) return null;
  return (
    <div className={cn("grid grid-cols-2 gap-2", className)}>
      {value && (
        <div
          data-testid="trade-value-tile"
          className="min-w-0 rounded-xl bg-background/60 px-3 py-2.5"
        >
          <p className="truncate text-[11px] text-muted-foreground">
            ارزش معاملات سهام
            {value.day && <span> · {value.day}</span>}
          </p>
          <p className="mt-1 text-sm font-semibold leading-tight tabular-nums font-fanum text-foreground">
            {value.amount}{" "}
            <span className="text-[10px] font-normal text-muted-foreground">{value.unit}</span>
          </p>
          {value.comparison && (
            <p
              className={cn(
                "mt-0.5 text-[10px] leading-snug tabular-nums font-fanum",
                value.direction > 0
                  ? "text-market-up"
                  : value.direction < 0
                    ? "text-market-down"
                    : "text-muted-foreground",
              )}
            >
              {value.comparison}
            </p>
          )}
        </div>
      )}
      {activity && breadthTotal > 0 && (
        <div data-testid="breadth-tile" className="min-w-0 rounded-xl bg-background/60 px-3 py-2.5">
          <p className="truncate text-[11px] text-muted-foreground">مثبت / منفی</p>
          <p className="mt-1 text-sm font-semibold tabular-nums font-fanum">
            <span className="text-market-up">{formatNumber(activity.advancing)}</span>
            <span className="text-muted-foreground"> / </span>
            <span className="text-market-down">{formatNumber(activity.declining)}</span>
          </p>
          <div
            className="mt-1.5 flex h-1.5 w-full overflow-hidden rounded-full bg-muted"
            role="img"
            aria-label={`${formatNumber(activity.advancing)} نماد مثبت، ${formatNumber(activity.declining)} نماد منفی، ${formatNumber(activity.unchanged)} نماد بدون تغییر`}
          >
            <span
              className="h-full bg-market-up"
              style={{ width: `${(activity.advancing / breadthTotal) * 100}%` }}
            />
            <span
              className="h-full bg-muted-foreground/30"
              style={{ width: `${(activity.unchanged / breadthTotal) * 100}%` }}
            />
            <span
              className="h-full bg-market-down"
              style={{ width: `${(activity.declining / breadthTotal) * 100}%` }}
            />
          </div>
        </div>
      )}
    </div>
  );
}
