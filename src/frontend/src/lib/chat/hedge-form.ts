import { toPersianNumerals } from "@/lib/format/persian";
import {
  normalizeOptionSymbol,
  type OptionUnderlyingsAnalysis,
  type OptionUnderlyingsRow,
} from "@/lib/chat/option-underlyings";

/*
 * Change 188 hedge-input-form: the hedge form of the «پوشش ریسک» catalog question. The user picks an underlying with
 * puts and writes a share count or an amount; the form sends one plain hedge question to the chat. Neutral wording
 * (OQ-193): the form sends a question, it never promises a recommendation.
 */

/** The approximate buy fee the owner gave for the amount → shares estimate (0.4%); not the exact broker fee. */
export const HEDGE_FORM_BUY_FEE = 0.004;

/** Significant figures kept when the estimate is rounded down (OQ-435). */
export const HEDGE_FORM_SIGNIFICANT_FIGURES = 3;

/** The largest share count the form accepts; far above any real holding, below the chat's number range. */
export const HEDGE_FORM_MAX_SHARES = 100_000_000_000;

export type HedgeHoldingMode = "shares" | "amount";
export type HedgeAmountUnit = "toman" | "rial";

export const HEDGE_FORM = {
  title: "پوشش ریسک سهام با اختیار فروش",
  description: "نماد و مقدار داشته را بنویسید تا پرسش در چت ارسال شود.",
  symbolLabel: "نماد",
  symbolPlaceholder: "نماد یا نام شرکت…",
  symbolHint: "فقط نمادهایی که اختیار فروش سررسیدنشده دارند.",
  symbolsLoading: "در حال گرفتن فهرست نمادها…",
  symbolsFailed: "فهرست نمادهای دارای اختیار فروش گرفته نشد.",
  retry: "تلاش مجدد",
  noSymbol: "نمادی با اختیار فروش یافت نشد",
  noUnderlyings: "اکنون نمادی با اختیار فروش سررسیدنشده در دست نیست.",
  lastPrice: "آخرین قیمت: {0} ریال ({1})",
  noPrice: "قیمت این نماد در دست نیست؛ تعداد سهم را بنویسید.",
  holdingLabel: "مقدار داشته",
  sharesMode: "تعداد سهم",
  amountMode: "مبلغ",
  sharesLabel: "تعداد سهم",
  sharesPlaceholder: "مثلاً ۲۰۰٬۰۰۰",
  amountLabel: "مبلغ",
  amountPlaceholder: "مثلاً ۵۰۰ میلیون",
  toman: "تومان",
  rial: "ریال",
  estimate: "حدود {0} سهم با آخرین قیمت و کارمزد خرید حدود ۰٫۴٪",
  belowOneShare: "این مبلغ با آخرین قیمت از یک سهم کمتر است.",
  invalidNumber: "یک عدد مثبت بنویسید.",
  tooLarge: "این عدد بزرگ‌تر از حد فرم است.",
  preview: "پرسشی که ارسال می‌شود:",
  send: "ارسال پرسش به چت",
  cost: "هر پاسخ پوشش ریسک ۳ اعتبار",
  back: "بازگشت به فهرست",
} as const;

/** Every Persian string of this module, for the neutral-wording test. */
export const HEDGE_FORM_ALL_TEXT: readonly string[] = Object.values(HEDGE_FORM);

const DIGIT_MAP: Record<string, string> = {
  "۰": "0",
  "۱": "1",
  "۲": "2",
  "۳": "3",
  "۴": "4",
  "۵": "5",
  "۶": "6",
  "۷": "7",
  "۸": "8",
  "۹": "9",
  "٠": "0",
  "١": "1",
  "٢": "2",
  "٣": "3",
  "٤": "4",
  "٥": "5",
  "٦": "6",
  "٧": "7",
  "٨": "8",
  "٩": "9",
};

/** Scale words a user may type after the number: «۵۰۰ میلیون», «۲ میلیارد», «۲۰۰ هزار». */
const SCALES: readonly [RegExp, number][] = [
  [/(?:میلیارد|billion|b)$/iu, 1_000_000_000],
  [/(?:میلیون|million|m)$/iu, 1_000_000],
  [/(?:هزار|thousand|k)$/iu, 1_000],
];

/**
 * A positive number as typed: Persian, Arabic or Latin digits, «٬» «,» or spaces between thousands, «٫» or «.» for
 * decimals, and an optional scale word («هزار», «میلیون», «میلیارد»). Null when it is not one positive number.
 */
export function parseFormNumber(text: string): number | null {
  let value = text.trim().replace(/[۰-۹٠-٩]/g, (digit) => DIGIT_MAP[digit] ?? digit);
  let scale = 1;
  for (const [pattern, factor] of SCALES) {
    if (pattern.test(value)) {
      value = value.replace(pattern, "").trim();
      scale = factor;
      break;
    }
  }
  value = value.replace(/[٬,\s‌]/g, "").replace("٫", ".");
  if (!/^\d+(?:\.\d+)?$/.test(value)) return null;
  const number = Number(value) * scale;
  return Number.isFinite(number) && number > 0 ? number : null;
}

/** Rounds a positive whole number down to `figures` significant figures: 199,203 → 199,000; 452 → 452. */
export function roundDownSignificant(
  value: number,
  figures = HEDGE_FORM_SIGNIFICANT_FIGURES,
): number {
  const whole = Math.floor(value);
  if (whole <= 0) return 0;
  const digits = Math.floor(Math.log10(whole)) + 1;
  if (digits <= figures) return whole;
  const step = 10 ** (digits - figures);
  return Math.floor(whole / step) * step;
}

/**
 * Change hedge-input-form D3: the shares an amount buys at the last price after the approximate buy fee, rounded down
 * to three significant figures. Zero when the amount is less than one share; null without a price.
 */
export function estimateShares(
  amount: number,
  unit: HedgeAmountUnit,
  lastPriceRial: number | null | undefined,
): number | null {
  if (!lastPriceRial || !(lastPriceRial > 0) || !(amount > 0)) return null;
  const rial = unit === "toman" ? amount * 10 : amount;
  return roundDownSignificant(rial / (lastPriceRial * (1 + HEDGE_FORM_BUY_FEE)));
}

/** «۱۹۹٬۰۰۰»: the share count as the form writes it in the question. */
export function formatShareCount(shares: number): string {
  return toPersianNumerals(Math.round(shares).toLocaleString("en-US"));
}

/**
 * The question the form sends. The chat reads it with the same symbol and share count (pinned on the server by
 * HedgeInputForm188Tests).
 */
export function hedgeQuestion(shares: number, symbol: string): string {
  return `پوشش ریسک ${formatShareCount(shares)} سهم ${symbol.trim()} با اختیار فروش`;
}

/** The rows the form offers: underlyings with at least one unexpired put, in the server's order. */
export function hedgeUnderlyings(
  data: OptionUnderlyingsAnalysis | string[] | null | undefined,
): OptionUnderlyingsRow[] {
  if (!data || Array.isArray(data)) return [];
  return data.rows.filter((row) => row.activePuts > 0);
}

const SEARCH_LIMIT = 20;

/**
 * Rows matching the typed text: symbols that start with it first, then symbols that contain it, then symbols the
 * symbol search found for it (it matches company names too). Letter forms are folded.
 */
export function matchHedgeUnderlyings(
  rows: readonly OptionUnderlyingsRow[],
  typed: string,
  searchFound: readonly string[] = [],
): OptionUnderlyingsRow[] {
  const wanted = normalizeOptionSymbol(typed);
  if (wanted.length === 0) return rows.slice(0, SEARCH_LIMIT);
  const found = new Set(searchFound.map(normalizeOptionSymbol));
  const starts: OptionUnderlyingsRow[] = [];
  const contains: OptionUnderlyingsRow[] = [];
  const named: OptionUnderlyingsRow[] = [];
  for (const row of rows) {
    const symbol = normalizeOptionSymbol(row.symbol);
    if (symbol.startsWith(wanted)) starts.push(row);
    else if (symbol.includes(wanted)) contains.push(row);
    else if (found.has(symbol)) named.push(row);
  }
  return [...starts, ...contains, ...named].slice(0, SEARCH_LIMIT);
}

export type HedgeHoldingResult =
  | { kind: "empty" }
  | { kind: "invalid"; message: string }
  | { kind: "ok"; shares: number; estimated: boolean };

/** What the holding fields amount to: a share count to send, or why there is none. */
export function readHolding(
  mode: HedgeHoldingMode,
  text: string,
  unit: HedgeAmountUnit,
  lastPriceRial: number | null | undefined,
): HedgeHoldingResult {
  if (text.trim().length === 0) return { kind: "empty" };
  const value = parseFormNumber(text);
  if (value === null) return { kind: "invalid", message: HEDGE_FORM.invalidNumber };
  if (mode === "shares") {
    const shares = Math.floor(value);
    if (shares < 1) return { kind: "invalid", message: HEDGE_FORM.invalidNumber };
    if (shares > HEDGE_FORM_MAX_SHARES) return { kind: "invalid", message: HEDGE_FORM.tooLarge };
    return { kind: "ok", shares, estimated: false };
  }
  const shares = estimateShares(value, unit, lastPriceRial);
  if (shares === null) return { kind: "invalid", message: HEDGE_FORM.noPrice };
  if (shares < 1) return { kind: "invalid", message: HEDGE_FORM.belowOneShare };
  if (shares > HEDGE_FORM_MAX_SHARES) return { kind: "invalid", message: HEDGE_FORM.tooLarge };
  return { kind: "ok", shares, estimated: true };
}
