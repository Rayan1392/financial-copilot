import { formatNumber, toPersianNumerals } from "@/lib/format/persian";
import {
  coverageLine,
  isGreenValueCoverage,
  isGreenValueGauges,
  type GreenValueCoverage,
  type GreenValueGauges,
} from "@/lib/chat/green-value-buyers";

/*
 * Feature 190: today's all-green shares («سه‌سبز») ordered by how far each gauge sits below its middle. The server
 * computes every discount (fractions: 0.382 is 38.2% below); this module validates the payload, re-sorts it on the
 * client (no request, no credit) and words it. An unknown shape gives null, and the chat then shows the text answer.
 * Neutral wording only: the list is «sorted by», never «best» (OQ-193).
 */

export type GreenRankingOrder = "average" | "weakest" | "pe" | "ps" | "equilibrium";

export const GREEN_RANKING_ORDERS: readonly GreenRankingOrder[] = [
  "average",
  "weakest",
  "pe",
  "ps",
  "equilibrium",
];

export interface GreenValuationRankingRow {
  rank: number;
  symbol: string;
  companyName: string;
  isin: string;
  gauges: GreenValueGauges;
  priceDate: string | null;
  peDiscount: number;
  psDiscount: number;
  equilibriumDiscount: number;
  averageDiscount: number;
  weakestDiscount: number;
}

export interface GreenValuationRankingCard {
  schemaVersion: number;
  order: GreenRankingOrder;
  count: number;
  valuedAtUtc: string;
  valuedOnJalali: string;
  gaugesFetchedAtUtc: string | null;
  greenShares: number;
  coverage: GreenValueCoverage;
  rows: GreenValuationRankingRow[];
  moreRows: number;
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isString = (value: unknown): value is string => typeof value === "string";
const isNullableString = (value: unknown): value is string | null =>
  value === null || value === undefined || isString(value);
const isOrder = (value: unknown): value is GreenRankingOrder =>
  isString(value) && (GREEN_RANKING_ORDERS as readonly string[]).includes(value);

const isRow = (value: unknown): value is GreenValuationRankingRow =>
  isRecord(value) &&
  isNumber(value.rank) &&
  isString(value.symbol) &&
  isString(value.companyName) &&
  isString(value.isin) &&
  isGreenValueGauges(value.gauges) &&
  isNullableString(value.priceDate) &&
  isNumber(value.peDiscount) &&
  isNumber(value.psDiscount) &&
  isNumber(value.equilibriumDiscount) &&
  isNumber(value.averageDiscount) &&
  isNumber(value.weakestDiscount);

/** The card as the API sends it (schema version 1), or null for any other shape or an empty list. */
export function parseGreenValuationRankingCard(value: unknown): GreenValuationRankingCard | null {
  if (
    !isRecord(value) ||
    value.schemaVersion !== 1 ||
    !isOrder(value.order) ||
    !isNumber(value.count) ||
    !isString(value.valuedAtUtc) ||
    !isString(value.valuedOnJalali) ||
    !isNullableString(value.gaugesFetchedAtUtc) ||
    !isNumber(value.greenShares) ||
    !isGreenValueCoverage(value.coverage) ||
    !Array.isArray(value.rows) ||
    value.rows.length === 0 ||
    !value.rows.every(isRow) ||
    !isNumber(value.moreRows)
  )
    return null;
  return value as unknown as GreenValuationRankingCard;
}

/** The discount an order sorts by. */
export function discountOf(row: GreenValuationRankingRow, order: GreenRankingOrder): number {
  switch (order) {
    case "weakest":
      return row.weakestDiscount;
    case "pe":
      return row.peDiscount;
    case "ps":
      return row.psDiscount;
    case "equilibrium":
      return row.equilibriumDiscount;
    default:
      return row.averageDiscount;
  }
}

/** The server's rule: biggest discount first, ties by symbol (code-point order, as the server's ordinal compare). */
export function sortRows(
  rows: readonly GreenValuationRankingRow[],
  order: GreenRankingOrder,
): GreenValuationRankingRow[] {
  return [...rows].sort((left, right) => {
    const byDiscount = discountOf(right, order) - discountOf(left, order);
    if (byDiscount !== 0) return byDiscount;
    return left.symbol < right.symbol ? -1 : left.symbol > right.symbol ? 1 : 0;
  });
}

/** The selector's short labels. */
export const ORDER_LABELS: Record<GreenRankingOrder, string> = {
  average: "میانگین فاصله",
  weakest: "ضعیف‌ترین عقربه",
  pe: "P/E",
  ps: "P/S",
  equilibrium: "قیمت تعادلی",
};

/** The sort line's labels (the same wording as the text answer). */
export const ORDER_SORT_LINES: Record<GreenRankingOrder, string> = {
  average: "میانگین فاصله از میانگین تاریخی",
  weakest: "ضعیف‌ترین عقربه",
  pe: "فاصلهٔ P/E از میانگین",
  ps: "فاصلهٔ P/S از میانگین",
  equilibrium: "فاصله از قیمت تعادلی",
};

export const GREEN_RANKING_TITLE = "سهام سه‌سبز امروز";

/** 0.382 → «۳۸٫۲٪». */
export function discountText(fraction: number): string {
  return `${formatNumber(Math.round(fraction * 1000) / 10, {
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  })}٪`;
}

export { coverageLine };

/** «و ۱۲ سهم سه‌سبز دیگر» or null. */
export function moreRowsLine(count: number): string | null {
  return count > 0 ? `و ${toPersianNumerals(count)} سهم سه‌سبز دیگر` : null;
}
