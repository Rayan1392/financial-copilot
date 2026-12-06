import { formatNumber, toPersianNumerals } from "@/lib/format/persian";
import { persianCount } from "@/lib/format/fund-portfolio";

/*
 * Feature 187: the funds of one category («فهرست صندوق‌های درآمد ثابت»), sorted by market value. The server reads the
 * stored categories and today's prices; this module validates the payload and words it. An unknown shape gives null,
 * and the chat then shows the text answer. No advice wording.
 */

export interface FundCategoryListRow {
  symbol: string | null;
  name: string;
  /** Rial. */
  lastPrice: number | null;
  /** Percent: 1.4 is 1.4%. */
  changePercent: number | null;
  /** Rial: last price × units. */
  marketValue: number | null;
  hasPortfolio: boolean;
}

export interface FundCategoryCount {
  code: string;
  label: string;
  count: number;
}

export interface FundCategoryListCard {
  schemaVersion: number;
  categoryCode: string;
  categoryLabel: string;
  familyCode: string;
  total: number;
  rows: FundCategoryListRow[];
  relatedCategories: FundCategoryCount[];
  pricesAsOfJalali: string | null;
  pageSize: number;
  guideUrl: string;
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || isNumber(value);
const isString = (value: unknown): value is string => typeof value === "string";
const isNullableString = (value: unknown): value is string | null =>
  value === null || isString(value);

const isRow = (value: unknown): value is FundCategoryListRow =>
  isRecord(value) &&
  isNullableString(value.symbol) &&
  isString(value.name) &&
  isNullableNumber(value.lastPrice) &&
  isNullableNumber(value.changePercent) &&
  isNullableNumber(value.marketValue) &&
  typeof value.hasPortfolio === "boolean";

const isCount = (value: unknown): value is FundCategoryCount =>
  isRecord(value) && isString(value.code) && isString(value.label) && isNumber(value.count);

/** A same-page or same-site link only: the guide address the card links to. */
const isGuideUrl = (value: unknown): value is string =>
  isString(value) && value.startsWith("/funds-guide");

/** The card as the API sends it (schema version 1), or null for any other shape or an empty list. */
export function parseFundCategoryListCard(value: unknown): FundCategoryListCard | null {
  if (
    !isRecord(value) ||
    value.schemaVersion !== 1 ||
    !isString(value.categoryCode) ||
    !isString(value.categoryLabel) ||
    !isString(value.familyCode) ||
    !isNumber(value.total) ||
    !Array.isArray(value.rows) ||
    value.rows.length === 0 ||
    !value.rows.every(isRow) ||
    !Array.isArray(value.relatedCategories) ||
    !value.relatedCategories.every(isCount) ||
    !isNullableString(value.pricesAsOfJalali) ||
    !isNumber(value.pageSize) ||
    value.pageSize <= 0 ||
    !isGuideUrl(value.guideUrl)
  )
    return null;
  return value as unknown as FundCategoryListCard;
}

/** «فهرست صندوق‌های درآمد ثابت». */
export function fundCategoryQuestion(label: string): string {
  return `فهرست صندوق‌های ${label}`;
}

/** Rial price → «۱۲٬۳۴۵ ریال»; null → «—». */
export function fundUnitPrice(rial: number | null): string {
  return rial === null ? "—" : `${formatNumber(rial, { maximumFractionDigits: 0 })} ریال`;
}

/** 1.4 → «+۱٫۴٪», −0.25 → «−۰٫۲۵٪», null → «—». */
export function fundChangeText(percent: number | null): string {
  if (percent === null) return "—";
  const sign = percent > 0 ? "+" : percent < 0 ? "−" : "";
  const digits = Math.abs(percent) >= 10 ? 1 : 2;
  return `${sign}${toPersianNumerals(Math.abs(percent).toFixed(digits))}٪`;
}

/** «۲۴ صندوق». */
export function fundCountText(count: number): string {
  return `${persianCount(count)} صندوق`;
}

/** The same line as `FundCategoryListTextComposer.NoAdviceLine` on the server. */
export const FUND_CATEGORY_NO_ADVICE = "این فهرست توصیهٔ خرید یا فروش نیست.";
