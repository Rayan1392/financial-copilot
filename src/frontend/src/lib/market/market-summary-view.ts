/**
 * Feature 213 slice C: the text of the market column built from the summary API, kept pure so the wording is tested
 * without rendering. The API decides the session state; this file only words it.
 */
import { formatNumber, toPersianDigits } from "@/lib/format/persian";
import type { MarketSummaryActivity, MarketSummarySession } from "@/lib/market-view.functions";
import { sessionName, tehranSessionDate } from "@/lib/market/market-session";

export type SessionBadgeTone = "open" | "lagging" | "quiet";

export interface SessionBadge {
  text: string;
  tone: SessionBadgeTone;
}

const clockFormat = new Intl.DateTimeFormat("en-GB", {
  timeZone: "Asia/Tehran",
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
});

/** «۱۰:۴۲» in Tehran time. */
export function tehranClock(iso: string): string {
  return toPersianDigits(clockFormat.format(new Date(iso)));
}

/** «امروز» for today's session, otherwise its weekday (or «۱۲ آبان» when older than a week). */
function dayOf(sessionDate: string, now: Date): string {
  return sessionDate === tehranSessionDate(now.toISOString())
    ? "امروز"
    : sessionName(sessionDate, now);
}

/**
 * Header badge (FR-12): one short status in place of the «به‌روزرسانی … پیش» and delay lines. The parts are joined
 * with «،» rather than the spec's «·», which next to Persian digits reads as a zero («۰»).
 */
export function sessionBadge(
  session: MarketSummarySession | null | undefined,
  now: Date = new Date(),
): SessionBadge | null {
  if (!session) return null;
  const dataAt = session.lastDataAtUtc ?? null;
  switch (session.state) {
    case "Open": {
      if (!dataAt) return { text: "باز", tone: session.isLagging ? "lagging" : "open" };
      const dataDay = tehranSessionDate(dataAt);
      const today = tehranSessionDate(now.toISOString());
      const when = dataDay === today ? tehranClock(dataAt) : dayOf(dataDay ?? "", now);
      return session.isLagging
        ? { text: `باز، داده ${when}`, tone: "lagging" }
        : { text: `باز، ${when}`, tone: "open" };
    }
    case "PreOpen":
      return { text: "پیش‌گشایش", tone: "quiet" };
    case "AfterClose":
      return { text: "بعد از معاملات", tone: "quiet" };
    default: {
      const last = session.lastTradingDate?.slice(0, 10);
      return {
        text: last ? `بسته، آخرین معامله ${dayOf(last, now)}` : "بسته",
        tone: "quiet",
      };
    }
  }
}

/** Rials as billion tomans: «۸٬۴۲۰ میلیارد تومان». */
export function formatTradeValue(rials: number): string {
  return `${formatNumber(Math.round(rials / 1e10))} میلیارد تومان`;
}

export interface TradeValueTile {
  /** «۸٬۴۲۰ میلیارد تومان». */
  value: string;
  /** The number and its unit apart, so the tile can set the unit smaller. */
  amount: string;
  unit: string;
  /** «▲ ۱۲٪ از میانگین ۲۰ روز», «تا این لحظه» while the session runs, or null without an average. */
  comparison: string | null;
  /** Sign of the comparison for its color; 0 when there is none. */
  direction: number;
  /** The session's day when it is not today, e.g. on a holiday. */
  day: string | null;
}

/**
 * The value-traded tile (FR-14). While the session is still running a part-day total against full-day averages would
 * always read as «below average», so the comparison waits for the close.
 */
export function tradeValueTile(
  activity: MarketSummaryActivity | null | undefined,
  session: MarketSummarySession | null | undefined,
  now: Date = new Date(),
): TradeValueTile | null {
  if (!activity || !(activity.tradeValue > 0)) return null;
  const day = activity.tradingDate.slice(0, 10);
  const isToday = day === tehranSessionDate(now.toISOString());
  const running = isToday && session?.state === "Open";
  let comparison: string | null = null;
  let direction = 0;
  if (running) comparison = "تا این لحظه";
  else if (activity.tradeValueAverage && activity.tradeValueAverage > 0) {
    const percent = Math.round((activity.tradeValue / activity.tradeValueAverage - 1) * 100);
    direction = Math.sign(percent);
    const glyph = percent > 0 ? "▲ " : percent < 0 ? "▼ " : "";
    comparison = `${glyph}${toPersianDigits(Math.abs(percent))}٪ از میانگین ۲۰ روز`;
  }
  return {
    value: formatTradeValue(activity.tradeValue),
    amount: formatNumber(Math.round(activity.tradeValue / 1e10)),
    unit: "میلیارد تومان",
    comparison,
    direction,
    day: isToday ? null : dayOf(day, now),
  };
}

/** «۱۲ نماد در سقف دامنه» when more companies share the limit than the list shows (FR-15). */
export function limitLine(
  count: number | null | undefined,
  side: "gainers" | "losers",
  shown = 3,
): string | null {
  if (!count || count <= shown) return null;
  return `${formatNumber(count)} نماد در ${side === "gainers" ? "سقف" : "کف"} دامنه`;
}

/** «۱۸۶٬۵۶۰» for index points (the direction glyph is drawn apart); null when unknown. */
export function formatIndexPoints(points: number | null | undefined): string | null {
  if (points == null || !Number.isFinite(points)) return null;
  return formatNumber(Math.abs(Math.round(points)));
}
