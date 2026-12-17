import { toPersianNumerals } from "@/lib/format/persian";
import { jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import type { FundHoldingChange } from "@/lib/chat/fund-portfolio";

/*
 * Feature 180: which funds hold, entered, left, bought or sold one share. The server computes every list from the
 * stored monthly fund reports (amounts in rial, weights as fractions of total assets); this module validates the
 * payload and words it. An unknown shape gives null, and the chat then shows the text answer.
 */

export type FundHoldersMeasure =
  | "holders"
  | "top_holders"
  | "entries"
  | "exits"
  | "buyers"
  | "sellers"
  | "overview";

export type FundHoldersListId = "holders" | "entries" | "exits" | "buyers" | "sellers";

export interface FundHoldersMonth {
  periodEndDate: string;
  periodEndJalali: string | null;
  /** BUG-169: fewer than half of the largest month's funds filed it. Absent in cards stored before the fix. */
  isPartial?: boolean;
}

/** BUG-169: a month and the funds whose newest report in the window is that month. */
export interface FundHoldersBasisMonth extends FundHoldersMonth {
  funds: number;
}

export interface FundHoldersFundMonth extends FundHoldersMonth {
  beginningQuantity: number;
  endingQuantity: number;
  endingWeight: number | null;
  endingValue: number | null;
  purchaseAmount: number;
  saleAmount: number;
  change: FundHoldingChange;
}

export interface FundHoldersFund {
  fundId: string;
  fundName: string;
  symbol: string | null;
  officialName: string | null;
  latestPeriodEnd: string;
  latestPeriodEndJalali: string | null;
  filedLatestMonth: boolean;
  endingQuantity: number;
  endingWeight: number | null;
  endingValue: number | null;
  latestChange: FundHoldingChange;
  eventPeriodEnd: string | null;
  eventPeriodEndJalali: string | null;
  eventWeight: number | null;
  purchaseAmount: number;
  saleAmount: number;
  history: FundHoldersFundMonth[];
}

export interface FundHoldersMonthCount extends FundHoldersMonth {
  funds: number;
  holders: number;
  netPurchase: number;
}

export interface FundHoldersCard {
  symbol: string;
  companyName: string;
  measure: FundHoldersMeasure;
  order: "weight" | "value" | "quantity";
  /** Oldest first. */
  months: FundHoldersMonth[];
  requestedMonths: number | null;
  capped: boolean;
  fundsOnFile: number;
  fundsInLatestMonth: number;
  unresolvedNotCounted: number;
  tiles: {
    holdersNow: number;
    holdersAtStart: number;
    entries: number;
    exits: number;
    netPurchase: number;
  };
  perMonth: FundHoldersMonthCount[];
  counts: Record<FundHoldersListId, number>;
  holders: FundHoldersFund[];
  entries: FundHoldersFund[];
  exits: FundHoldersFund[];
  buyers: FundHoldersFund[];
  sellers: FundHoldersFund[];
  /** BUG-169; absent in cards stored before the fix. Oldest first. */
  basis?: FundHoldersBasisMonth[] | null;
}

const MEASURES: ReadonlySet<string> = new Set([
  "holders",
  "top_holders",
  "entries",
  "exits",
  "buyers",
  "sellers",
  "overview",
]);
const ORDERS: ReadonlySet<string> = new Set(["weight", "value", "quantity"]);
const CHANGES: ReadonlySet<string> = new Set([
  "NewEntry",
  "FullExit",
  "Increase",
  "Decrease",
  "Unchanged",
  "NotHeld",
]);
export const FUND_HOLDERS_LISTS: readonly FundHoldersListId[] = [
  "holders",
  "entries",
  "exits",
  "buyers",
  "sellers",
];

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || isNumber(value);
const isNullableString = (value: unknown): value is string | null =>
  value === null || typeof value === "string";

const isMonthRecord = (value: unknown): value is Record<string, unknown> =>
  isRecord(value) &&
  typeof value.periodEndDate === "string" &&
  isNullableString(value.periodEndJalali) &&
  (value.isPartial === undefined || typeof value.isPartial === "boolean");

const isBasisMonth = (value: unknown): value is FundHoldersBasisMonth =>
  isMonthRecord(value) && isNumber(value.funds);

const isMonth = (value: unknown): value is FundHoldersMonth => isMonthRecord(value);

const isFundMonth = (value: unknown): value is FundHoldersFundMonth =>
  isMonthRecord(value) &&
  isNumber(value.beginningQuantity) &&
  isNumber(value.endingQuantity) &&
  isNullableNumber(value.endingWeight) &&
  isNullableNumber(value.endingValue) &&
  isNumber(value.purchaseAmount) &&
  isNumber(value.saleAmount) &&
  CHANGES.has(String(value.change));

const isMonthCount = (value: unknown): value is FundHoldersMonthCount =>
  isMonthRecord(value) &&
  isNumber(value.funds) &&
  isNumber(value.holders) &&
  isNumber(value.netPurchase);

const isFund = (value: unknown): value is FundHoldersFund =>
  isRecord(value) &&
  typeof value.fundId === "string" &&
  typeof value.fundName === "string" &&
  isNullableString(value.symbol) &&
  isNullableString(value.officialName) &&
  typeof value.latestPeriodEnd === "string" &&
  isNullableString(value.latestPeriodEndJalali) &&
  typeof value.filedLatestMonth === "boolean" &&
  isNumber(value.endingQuantity) &&
  isNullableNumber(value.endingWeight) &&
  isNullableNumber(value.endingValue) &&
  CHANGES.has(String(value.latestChange)) &&
  isNullableString(value.eventPeriodEnd) &&
  isNullableString(value.eventPeriodEndJalali) &&
  isNullableNumber(value.eventWeight) &&
  isNumber(value.purchaseAmount) &&
  isNumber(value.saleAmount) &&
  Array.isArray(value.history) &&
  value.history.length > 0 &&
  value.history.every(isFundMonth);

/** The validated card, or null for a missing or unknown shape. */
export function parseFundHoldersCard(value: unknown): FundHoldersCard | null {
  if (!isRecord(value)) return null;
  const { tiles, counts, months, perMonth } = value;
  const valid =
    typeof value.symbol === "string" &&
    typeof value.companyName === "string" &&
    MEASURES.has(String(value.measure)) &&
    ORDERS.has(String(value.order)) &&
    Array.isArray(months) &&
    months.length > 0 &&
    months.every(isMonth) &&
    isNullableNumber(value.requestedMonths) &&
    typeof value.capped === "boolean" &&
    isNumber(value.fundsOnFile) &&
    isNumber(value.fundsInLatestMonth) &&
    isNumber(value.unresolvedNotCounted) &&
    isRecord(tiles) &&
    ["holdersNow", "holdersAtStart", "entries", "exits", "netPurchase"].every((key) =>
      isNumber(tiles[key]),
    ) &&
    Array.isArray(perMonth) &&
    perMonth.every(isMonthCount) &&
    isRecord(counts) &&
    FUND_HOLDERS_LISTS.every((key) => isNumber(counts[key])) &&
    FUND_HOLDERS_LISTS.every(
      (key) => Array.isArray(value[key]) && (value[key] as unknown[]).every(isFund),
    ) &&
    (value.basis === undefined ||
      value.basis === null ||
      (Array.isArray(value.basis) && value.basis.every(isBasisMonth)));
  return valid ? (value as unknown as FundHoldersCard) : null;
}

/** The list the question asked about; the overview and both holders measures open the holders. */
export function askedList(measure: FundHoldersMeasure): FundHoldersListId {
  return measure === "entries" ||
    measure === "exits" ||
    measure === "buyers" ||
    measure === "sellers"
    ? measure
    : "holders";
}

/** The asked list first, then the others in their fixed order. */
export function listOrder(measure: FundHoldersMeasure): FundHoldersListId[] {
  const asked = askedList(measure);
  return [asked, ...FUND_HOLDERS_LISTS.filter((list) => list !== asked)];
}

/** The name a fund is shown with: its symbol, else its official name, else the report's name. */
export function holderFundName(
  fund: Pick<FundHoldersFund, "symbol" | "officialName" | "fundName">,
) {
  return fund.symbol || fund.officialName || fund.fundName;
}

/** The question the «پرتفوی کامل این صندوق» button sends (OQ-325). */
export function fundPortfolioQuestion(fund: FundHoldersFund): string {
  return `پرتفوی صندوق ${holderFundName(fund)}`;
}

const COUNT_WORDS = ["", "یک", "دو", "سه", "چهار", "پنج", "شش"];

/** BUG-169: the newest full month of the window (the newest month when none is marked full). */
export function latestFullMonth(card: Pick<FundHoldersCard, "months">): FundHoldersMonth {
  const full = card.months.filter((month) => !month.isPartial);
  const from = full.length > 0 ? full : card.months;
  return from.reduce((latest, month) =>
    month.periodEndDate > latest.periodEndDate ? month : latest,
  );
}

/** BUG-169: the months up to the newest full month, oldest first: what «N ماه اخیر» counts. */
export function fullWindowMonths(card: Pick<FundHoldersCard, "months">): FundHoldersMonth[] {
  const latest = latestFullMonth(card);
  return card.months.filter((month) => month.periodEndDate <= latest.periodEndDate);
}

/** BUG-169: the partial months newer than the newest full month, oldest first. */
export function newerPartialMonths(card: Pick<FundHoldersCard, "months">): FundHoldersMonth[] {
  const latest = latestFullMonth(card);
  return card.months.filter(
    (month) => month.isPartial === true && month.periodEndDate > latest.periodEndDate,
  );
}

const partialLabel = (months: FundHoldersMonth[]) =>
  `گزارش‌های ${months.map((month) => jalaliMonthLabel(month.periodEndJalali)).join(" و ")}`;

/**
 * «آبان ۱۴۰۵» or «سه ماه اخیر (شهریور ۱۴۰۵ تا آبان ۱۴۰۵)»; a newer partial month follows: «آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵».
 * The server's `FundHoldersTextComposer.WindowLabel` words the same window.
 */
export function fundHoldersWindowLabel(card: Pick<FundHoldersCard, "months">): string {
  const months = fullWindowMonths(card);
  const full =
    months.length === 1
      ? jalaliMonthLabel(months[0].periodEndJalali)
      : `${COUNT_WORDS[months.length] ?? toPersianNumerals(months.length)} ماه اخیر (${jalaliMonthLabel(months[0].periodEndJalali)} تا ${jalaliMonthLabel(months[months.length - 1].periodEndJalali)})`;
  const newer = newerPartialMonths(card);
  return newer.length > 0 ? `${full} و ${partialLabel(newer)}` : full;
}

/**
 * BUG-169: the basis line when the window has a partial month, as the server's `FundHoldersTextComposer.BasisLine`:
 * «بر اساس آخرین گزارش هر صندوق (۵۹۹ صندوق): ۵۸۰ صندوق آبان ۱۴۰۵، ۱۹ صندوق آذر ۱۴۰۵. گزارش‌های آذر ۱۴۰۵ هنوز کامل نیست.»
 * Null when no month is partial (the card keeps its older line).
 */
export function fundHoldersBasisLine(
  card: Pick<FundHoldersCard, "months" | "fundsOnFile" | "basis" | "perMonth">,
): string | null {
  if (!card.months.some((month) => month.isPartial)) return null;
  const parts = (card.basis ?? []).filter((month) => month.funds > 0);
  let line = `بر اساس آخرین گزارش هر صندوق (${persianCount(card.fundsOnFile)} صندوق)`;
  if (parts.length > 0)
    line += `: ${parts.map((month) => `${persianCount(month.funds)} صندوق ${jalaliMonthLabel(month.periodEndJalali)}`).join("، ")}`;
  line += ".";
  const newer = newerPartialMonths(card);
  if (newer.length > 0) line += ` ${partialLabel(newer)} هنوز کامل نیست.`;
  const latest = latestFullMonth(card);
  for (const thin of card.perMonth.filter(
    (month) => month.isPartial === true && month.periodEndDate < latest.periodEndDate,
  ))
    line += ` گزارش ${jalaliMonthLabel(thin.periodEndJalali)} فقط برای ${persianCount(thin.funds)} صندوق ثبت شده است.`;
  return line;
}

/** «۳ ماه اخیر» for the capped note. */
export function fundHoldersMonthsWord(count: number): string {
  return COUNT_WORDS[count] ?? toPersianNumerals(count);
}

export const FUND_HOLDERS_SOURCE_LINE = "گزارش‌های ماهانهٔ صندوق‌ها؛ وضعیت لحظه‌ای نیست";
