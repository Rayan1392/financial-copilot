import { formatNumber } from "@/lib/format/persian";
import { formatShamsiDate } from "@/lib/insight-localization";

// Feature 174: how the practice page writes dates, amounts and sides.

export const day = (date: string) => formatShamsiDate(`${date}T12:00:00Z`);

export const rial = (amount: number) => `${formatNumber(amount)} ریال`;

export const sideText = (side: "call" | "put") => (side === "call" ? "اختیار خرید" : "اختیار فروش");

/**
 * Change 174 broker-style-terminal (OQ-266, amends D10 of 174): the colour of a profit, a loss or a price change, which
 * always keeps its sign too. Only the colour differs: same size and weight, no animation. Zero has none.
 */
export const toneClass = (value: number) =>
  value > 0 ? "gain-text" : value < 0 ? "loss-text" : undefined;

const CLOCK = new Intl.DateTimeFormat("fa-IR", {
  timeZone: "Asia/Tehran",
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
});

/** Jalali date and Tehran time of an instant. */
export const moment = (instant: string) =>
  `${formatShamsiDate(instant)}، ساعت ${CLOCK.format(new Date(instant))}`;

/** Whole calendar days between two dates. */
export const daysBetween = (from: string, to: string) =>
  Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000);
