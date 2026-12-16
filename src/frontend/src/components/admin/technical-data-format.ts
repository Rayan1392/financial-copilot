import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type { OpsTone } from "./data-ops-labels";

// Feature 199 phase 0 (C2): labels and formatting of «پوشش داده تکنیکال».

export const DEFECT_LABELS: Record<string, string> = {
  MissingOhlc: "بدون باز/بیشینه/کمینه",
  MissingLast: "بدون آخرین قیمت",
  CloseOutsideRange: "پایانی بیرون از دامنهٔ روز (قدیمی)",
  VolumeUnadjusted: "حجم تعدیل‌نشده",
  ProvisionalAdjustment: "تعدیل موقت",
  LimitUnknown: "دامنهٔ نوسان نامعلوم",
};

export const FACT_LABELS: Record<string, string> = {
  LimitClose: "بسته‌شدن در سقف/کف",
  QueueEvidence: "شواهد صف",
  PostHalt: "پس از توقف",
  BelowBaseVolume: "زیر حجم مبنا",
  ZeroTradeDay: "بدون معامله",
  CloseOutsideDayRange: "پایانی بیرون از دامنهٔ معاملات روز",
  DerivedAdjustment: "تعدیل از قیمت دیروز",
};

export const UNIVERSE_CLASS_LABELS: Record<string, string> = {
  Share: "سهام",
  EquityFund: "صندوق سهامی و اهرمی",
  CommodityFund: "صندوق طلا و کالایی",
  UnclassifiedFund: "صندوق بدون دسته",
  Index: "شاخص",
  Excluded: "خارج از دامنه",
};

export const EXCLUSION_LABELS: Record<string, string> = {
  NotNormalBoard: "تابلوی غیرعادی (خرد، بلوک)",
  InstrumentTypeOutOfScope: "نوع ابزار خارج از دامنه (حق تقدم، اوراق، اختیار، گواهی…)",
  FundCategoryOutOfScope: "صندوق خارج از دامنه (درآمد ثابت، مختلط، پروژه…)",
  MissingCatalogueCodes: "بدون ISIN یا کد بازار",
};

export const INELIGIBILITY_LABELS: Record<string, string> = {
  TooFewTradingDays: "روز معاملهٔ کم",
  LowMedianValue: "ارزش معاملات کم",
  NotTradingNow: "بدون معامله در روزهای اخیر",
};

/** Rials as billion tomans (÷ 10¹⁰), the unit the admin pages use for traded value. */
export function faBillionToman(rial: number | null | undefined) {
  return rial == null
    ? "—"
    : (rial / 1e10).toLocaleString("fa-IR", { maximumFractionDigits: rial < 1e10 ? 2 : 1 });
}

/** Markets of the band sampling: ISIN prefixes of the normal board. */
export const BAND_MARKET_LABELS: Record<string, string> = {
  IRO1: "سهام بورس",
  IRO3: "سهام فرابورس",
  IRO7: "بازار پایه",
  IRT1: "صندوق‌های بورس",
  IRT3: "صندوق‌های فرابورس",
  IRTK: "صندوق‌های کالایی",
  IRTE: "صندوق‌های انرژی و پروژه",
  "IRT1:LEV": "صندوق‌های اهرمی بورس",
  "IRT1:EQ": "صندوق‌های سهامی بورس",
  "IRT1:COM": "صندوق‌های کالایی بورس",
  "IRT3:LEV": "صندوق‌های اهرمی فرابورس",
  "IRT3:EQ": "صندوق‌های سهامی فرابورس",
  "IRT3:COM": "صندوق‌های کالایی فرابورس",
};

export const BACKFILL_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Queued: { label: "در صف", tone: "info" },
  Running: { label: "در حال اجرا", tone: "running" },
  CancelRequested: { label: "درخواست توقف", tone: "warning" },
  Cancelled: { label: "متوقف شد", tone: "neutral" },
  Completed: { label: "تمام شد", tone: "success" },
  Failed: { label: "ناموفق", tone: "danger" },
};

export const LINK_STATUS: Record<string, { label: string; tone: OpsTone }> = {
  Proposed: { label: "پیشنهادی", tone: "warning" },
  Confirmed: { label: "تأییدشده", tone: "success" },
  Rejected: { label: "ردشده", tone: "neutral" },
};

export const EVIDENCE_LABELS: Record<string, string> = {
  BasePriceMatches: "قیمت مبنا = آخرین پایانی",
  PriceWithinJump: "پایانی در محدودهٔ پرش مجاز",
};

/** A date-only value («2025-01-04») as a Shamsi date in Persian digits. */
export function faDate(value: string | null | undefined) {
  if (!value) return "—";
  const date = new Date(`${value.slice(0, 10)}T12:00:00Z`);
  return Number.isNaN(date.getTime())
    ? value
    : date.toLocaleDateString("fa-IR-u-ca-persian", {
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
      });
}

export function faPercent(value: number | null | undefined) {
  return value == null ? "—" : `${value.toLocaleString("fa-IR", { maximumFractionDigits: 2 })}٪`;
}

export function describeTechnicalDataError(error: unknown): string {
  if (error instanceof FinancialCopilotApiError) {
    const detail = error.extensions.error;
    if (typeof detail === "string" && detail) return detail;
    if (error.status === 403) return "دسترسی مدیریت داده لازم است.";
    if (error.status === 409) return "این کار در حال اجراست یا با وضعیت فعلی تداخل دارد.";
  }
  return "درخواست انجام نشد؛ دوباره تلاش کنید.";
}

// Feature 199 phase 1: gauge labels (owner-approved wording, design rev 2).
export const RATING_LABELS: Record<string, { label: string; tone: OpsTone }> = {
  StrongPositive: { label: "مثبت قوی", tone: "success" },
  Positive: { label: "مثبت", tone: "success" },
  Neutral: { label: "خنثی", tone: "neutral" },
  Negative: { label: "منفی", tone: "danger" },
  StrongNegative: { label: "منفی قوی", tone: "danger" },
};

export const SNAPSHOT_TIMEFRAME_LABELS: Record<string, string> = {
  Daily: "روزانه",
  Weekly: "هفتگی",
};
