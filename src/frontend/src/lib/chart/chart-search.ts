/** Feature 215 C1: the chart routes' search parameters (timeframe and price basis), shared by web and mobile. */
import type { ChartBasis, ChartTimeframe } from "./types";

export interface ChartSearch {
  tf?: ChartTimeframe;
  basis?: ChartBasis;
}

export function validateChartSearch(search: Record<string, unknown>): ChartSearch {
  const result: ChartSearch = {};
  if (search.tf === "D" || search.tf === "W" || search.tf === "M") result.tf = search.tf;
  if (search.basis === "raw" || search.basis === "adjusted") result.basis = search.basis;
  return result;
}

export const TIMEFRAMES: { value: ChartTimeframe; label: string }[] = [
  { value: "D", label: "روزانه" },
  { value: "W", label: "هفتگی" },
  { value: "M", label: "ماهانه" },
];

export const BASES: { value: ChartBasis; label: string }[] = [
  { value: "adjusted", label: "تعدیل‌شده" },
  { value: "raw", label: "بدون تعدیل" },
];

export const NOT_FOUND_TEXT: Record<"closed" | "unknownSymbol" | "noBars", string> = {
  closed: "نمودار ساپیو هنوز برای حساب شما فعال نشده است.",
  unknownSymbol: "این نماد را پیدا نکردم.",
  noBars: "برای این نماد هنوز دادهٔ نمودار نداریم.",
};
