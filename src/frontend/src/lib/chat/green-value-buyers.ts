import { toPersianNumerals } from "@/lib/format/persian";
import { formatNumber } from "@/lib/format/persian";
import { jalaliDayText } from "@/lib/chat/major-shareholders";
import { billionToman } from "@/lib/format/fund-portfolio";

/*
 * Feature 184: funds that bought, in the latest report month, the shares whose P/E, P/S and equilibrium gauges are all
 * green today («سه‌سبز»). The server screens the stored gauges and prices and computes every figure (amounts in rial,
 * weights as fractions of total assets); this module validates the payload and words it. An unknown shape gives null,
 * and the chat then shows the text answer.
 */

export interface GreenValueGauges {
  pe: number;
  peMean: number;
  ps: number;
  psMean: number;
  price: number;
  equilibriumMedian: number;
}

export type GreenValueBuyerKind = "funds" | "major_holders";
/** Major holders only: entered the list (no value: the holding below 1% is not published) or raised the holding. */
export type GreenValueHolderChange = "entered" | "increased";

export interface GreenValueShareBuyer {
  key: string;
  name: string;
  symbol: string | null;
  /** Rial; null for a holder whose change has no value (an entry, or a capital increase). */
  netAmount: number | null;
  /** Funds: month-end weight of total assets. Holders: their percent now. Both as fractions. */
  endingWeight: number | null;
  change: GreenValueHolderChange | null;
  /** Holders: change of the percent in percentage points; null for an entry. */
  percentDelta: number | null;
}

export interface GreenValueShareRow {
  symbol: string;
  companyName: string;
  isin: string;
  gauges: GreenValueGauges;
  buyerCount: number;
  netAmount: number;
  buyers: GreenValueShareBuyer[];
}

export interface GreenValueBuyerShare {
  symbol: string;
  netAmount: number | null;
  endingWeight: number | null;
  change: GreenValueHolderChange | null;
  percentDelta: number | null;
}

export interface GreenValueBuyerRow {
  key: string;
  name: string;
  symbol: string | null;
  shareCount: number;
  netAmount: number;
  shares: GreenValueBuyerShare[];
}

export interface GreenValueCoverage {
  tickersRead: number;
  unmatched: number;
  missingGauge: number;
  noPrice: number;
  notGreen: number;
  green: number;
}

export interface GreenValueBuyersCard {
  schemaVersion: number;
  buyerKind: GreenValueBuyerKind;
  periodEndDate: string | null;
  periodEndJalali: string | null;
  valuedAtUtc: string;
  valuedOnJalali: string;
  tiles: { greenShares: number; greenSharesBought: number; buyers: number; netAmount: number };
  coverage: GreenValueCoverage;
  buyersInPeriod: number;
  unresolvedNotCounted: number;
  shares: GreenValueShareRow[];
  moreShares: number;
  buyers: GreenValueBuyerRow[];
  moreBuyers: number;
  /** Major holders: the window code (latest, d7, d30, d90); null for funds. */
  window: string | null;
  /** Major holders: green shares with fewer than two stored lists. */
  sharesWithoutLists: number;
  /** Major holders: green shares tracked for less than the window. */
  partialShares: number;
}

export type GreenValueView = "shares" | "buyers";

export const GREEN_VALUE_DEFINITION =
  "سه‌سبز: امروز P/E و P/S زیر میانگین تاریخی خود و قیمت زیر میانهٔ بازهٔ قیمت تعادلی است.";
export const GREEN_VALUE_TIMING_NOTE =
  "ارزش‌گذاری مربوط به امروز است و خرید و فروش مربوط به گزارش ماهانهٔ صندوق‌ها؛ صندوق‌ها لزوماً به این دلیل نخریده‌اند.";
export const GREEN_VALUE_HOLDER_TIMING_NOTE =
  "ارزش‌گذاری مربوط به امروز است و تغییر سهامداران مربوط به بازهٔ گفته‌شده؛ سهامداران لزوماً به این دلیل نخریده‌اند.";
export const GREEN_VALUE_NOT_ADVICE = "این فهرست توصیهٔ خرید یا فروش نیست.";

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || value === undefined || isNumber(value);
const isString = (value: unknown): value is string => typeof value === "string";
const isNullableString = (value: unknown): value is string | null =>
  value === null || value === undefined || isString(value);

/** Shared with Feature 190's ranking card. */
export const isGreenValueGauges = (value: unknown): value is GreenValueGauges =>
  isRecord(value) &&
  isNumber(value.pe) &&
  isNumber(value.peMean) &&
  isNumber(value.ps) &&
  isNumber(value.psMean) &&
  isNumber(value.price) &&
  isNumber(value.equilibriumMedian);

const isChange = (value: unknown) =>
  value === null || value === undefined || value === "entered" || value === "increased";

const isShareBuyer = (value: unknown): value is GreenValueShareBuyer =>
  isRecord(value) &&
  isString(value.key) &&
  isString(value.name) &&
  isNullableString(value.symbol) &&
  isNullableNumber(value.netAmount) &&
  isNullableNumber(value.endingWeight) &&
  isChange(value.change) &&
  isNullableNumber(value.percentDelta);

const isShareRow = (value: unknown): value is GreenValueShareRow =>
  isRecord(value) &&
  isString(value.symbol) &&
  isString(value.companyName) &&
  isString(value.isin) &&
  isGreenValueGauges(value.gauges) &&
  isNumber(value.buyerCount) &&
  isNumber(value.netAmount) &&
  Array.isArray(value.buyers) &&
  value.buyers.every(isShareBuyer);

const isBuyerShare = (value: unknown): value is GreenValueBuyerShare =>
  isRecord(value) &&
  isString(value.symbol) &&
  isNullableNumber(value.netAmount) &&
  isNullableNumber(value.endingWeight) &&
  isChange(value.change) &&
  isNullableNumber(value.percentDelta);

const isBuyerRow = (value: unknown): value is GreenValueBuyerRow =>
  isRecord(value) &&
  isString(value.key) &&
  isString(value.name) &&
  isNullableString(value.symbol) &&
  isNumber(value.shareCount) &&
  isNumber(value.netAmount) &&
  Array.isArray(value.shares) &&
  value.shares.every(isBuyerShare);

/** Shared with Feature 190's ranking card. */
export const isGreenValueCoverage = (value: unknown): value is GreenValueCoverage =>
  isRecord(value) &&
  ["tickersRead", "unmatched", "missingGauge", "noPrice", "notGreen", "green"].every((key) =>
    isNumber(value[key]),
  );

/** The card as the API sends it (schema version 1), or null for any other shape or an empty card. */
export function parseGreenValueBuyersCard(value: unknown): GreenValueBuyersCard | null {
  if (
    !isRecord(value) ||
    value.schemaVersion !== 1 ||
    (value.buyerKind !== "funds" && value.buyerKind !== "major_holders")
  )
    return null;
  const tiles = value.tiles;
  if (
    !isNullableString(value.periodEndDate) ||
    !isNullableString(value.periodEndJalali) ||
    !isString(value.valuedAtUtc) ||
    !isString(value.valuedOnJalali) ||
    !isRecord(tiles) ||
    !isNumber(tiles.greenShares) ||
    !isNumber(tiles.greenSharesBought) ||
    !isNumber(tiles.buyers) ||
    !isNumber(tiles.netAmount) ||
    !isGreenValueCoverage(value.coverage) ||
    !isNumber(value.buyersInPeriod) ||
    !isNumber(value.unresolvedNotCounted) ||
    !isNumber(value.moreShares) ||
    !isNumber(value.moreBuyers) ||
    !Array.isArray(value.shares) ||
    value.shares.length === 0 ||
    !value.shares.every(isShareRow) ||
    !Array.isArray(value.buyers) ||
    !value.buyers.every(isBuyerRow) ||
    !isNullableString(value.window) ||
    !isNullableNumber(value.sharesWithoutLists) ||
    !isNullableNumber(value.partialShares)
  )
    return null;
  const shares = (value.shares as GreenValueShareRow[]).map((row) => ({
    ...row,
    buyers: row.buyers.map((buyer) => ({
      ...buyer,
      symbol: buyer.symbol ?? null,
      netAmount: buyer.netAmount ?? null,
      endingWeight: buyer.endingWeight ?? null,
      change: buyer.change ?? null,
      percentDelta: buyer.percentDelta ?? null,
    })),
  }));
  const buyers = (value.buyers as GreenValueBuyerRow[]).map((row) => ({
    ...row,
    symbol: row.symbol ?? null,
    shares: row.shares.map((share) => ({
      ...share,
      netAmount: share.netAmount ?? null,
      endingWeight: share.endingWeight ?? null,
      change: share.change ?? null,
      percentDelta: share.percentDelta ?? null,
    })),
  }));
  return {
    schemaVersion: 1,
    buyerKind: value.buyerKind as GreenValueBuyerKind,
    periodEndDate: (value.periodEndDate as string | null | undefined) ?? null,
    periodEndJalali: (value.periodEndJalali as string | null | undefined) ?? null,
    valuedAtUtc: value.valuedAtUtc as string,
    valuedOnJalali: value.valuedOnJalali as string,
    tiles: {
      greenShares: tiles.greenShares as number,
      greenSharesBought: tiles.greenSharesBought as number,
      buyers: tiles.buyers as number,
      netAmount: tiles.netAmount as number,
    },
    coverage: value.coverage as GreenValueCoverage,
    buyersInPeriod: value.buyersInPeriod as number,
    unresolvedNotCounted: value.unresolvedNotCounted as number,
    shares,
    moreShares: value.moreShares as number,
    buyers,
    moreBuyers: value.moreBuyers as number,
    window: (value.window as string | null | undefined) ?? null,
    sharesWithoutLists: (value.sharesWithoutLists as number | null | undefined) ?? 0,
    partialShares: (value.partialShares as number | null | undefined) ?? 0,
  };
}

/** A ratio such as 10.44 → «۱۰٫۴». */
export const ratioText = (value: number) =>
  formatNumber(value, { maximumFractionDigits: Math.abs(value) >= 100 ? 0 : 1 });

/** A price in rial → «۱٬۶۴۷». */
export const priceText = (value: number) => formatNumber(value, { maximumFractionDigits: 0 });

/** «۱۴ آذر ۱۴۰۵». */
export const valuedOnText = (card: GreenValueBuyersCard) => jalaliDayText(card.valuedOnJalali);

/** «۱۲ سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.» or null. */
export function coverageLine(coverage: GreenValueCoverage): string | null {
  const left = coverage.missingGauge + coverage.noPrice;
  return left > 0
    ? `${toPersianNumerals(left)} سهم به‌دلیل نداشتن یکی از سه عقربه یا قیمت روز بررسی نشد.`
    : null;
}

/** A buy value in billion toman; a positive value that would round to «۰» reads «کمتر از ۰٫۱». */
export function buyAmountText(rial: number): string {
  return rial > 0 && rial < 500_000_000 ? "کمتر از ۰٫۱" : billionToman(rial);
}

/** The question a share row asks: that share's valuation gauges. */
export const gaugesQuestion = (symbol: string) => `گیج‌های ارزش‌گذاری ${symbol}`;

/** «آخرین تغییر فهرست», «۷ روز گذشته», «۳۰ روز گذشته», «۹۰ روز گذشته». */
export function windowLabel(window: string | null): string {
  switch (window) {
    case "latest":
      return "آخرین تغییر فهرست";
    case "d7":
      return "۷ روز گذشته";
    case "d90":
      return "۹۰ روز گذشته";
    default:
      return "۳۰ روز گذشته";
  }
}

/** What a holder did: «ورود به فهرست (۳٪)» or «+۱٫۲ واحد درصد». */
export function holderChangeText(
  change: GreenValueHolderChange | null,
  percentDelta: number | null,
): string {
  if (change === "entered") return "ورود به فهرست";
  if (percentDelta === null) return "افزایش";
  return `+${formatNumber(percentDelta, { maximumFractionDigits: 2 })} واحد درصد`;
}

export const HOLDER_ENTRY_NOTE =
  "ورود به فهرست یعنی رسیدن به یک درصد یا بیشتر؛ مقدار پیش از آن منتشر نمی‌شود و ارزشش حساب نشد.";

/** The question a holder's share asks: that share's major shareholders (Feature 182). */
export const majorShareholdersQuestion = (symbol: string) => `سهامداران عمده ${symbol}`;

/** The question a fund row asks: the fund's full portfolio card (Feature 179). */
export const fundPortfolioQuestion = (symbol: string) => `پرتفوی صندوق ${symbol}`;
