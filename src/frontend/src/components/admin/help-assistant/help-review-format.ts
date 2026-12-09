import type {
  HelpReviewGapReason,
  HelpReviewResult,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { lastTehranDays, tehranDayRangeToUtc } from "@/lib/format/tehran-day-range";
import { formatNumber, toPersianDigits } from "@/lib/format/persian";

// Feature 194 change admin-review: labels and formats shared by the review tabs.

export const resultLabels: Record<HelpReviewResult, string> = {
  answered: "پاسخ داد",
  notInGuide: "در راهنما نبود",
  askMainChat: "پرسش مربوط به چت",
  offTopic: "بی‌ربط",
  limit: "سقف روزانه",
  failure: "خطای سرویس",
};

/** Badge classes per result; the chart uses the matching `resultColors`. */
export const resultBadgeClasses: Record<HelpReviewResult, string> = {
  answered: "bg-emerald-50 text-emerald-800 ring-emerald-200",
  notInGuide: "bg-amber-50 text-amber-800 ring-amber-200",
  askMainChat: "bg-indigo-50 text-indigo-800 ring-indigo-200",
  offTopic: "bg-slate-100 text-slate-700 ring-slate-200",
  limit: "bg-orange-50 text-orange-800 ring-orange-200",
  failure: "bg-rose-50 text-rose-800 ring-rose-200",
};

export const resultColors: Record<HelpReviewResult, string> = {
  answered: "#10b981",
  notInGuide: "#f59e0b",
  askMainChat: "#6366f1",
  offTopic: "#94a3b8",
  limit: "#fb923c",
  failure: "#ef4444",
};

export const gapReasonLabels: Record<HelpReviewGapReason, string> = {
  notInGuide: "در راهنما نبود",
  disliked: "👎 ناراضی",
  both: "نبود · 👎",
};

export const channelLabels: Record<string, string> = {
  web: "وب",
  mobile: "موبایل",
  "telegram-support": "پشتیبانی تلگرام",
};

export const rangeChoices = [
  { days: 1, label: "امروز" },
  { days: 7, label: "۷ روز" },
  { days: 30, label: "۳۰ روز" },
  { days: 90, label: "۹۰ روز" },
] as const;

/** The last `days` Tehran days (today included) as UTC bounds. */
export function lastDaysUtc(days: number, now: Date = new Date()) {
  const { from, to } = lastTehranDays(days, now);
  const { fromUtc, toUtc } = tehranDayRangeToUtc(from, to);
  return { from, to, fromUtc: fromUtc!, toUtc: toUtc! };
}

export function formatSeconds(milliseconds: number) {
  return `${toPersianDigits((milliseconds / 1000).toFixed(1))} ث`;
}

export function formatCount(value: number) {
  return formatNumber(value);
}

export function formatShare(part: number, whole: number) {
  return whole === 0 ? "—" : `${toPersianDigits(Math.round((part / whole) * 100))}٪`;
}

/** Big token counts: «۱۹٫۲ م» for millions, «۴۵۰ هزار» for thousands. */
export function formatTokens(value: number) {
  if (value >= 1_000_000)
    return `${toPersianDigits((value / 1_000_000).toFixed(1)).replace(".", "٫")} م`;
  if (value >= 10_000) return `${formatNumber(Math.round(value / 1000))} هزار`;
  return formatNumber(value);
}
