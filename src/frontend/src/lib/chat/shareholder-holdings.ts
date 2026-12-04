import type { MajorShareholdersDay } from "@/lib/chat/major-shareholders";

/*
 * Change 182 «holder-holdings»: which shares a holder, named in full or in part, is a major shareholder of. The server
 * matches the typed name against the newest TSETMC list of every share and computes the values (Toman); this module
 * validates the payload and words it. An unknown shape gives null, and the chat then shows the text answer.
 */

export interface ShareholderHoldingRow {
  symbol: string;
  companyName: string;
  percent: number;
  shares: number;
  valueToman: number | null;
  /** Null when the row's list is of the holder's date; else its own list date. */
  listDate: MajorShareholdersDay | null;
}

export interface ShareholderHoldingsHolder {
  key: string;
  name: string;
  asOf: MajorShareholdersDay;
  shareCount: number;
  totalValueToman: number | null;
  rowsWithoutValue: number;
  rows: ShareholderHoldingRow[];
}

export interface ShareholderHoldingsCard {
  schemaVersion: number;
  query: string;
  holders: ShareholderHoldingsHolder[];
  moreHolders: number;
}

export const SHAREHOLDER_HOLDINGS_SOURCE_LINE =
  "منبع: TSETMC، آخرین فهرست سهامداران بالای ۱٪ هر سهم. مالکیت زیر ۱٪ در این فهرست‌ها نیست.";
export const SHAREHOLDER_HOLDINGS_NAME_NOTE =
  "سهامدار با نامش پیدا شده است؛ نام مشابه ممکن است سهامدار دیگری باشد.";
export const SHAREHOLDER_HOLDINGS_VALUE_NOTE =
  "ارزش تقریبی = تعداد سهم × آخرین قیمت پایانی؛ توصیهٔ خرید یا فروش نیست.";

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || isNumber(value);
const isString = (value: unknown): value is string => typeof value === "string";
const isDay = (value: unknown): value is MajorShareholdersDay =>
  isRecord(value) &&
  isString(value.date) &&
  isString(value.jalali) &&
  typeof value.afterSession === "boolean";

const isRow = (value: unknown): value is ShareholderHoldingRow =>
  isRecord(value) &&
  isString(value.symbol) &&
  isString(value.companyName) &&
  isNumber(value.percent) &&
  isNumber(value.shares) &&
  isNullableNumber(value.valueToman) &&
  (value.listDate === null || value.listDate === undefined || isDay(value.listDate));

const isHolder = (value: unknown): value is ShareholderHoldingsHolder =>
  isRecord(value) &&
  isString(value.key) &&
  isString(value.name) &&
  isDay(value.asOf) &&
  isNumber(value.shareCount) &&
  isNullableNumber(value.totalValueToman) &&
  isNumber(value.rowsWithoutValue) &&
  Array.isArray(value.rows) &&
  value.rows.every(isRow);

/** The card as the API sends it (schema version 1), or null for any other shape or an empty card. */
export function parseShareholderHoldingsCard(value: unknown): ShareholderHoldingsCard | null {
  if (
    !isRecord(value) ||
    value.schemaVersion !== 1 ||
    !isString(value.query) ||
    !isNumber(value.moreHolders)
  )
    return null;
  if (!Array.isArray(value.holders) || value.holders.length === 0 || !value.holders.every(isHolder))
    return null;
  const holders = (value.holders as ShareholderHoldingsHolder[]).map((holder) => ({
    ...holder,
    rows: holder.rows.map((row) => ({ ...row, listDate: row.listDate ?? null })),
  }));
  return { schemaVersion: 1, query: value.query, holders, moreHolders: value.moreHolders };
}

const number = (value: number, maximumFractionDigits: number) =>
  value.toLocaleString("fa-IR", { maximumFractionDigits });

/** Toman as «۱٫۳ همت» (thousand billion), «۸۵۰ میلیارد تومان» or «۱۲ میلیون تومان». */
export function holdingValue(value: number | null | undefined): string | null {
  if (value == null) return null;
  const size = Math.abs(value);
  if (size >= 1_000_000_000_000) return `${number(size / 1_000_000_000_000, 1)} همت`;
  if (size >= 1_000_000_000) return `${number(size / 1_000_000_000, 0)} میلیارد تومان`;
  return `${number(size / 1_000_000, 0)} میلیون تومان`;
}

/** The question a row asks: the share's own major shareholders (Feature 182). */
export const shareholdersQuestion = (symbol: string) => `سهامداران عمده ${symbol}`;
