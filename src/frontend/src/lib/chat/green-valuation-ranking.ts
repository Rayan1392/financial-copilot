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
 * computes every discount (fractions: 0.382 is 38.2% below). Change «paged-paid-list»: the card holds one page (≤ 5
 * rows) with ranks in the whole list; the next page and another order are new chat questions that the server words and
 * prices, so nothing is re-sorted here. This module validates the payload and words it. An unknown shape gives null, and the chat then shows the text answer.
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

export interface GreenRankingOrderChoice {
  order: GreenRankingOrder;
  label: string;
  question: string;
}

export interface GreenValuationRankingCard {
  schemaVersion: number;
  order: GreenRankingOrder;
  offset: number;
  valuedAtUtc: string;
  valuedOnJalali: string;
  gaugesFetchedAtUtc: string | null;
  greenShares: number;
  coverage: GreenValueCoverage;
  rows: GreenValuationRankingRow[];
  nextQuestion: string | null;
  orderChoices: GreenRankingOrderChoice[];
  creditsPerPage: number;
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

const isChoice = (value: unknown): value is GreenRankingOrderChoice =>
  isRecord(value) && isOrder(value.order) && isString(value.label) && isString(value.question);

/** The card as the API sends it (schema version 2), or null for any other shape or an empty page. */
export function parseGreenValuationRankingCard(value: unknown): GreenValuationRankingCard | null {
  if (
    !isRecord(value) ||
    value.schemaVersion !== 2 ||
    !isOrder(value.order) ||
    !isNumber(value.offset) ||
    !isString(value.valuedAtUtc) ||
    !isString(value.valuedOnJalali) ||
    !isNullableString(value.gaugesFetchedAtUtc) ||
    !isNumber(value.greenShares) ||
    !isGreenValueCoverage(value.coverage) ||
    !Array.isArray(value.rows) ||
    value.rows.length === 0 ||
    !value.rows.every(isRow) ||
    !isNullableString(value.nextQuestion) ||
    !Array.isArray(value.orderChoices) ||
    !value.orderChoices.every(isChoice) ||
    !isNumber(value.creditsPerPage)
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

/** The order chips' short labels. */
export const ORDER_LABELS: Record<GreenRankingOrder, string> = {
  average: "میانگین فاصله",
  weakest: "کمترین فاصله",
  pe: "P/E",
  ps: "P/S",
  equilibrium: "قیمت تعادلی",
};

/** The sort line's labels (the same wording as the text answer). */
export const ORDER_SORT_LINES: Record<GreenRankingOrder, string> = {
  average: "میانگین فاصله از میانگین تاریخی",
  weakest: "کمترین فاصله از سه عقربه",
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

/** «ردیف ۶ تا ۱۰ از ۲۳». */
export function pageLine(card: GreenValuationRankingCard): string {
  const first = card.offset + 1;
  const last = card.offset + card.rows.length;
  return `ردیف ${toPersianNumerals(first)} تا ${toPersianNumerals(last)} از ${toPersianNumerals(card.greenShares)}`;
}

/** The next button: «۵ سهم بعدی (۳ اعتبار)» (OQ-424). */
export function nextButtonLabel(card: GreenValuationRankingCard): string {
  return `۵ سهم بعدی (${toPersianNumerals(card.creditsPerPage)} اعتبار)`;
}

/**
 * A gauge ratio on the ranking card: two decimals under 10 (P/S 1.12 against 1.15 must not both read «۱٫۱»), one under
 * 100, none above.
 */
export function gaugeRatioText(value: number): string {
  const abs = Math.abs(value);
  return formatNumber(value, { maximumFractionDigits: abs >= 100 ? 0 : abs >= 10 ? 1 : 2 });
}

export type GaugeKey = "pe" | "ps" | "equilibrium";

/** The gauge with the smallest discount (the one «کمترین فاصله» sorts by); P/E first on a tie. */
export function weakestGauge(row: GreenValuationRankingRow): GaugeKey {
  const candidates: [GaugeKey, number][] = [
    ["pe", row.peDiscount],
    ["ps", row.psDiscount],
    ["equilibrium", row.equilibriumDiscount],
  ];
  return candidates.reduce((low, next) => (next[1] < low[1] ? next : low))[0];
}
