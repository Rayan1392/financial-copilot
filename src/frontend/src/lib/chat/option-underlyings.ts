import { fillWording } from "@/lib/chat/option-analytics";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
} from "@/lib/chat/option-comparison";

/*
 * Feature 188 part A: the underlyings that have listed options (the server's OptionUnderlyingsAnalysis), and the
 * detail rows of `GET /api/v1/market/options/underlyings?detail=true` behind the symbol menu. Neutral wording (OQ-193):
 * no ranking or advice words; the order is stated as what it is.
 */

export type OptionUnderlyingsSide = "Any" | "Calls" | "Puts";
export type OptionUnderlyingClass = "Share" | "FundUnit" | "Unknown";

export interface OptionUnderlyingsRow {
  symbol: string;
  underlyingClass: OptionUnderlyingClass | string;
  activeCalls: number;
  activePuts: number;
  /** ISO dates (yyyy-MM-dd). */
  nearestExpiry: string;
  farthestExpiry: string;
  putOpenInterest: number;
  /** Puts with an ask in a current book; null when the book is not current. */
  putsWithAsk: number | null;
  /** Latest price of the underlying in rial (change hedge-input-form); absent from an older API or without a quote. */
  lastPrice?: number | null;
  /** ISO date (yyyy-MM-dd) of `lastPrice`. */
  priceDate?: string | null;
}

export interface OptionUnderlyingsAnalysis {
  side: OptionUnderlyingsSide | string;
  requestedSymbol?: string | null;
  rows: OptionUnderlyingsRow[];
  totalUnderlyings: number;
  orderBookObservedAt?: string | null;
}

export const OPTION_UNDERLYINGS = {
  titleAny: "نمادهای دارای اختیار معامله",
  titlePuts: "نمادهای دارای اختیار فروش",
  titleCalls: "نمادهای دارای اختیار خرید",
  counts: "{0} نماد از {1} نماد دارای اختیار معامله",
  order:
    "ترتیب: موقعیت باز اختیار فروش، از بیشتر به کمتر. فقط قراردادهای سررسیدنشده شمرده شده‌اند.",
  symbolHas: "{0} اختیار معامله دارد: {1} اختیار فروش و {2} اختیار خرید سررسیدنشده.",
  noPutsButCalls: "{0} اکنون اختیار فروش سررسیدنشده‌ای ندارد؛ {2} اختیار خرید دارد.",
  noCallsButPuts: "{0} اکنون اختیار خرید سررسیدنشده‌ای ندارد؛ {1} اختیار فروش دارد.",
  bookTime: "اختیارهای فروش با سفارش فروش از دفتر سفارش {0} شمرده شده‌اند.",
  bookNotCurrent:
    "دفتر سفارش جلسهٔ جاری در دست نیست؛ شمار اختیارهای فروش با سفارش فروش نشان داده نشده است.",
  showAll: "نمایش همهٔ {0} نماد",
} as const;

export const OPTION_UNDERLYINGS_COLUMNS = {
  symbol: "نماد",
  calls: "اختیار خرید",
  puts: "اختیار فروش",
  nearest: "نزدیک‌ترین سررسید",
  farthest: "دورترین سررسید",
  putOpenInterest: "موقعیت باز فروش",
  putsWithAsk: "فروش با سفارش فروش",
} as const;

export const OPTION_UNDERLYING_CLASS_TEXT: Record<string, string> = {
  Share: "سهم",
  FundUnit: "واحد صندوق",
  Unknown: "نوع نامعلوم",
};

/** Rows the card shows before «نمایش همه». */
export const OPTION_UNDERLYINGS_VISIBLE_ROWS = 15;

export function underlyingsTitle(data: OptionUnderlyingsAnalysis): string {
  if (data.side === "Puts") return OPTION_UNDERLYINGS.titlePuts;
  if (data.side === "Calls") return OPTION_UNDERLYINGS.titleCalls;
  return OPTION_UNDERLYINGS.titleAny;
}

/** The sentence of a one-symbol question, or null for the list. */
export function underlyingsSymbolSentence(data: OptionUnderlyingsAnalysis): string | null {
  if (!data.requestedSymbol || data.rows.length !== 1) return null;
  const row = data.rows[0];
  const template =
    data.side === "Puts" && row.activePuts === 0
      ? OPTION_UNDERLYINGS.noPutsButCalls
      : data.side === "Calls" && row.activeCalls === 0
        ? OPTION_UNDERLYINGS.noCallsButPuts
        : OPTION_UNDERLYINGS.symbolHas;
  return fillWording(
    template,
    row.symbol,
    formatOptionCount(row.activePuts),
    formatOptionCount(row.activeCalls),
  );
}

export function underlyingsCountsText(data: OptionUnderlyingsAnalysis): string {
  return fillWording(
    OPTION_UNDERLYINGS.counts,
    formatOptionCount(data.rows.length),
    formatOptionCount(data.totalUnderlyings),
  );
}

export function underlyingsBookText(data: OptionUnderlyingsAnalysis): string {
  const time = data.rows.some((row) => row.putsWithAsk !== null)
    ? formatOptionDateTime(data.orderBookObservedAt)
    : null;
  return time ? fillWording(OPTION_UNDERLYINGS.bookTime, time) : OPTION_UNDERLYINGS.bookNotCurrent;
}

export function underlyingsDate(isoDate: string): string {
  return formatOptionDate(isoDate);
}

/** Every Persian string of this module, for the neutral-wording test. */
export const OPTION_UNDERLYINGS_ALL_TEXT: readonly string[] = [
  ...Object.values(OPTION_UNDERLYINGS),
  ...Object.values(OPTION_UNDERLYINGS_COLUMNS),
  ...Object.values(OPTION_UNDERLYING_CLASS_TEXT),
];

// ── Symbol menu ─────────────────────────────────────────────────────────────────────────────────────────────────

/** What the symbol menu needs to know about one symbol's listed options. */
export interface ListedOptions {
  /** At least one unexpired listed contract (the Feature 168 «اختیار خرید X» item). */
  any: boolean;
  /** At least one unexpired listed put (the «اختیار فروش X» item). */
  puts: boolean;
}

export const NO_LISTED_OPTIONS: ListedOptions = { any: false, puts: false };

/** Stored symbols use Arabic letter forms; compare after folding «ي/ى/ك» and trimming. */
export const normalizeOptionSymbol = (symbol: string) =>
  symbol.trim().replace(/[يى]/g, "ی").replace(/ك/g, "ک");

/**
 * Reads the underlyings response. An older API answers `detail=true` with the plain symbol list; puts are then
 * unknown and the put item stays hidden.
 */
export function listedOptionsOf(
  data: OptionUnderlyingsAnalysis | string[] | null | undefined,
  symbol: string,
): ListedOptions {
  if (!data || symbol.trim().length === 0) return NO_LISTED_OPTIONS;
  const wanted = normalizeOptionSymbol(symbol);
  if (Array.isArray(data))
    return { any: data.some((item) => normalizeOptionSymbol(item) === wanted), puts: false };
  const row = data.rows.find((item) => normalizeOptionSymbol(item.symbol) === wanted);
  if (!row) return NO_LISTED_OPTIONS;
  return { any: row.activeCalls + row.activePuts > 0, puts: row.activePuts > 0 };
}
