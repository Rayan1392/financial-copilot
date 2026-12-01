import { formatNumber } from "@/lib/format/persian";
import { formatShamsiDate } from "@/lib/insight-localization";

// Feature 174: how the practice page writes dates, amounts and sides.

export const day = (date: string) => formatShamsiDate(`${date}T12:00:00Z`);

export const rial = (amount: number) => `${formatNumber(amount)} ریال`;

export const sideText = (side: "call" | "put") => (side === "call" ? "اختیار خرید" : "اختیار فروش");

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
