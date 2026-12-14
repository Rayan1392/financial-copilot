import { formatNumber, toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 205 Slice C: one company's month on the commodity exchange («بورس کالا») as a chat card (FR-9), and the
 * one row under the monthly sales answer for the month Codal has not reported yet (FR-10). The server computes every
 * value, change and estimate; money arrives in thousand rial and is shown in billion toman. This module validates the
 * payload and words it. An unknown shape gives null, and the chat then shows the text answer.
 */

export interface ImeSalesEstimate {
  low: number;
  mid: number;
  high: number;
}

export interface ImePeriodComparison {
  yearMonth: number;
  tradingDaysCompared: number;
  wholeMonthUsed: boolean;
  value: number;
  quantity: number;
  valueChangePercent: number | null;
}

export interface ImeSalesPreviewHistoryPoint {
  yearMonth: number;
  monthLabelFa: string;
  imeValue: number;
  codalSales: number | null;
  sharePercent: number | null;
}

export interface ImeSalesPreviewCard {
  symbol: string;
  companyName: string;
  yearMonth: number;
  monthLabelFa: string;
  monthClosed: boolean;
  elapsedTradingDays: number;
  previousMonthTradingDays: number;
  spotValue: number;
  exportValue: number;
  forwardValue: number;
  spotQuantity: number;
  unit: string | null;
  averagePriceThousandRial: number | null;
  previousAveragePriceThousandRial: number | null;
  versusPreviousMonth: ImePeriodComparison | null;
  previousMonthLabelFa: string | null;
  versusSameMonthLastYear: ImePeriodComparison | null;
  sameMonthLastYearLabelFa: string | null;
  projectedValue: number | null;
  estimate: ImeSalesEstimate | null;
  estimateBlockFa: string | null;
  coverageSharePercent: number | null;
  calibrationMonths: number;
  codalSales: number | null;
  history: ImeSalesPreviewHistoryPoint[];
  disclaimerFa: string;
  coverageLineFa: string | null;
}

export interface ImeMonthlyPreviewRow {
  yearMonth: number;
  monthLabelFa: string;
  monthClosed: boolean;
  elapsedTradingDays: number;
  salesValue: number;
  textFa: string;
  disclaimerFa: string;
  coverageLineFa: string | null;
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isString = (value: unknown): value is string => typeof value === "string";
const nullableNumber = (value: unknown): number | null => (isNumber(value) ? value : null);
const nullableString = (value: unknown): string | null => (isString(value) ? value : null);

const parseEstimate = (value: unknown): ImeSalesEstimate | null =>
  isRecord(value) && isNumber(value.low) && isNumber(value.mid) && isNumber(value.high)
    ? { low: value.low, mid: value.mid, high: value.high }
    : null;

const parseComparison = (value: unknown): ImePeriodComparison | null =>
  isRecord(value) &&
  isNumber(value.yearMonth) &&
  isNumber(value.tradingDaysCompared) &&
  typeof value.wholeMonthUsed === "boolean" &&
  isNumber(value.value) &&
  isNumber(value.quantity)
    ? {
        yearMonth: value.yearMonth,
        tradingDaysCompared: value.tradingDaysCompared,
        wholeMonthUsed: value.wholeMonthUsed,
        value: value.value,
        quantity: value.quantity,
        valueChangePercent: nullableNumber(value.valueChangePercent),
      }
    : null;

const parseHistoryPoint = (value: unknown): ImeSalesPreviewHistoryPoint | null =>
  isRecord(value) &&
  isNumber(value.yearMonth) &&
  isString(value.monthLabelFa) &&
  isNumber(value.imeValue)
    ? {
        yearMonth: value.yearMonth,
        monthLabelFa: value.monthLabelFa,
        imeValue: value.imeValue,
        codalSales: nullableNumber(value.codalSales),
        sharePercent: nullableNumber(value.sharePercent),
      }
    : null;

export function parseImeSalesPreviewCard(value: unknown): ImeSalesPreviewCard | null {
  if (
    !isRecord(value) ||
    !isString(value.symbol) ||
    !isString(value.companyName) ||
    !isNumber(value.yearMonth) ||
    !isString(value.monthLabelFa) ||
    typeof value.monthClosed !== "boolean" ||
    !isNumber(value.elapsedTradingDays) ||
    !isNumber(value.spotValue) ||
    !isNumber(value.exportValue) ||
    !isNumber(value.forwardValue) ||
    !isString(value.disclaimerFa) ||
    !Array.isArray(value.history)
  ) {
    return null;
  }
  const history = value.history.map(parseHistoryPoint);
  if (history.some((point) => point === null)) return null;
  return {
    symbol: value.symbol,
    companyName: value.companyName,
    yearMonth: value.yearMonth,
    monthLabelFa: value.monthLabelFa,
    monthClosed: value.monthClosed,
    elapsedTradingDays: value.elapsedTradingDays,
    previousMonthTradingDays: nullableNumber(value.previousMonthTradingDays) ?? 0,
    spotValue: value.spotValue,
    exportValue: value.exportValue,
    forwardValue: value.forwardValue,
    spotQuantity: nullableNumber(value.spotQuantity) ?? 0,
    unit: nullableString(value.unit),
    averagePriceThousandRial: nullableNumber(value.averagePriceThousandRial),
    previousAveragePriceThousandRial: nullableNumber(value.previousAveragePriceThousandRial),
    versusPreviousMonth: parseComparison(value.versusPreviousMonth),
    previousMonthLabelFa: nullableString(value.previousMonthLabelFa),
    versusSameMonthLastYear: parseComparison(value.versusSameMonthLastYear),
    sameMonthLastYearLabelFa: nullableString(value.sameMonthLastYearLabelFa),
    projectedValue: nullableNumber(value.projectedValue),
    estimate: parseEstimate(value.estimate),
    estimateBlockFa: nullableString(value.estimateBlockFa),
    coverageSharePercent: nullableNumber(value.coverageSharePercent),
    calibrationMonths: nullableNumber(value.calibrationMonths) ?? 0,
    codalSales: nullableNumber(value.codalSales),
    history: history as ImeSalesPreviewHistoryPoint[],
    disclaimerFa: value.disclaimerFa,
    coverageLineFa: nullableString(value.coverageLineFa),
  };
}

export function parseImeMonthlyPreviewRow(value: unknown): ImeMonthlyPreviewRow | null {
  if (
    !isRecord(value) ||
    !isNumber(value.yearMonth) ||
    !isString(value.monthLabelFa) ||
    typeof value.monthClosed !== "boolean" ||
    !isNumber(value.salesValue) ||
    !isString(value.textFa) ||
    !isString(value.disclaimerFa)
  ) {
    return null;
  }
  return {
    yearMonth: value.yearMonth,
    monthLabelFa: value.monthLabelFa,
    monthClosed: value.monthClosed,
    elapsedTradingDays: nullableNumber(value.elapsedTradingDays) ?? 0,
    salesValue: value.salesValue,
    textFa: value.textFa,
    disclaimerFa: value.disclaimerFa,
    coverageLineFa: nullableString(value.coverageLineFa),
  };
}

/** Thousand rial → «۱٬۲۳۴ میلیارد تومان» (÷ 1e7, one decimal below 10). */
export function billionTomanText(thousandRial: number): string {
  const billion = thousandRial / 1e7;
  const digits = Math.abs(billion) < 10 ? 1 : 0;
  return `${formatNumber(billion, { maximumFractionDigits: digits })} میلیارد تومان`;
}

export function signedPercentText(percent: number): string {
  const rounded = Math.round(percent * 10) / 10;
  const sign = rounded > 0 ? "+" : rounded < 0 ? "−" : "";
  // Left-to-right isolate keeps the sign beside its number in RTL text.
  return `\u2066${sign}${formatNumber(Math.abs(rounded), { maximumFractionDigits: 1 })}٪\u2069`;
}

/** «۱۲ روز معاملاتی از ماه» while the month is open; «ماه کامل» once it closed. */
export function periodText(
  card: Pick<ImeSalesPreviewCard, "monthClosed" | "elapsedTradingDays">,
): string {
  return card.monthClosed
    ? "ماه کامل"
    : `${toPersianNumerals(card.elapsedTradingDays)} روز معاملاتی تا امروز`;
}

export function comparisonText(
  comparison: ImePeriodComparison,
  label: string | null,
): string | null {
  if (comparison.valueChangePercent === null) return null;
  const scope = comparison.wholeMonthUsed
    ? `کل ${label ?? "ماه"}`
    : `${toPersianNumerals(comparison.tradingDaysCompared)} روز اول ${label ?? "ماه"}`;
  return `${signedPercentText(comparison.valueChangePercent)} نسبت به ${scope}`;
}

/**
 * FR-10: the monthly sales text carries the commodity-exchange lines for Telegram and history. On screen the row is
 * drawn under the chart instead, so those exact lines are taken out of the text here.
 */
export function withoutImeMonthlyLines(
  message: string,
  block: { imeMonthlyPreview?: ImeMonthlyPreviewRow | null },
): string {
  const row = block.imeMonthlyPreview;
  if (!row) return message;
  const drop = new Set(
    [row.textFa, row.coverageLineFa, `*${row.disclaimerFa}*`].filter((line): line is string =>
      Boolean(line),
    ),
  );
  return message
    .split("\n")
    .filter((line) => !drop.has(line.trim()))
    .join("\n")
    .replace(/\n{3,}/g, "\n\n");
}
