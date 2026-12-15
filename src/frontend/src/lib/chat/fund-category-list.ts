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
  /** Feature 209: rial, latest Codal monthly report; absent on schema 1 cards. */
  totalAssets?: number | null;
  totalAssetsPeriodEndJalali?: string | null;
  /** Feature 209 assets view: counted in the sum. */
  inSum?: boolean;
  /** Feature 209 assets view: 0.098 is 9.8%. */
  shareOfSum?: number | null;
}

/** Feature 209: the sum of the category's latest Codal total assets. */
export interface FundCategoryAssetsSummary {
  /** Rial. */
  totalAssets: number;
  includedCount: number;
  fundCount: number;
  newestPeriodEndJalali: string;
  oldestIncludedPeriodEndJalali: string;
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
  /** Feature 209: «list» (schema 1 cards have none) or «assets». */
  view?: "list" | "assets";
  assets?: FundCategoryAssetsSummary | null;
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
  typeof value.hasPortfolio === "boolean" &&
  (value.totalAssets === undefined || isNullableNumber(value.totalAssets)) &&
  (value.totalAssetsPeriodEndJalali === undefined ||
    isNullableString(value.totalAssetsPeriodEndJalali)) &&
  (value.inSum === undefined || typeof value.inSum === "boolean") &&
  (value.shareOfSum === undefined || isNullableNumber(value.shareOfSum));

const isAssets = (value: unknown): value is FundCategoryAssetsSummary =>
  isRecord(value) &&
  isNumber(value.totalAssets) &&
  isNumber(value.includedCount) &&
  isNumber(value.fundCount) &&
  isString(value.newestPeriodEndJalali) &&
  isString(value.oldestIncludedPeriodEndJalali);

const isCount = (value: unknown): value is FundCategoryCount =>
  isRecord(value) && isString(value.code) && isString(value.label) && isNumber(value.count);

/** A same-page or same-site link only: the guide address the card links to. */
const isGuideUrl = (value: unknown): value is string =>
  isString(value) && value.startsWith("/funds-guide");

/**
 * The card as the API sends it (schema version 1, or 2 since Feature 209 with the view and the assets sum), or null for
 * any other shape or an empty list. An assets view without its sum is not a card.
 */
export function parseFundCategoryListCard(value: unknown): FundCategoryListCard | null {
  if (
    !isRecord(value) ||
    (value.schemaVersion !== 1 && value.schemaVersion !== 2) ||
    (value.view !== undefined && value.view !== "list" && value.view !== "assets") ||
    (value.view === "assets" && !isAssets(value.assets)) ||
    (value.assets !== undefined && value.assets !== null && !isAssets(value.assets)) ||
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

/** Feature 209: the card shows the sum of total assets. */
export function isAssetsView(card: FundCategoryListCard): boolean {
  return card.view === "assets" && !!card.assets;
}

/** 0.098 → «۹٫۸٪», 0.8 → «۸۰٪»; null → «—». */
export function fundShareText(share: number | null | undefined): string {
  if (share === null || share === undefined) return "—";
  return `${toPersianNumerals((share * 100).toFixed(1).replace(/\.0$/, ""))}٪`;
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
