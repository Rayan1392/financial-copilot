import { faDigits } from "./data-ops-labels";
import type { OpsTone } from "./data-ops-labels";

// Feature 205 Slice A: labels and number formats of the «بورس کالا» admin page.

export const PRODUCER_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Unmapped: { label: "بدون نگاشت", tone: "warning" },
  Mapped: { label: "نگاشت‌شده", tone: "success" },
  Conflict: { label: "نام متفاوت", tone: "danger" },
};

export const REQUEST_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Running: { label: "در حال اجرا", tone: "running" },
  Succeeded: { label: "موفق", tone: "success" },
  Failed: { label: "ناموفق", tone: "danger" },
};

export const MARKET_LABEL: Record<string, string> = {
  Physical: "داخلی",
  Export: "صادراتی",
};

export const REQUEST_KIND: Record<string, string> = {
  ScheduledAfternoon: "خواندن عصر",
  ScheduledMorning: "خواندن صبح",
  Admin: "دستی",
  Backfill: "بک‌فیل",
};

export const BACKFILL_RUN_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Running: { label: "در حال اجرا", tone: "running" },
  CancelRequested: { label: "در حال توقف", tone: "warning" },
  Cancelled: { label: "متوقف‌شده", tone: "neutral" },
  Completed: { label: "کامل", tone: "success" },
  Failed: { label: "ناموفق", tone: "danger" },
};

export const BACKFILL_MONTH_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Pending: { label: "در انتظار", tone: "neutral" },
  Done: { label: "خوانده‌شده", tone: "success" },
  Failed: { label: "ناموفق", tone: "danger" },
};

/** Thousand rial (IME TotalPrice) → «۱٬۲۳۴٫۵ میلیارد تومان». */
export function faBillionToman(thousandRial: number | null | undefined) {
  if (thousandRial == null) return "—";
  const billionToman = thousandRial / 1e7;
  return `${billionToman.toLocaleString("fa-IR", { maximumFractionDigits: billionToman < 10 ? 2 : 0 })} میلیارد تومان`;
}

export function yearMonthLabel(yearMonth: number) {
  return faDigits(`${Math.floor(yearMonth / 100)}/${String(yearMonth % 100).padStart(2, "0")}`);
}

export const ESTIMATE_BLOCK: Record<string, string> = {
  None: "",
  NoImeSales: "فروشی در بورس کالا ثبت نشده",
  TooFewElapsedTradingDays: "کمتر از ۵ روز معاملاتی از ماه گذشته",
  TooFewCalibrationMonths: "کمتر از ۳ ماه سابقهٔ هم‌زمان با کدال",
  UnstableShare: "سهم بورس کالا از فروش ناپایدار است",
};

/** 0.545 → «۵۴٫۵٪». */
export function faShare(share: number | null | undefined) {
  if (share == null) return "—";
  return `${(share * 100).toLocaleString("fa-IR", { maximumFractionDigits: 1 })}٪`;
}

/** 12.3 → «+۱۲٫۳٪». */
export function faChange(percent: number | null | undefined) {
  if (percent == null) return "—";
  const text = Math.abs(percent).toLocaleString("fa-IR", { maximumFractionDigits: 1 });
  return `${percent >= 0 ? "+" : "−"}${text}٪`;
}

const toEnglishDigits = (value: string) =>
  value.trim().replace(/[۰-۹]/g, (digit) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)));

/** «۱۴۰۵/۰۹» or «140509» → 140509; null when not a month. */
export function parseYearMonth(text: string): number | null {
  const digits = toEnglishDigits(text).replace(/[^0-9]/g, "");
  if (digits.length !== 6) return null;
  const value = Number(digits);
  const month = value % 100;
  return month >= 1 && month <= 12 ? value : null;
}
