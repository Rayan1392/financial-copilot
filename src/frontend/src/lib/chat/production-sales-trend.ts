import { formatNumber, toPersianDigits } from "@/lib/format/persian";

/*
 * Change 077 «production-sales-quantity-chart»: the typed monthly production and sales quantities of one company. The
 * server owns every total, change and note; this module validates the payload and lays it out. A null quantity is a
 * missing value and is never shown as zero.
 */

export interface ProductionSalesMonth {
  year: number;
  month: number;
  production: number | null;
  sales: number | null;
}

export interface ProductionSalesMonthPair {
  current: ProductionSalesMonth;
  previous: ProductionSalesMonth;
  currentReported: boolean;
}

export interface ProductionSalesLatestFigure {
  value: number | null;
  sameMonthPreviousYearChangePercent: number | null;
}

export interface ProductionSalesCumulativeFigure {
  current: number | null;
  changePercent: number | null;
}

interface MonthRef {
  year: number;
  month: number;
}

export interface ProductionSalesTrend {
  companySymbol: string;
  companyName: string | null;
  unit: string;
  latestYear: number;
  latestMonth: number;
  lastMonths: number | null;
  months: ProductionSalesMonth[];
  pairs: ProductionSalesMonthPair[];
  latestProduction: ProductionSalesLatestFigure;
  latestSales: ProductionSalesLatestFigure;
  cumulative: {
    from: MonthRef;
    to: MonthRef;
    production: ProductionSalesCumulativeFigure;
    sales: ProductionSalesCumulativeFigure;
    currentSalesToProductionPercent: number | null;
    previousSalesToProductionPercent: number | null;
  };
  notice: string | null;
  notes: string[];
}

export type ProductionSalesView = "year-comparison" | "production-vs-sales";
export type ProductionSalesSeries = "production" | "sales";

export const PRODUCTION_SALES_VIEWS: ReadonlyArray<{ id: ProductionSalesView; label: string }> = [
  { id: "year-comparison", label: "مقایسه با سال قبل" },
  { id: "production-vs-sales", label: "تولید در برابر فروش" },
];

const SUPPORTED_SCHEMA_VERSION = 1;
/** The phone shows this many months in the second view. */
export const PHONE_MONTHS = 12;
const MISSING = "—";

const MONTH_NAMES = [
  "فروردین",
  "اردیبهشت",
  "خرداد",
  "تیر",
  "مرداد",
  "شهریور",
  "مهر",
  "آبان",
  "آذر",
  "دی",
  "بهمن",
  "اسفند",
] as const;

/** The payload, or null when it is missing or not of a known shape: the answer then shows its text. */
export function parseProductionSalesTrend(value: unknown): ProductionSalesTrend | null {
  try {
    const root = record(value);
    if (root.schemaVersion !== SUPPORTED_SCHEMA_VERSION) return null;
    const pairs = list(root.pairs).map((item) => {
      const pair = record(item);
      return {
        current: month(pair.current),
        previous: month(pair.previous),
        currentReported: pair.currentReported === true,
      };
    });
    const months = list(root.months).map(month);
    if (pairs.length < 1 || pairs.length > 12 || months.length < 1 || months.length > 25)
      return null;
    const cumulative = record(root.cumulative);
    return {
      companySymbol: text(root.companySymbol),
      companyName: typeof root.companyName === "string" ? root.companyName.trim() || null : null,
      unit: text(root.unit),
      latestYear: integer(root.latestYear),
      latestMonth: monthNumber(root.latestMonth),
      lastMonths: root.lastMonths == null ? null : integer(root.lastMonths),
      months,
      pairs,
      latestProduction: latest(root.latestProduction),
      latestSales: latest(root.latestSales),
      cumulative: {
        from: monthRef(cumulative.from),
        to: monthRef(cumulative.to),
        production: total(cumulative.production),
        sales: total(cumulative.sales),
        currentSalesToProductionPercent: quantity(cumulative.currentSalesToProductionPercent),
        previousSalesToProductionPercent: quantity(cumulative.previousSalesToProductionPercent),
      },
      notice: typeof root.notice === "string" ? root.notice : null,
      notes: list(root.notes).filter((note): note is string => typeof note === "string"),
    };
  } catch {
    return null;
  }
}

function invalid(): never {
  throw new TypeError("Unexpected production and sales payload.");
}
function record(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : invalid();
}
function list(value: unknown): unknown[] {
  return Array.isArray(value) ? value : invalid();
}
function text(value: unknown): string {
  return typeof value === "string" && value.trim() ? value.trim() : invalid();
}
function integer(value: unknown): number {
  return typeof value === "number" && Number.isInteger(value) ? value : invalid();
}
function monthNumber(value: unknown): number {
  const number = integer(value);
  return number >= 1 && number <= 12 ? number : invalid();
}
function quantity(value: unknown): number | null {
  if (value == null) return null;
  return typeof value === "number" && Number.isFinite(value) ? value : invalid();
}
function monthRef(value: unknown): MonthRef {
  const item = record(value);
  return { year: integer(item.year), month: monthNumber(item.month) };
}
function month(value: unknown): ProductionSalesMonth {
  const item = record(value);
  return {
    ...monthRef(item),
    production: quantity(item.production),
    sales: quantity(item.sales),
  };
}
function latest(value: unknown): ProductionSalesLatestFigure {
  const item = record(value);
  return {
    value: quantity(item.value),
    sameMonthPreviousYearChangePercent: quantity(item.sameMonthPreviousYearChangePercent),
  };
}
function total(value: unknown): ProductionSalesCumulativeFigure {
  const item = record(value);
  return { current: quantity(item.current), changePercent: quantity(item.changePercent) };
}

export function monthName(value: number): string {
  return MONTH_NAMES[value - 1];
}

export function monthTitle(value: MonthRef): string {
  return `${monthName(value.month)} ${toPersianDigits(value.year)}`;
}

/** Persian digits, at most two decimals (none from 100,000 up), the minus sign in front; a missing value is a dash. */
export function formatQuantity(value: number | null): string {
  if (value === null) return MISSING;
  const magnitude = formatNumber(Math.abs(value), {
    maximumFractionDigits: Math.abs(value) >= 100_000 ? 0 : 2,
  });
  return value < 0 && magnitude !== "۰" ? `‎−${magnitude}` : magnitude;
}

/** Magnitude of a change; the direction is carried by a glyph and a spoken word. */
export function formatChange(percent: number): string {
  return `${formatNumber(Math.abs(percent), { minimumFractionDigits: 1, maximumFractionDigits: 1 })}٪`;
}

export type ChangeDirection = "up" | "down" | "flat";

export function changeDirection(percent: number): ChangeDirection {
  if (Math.abs(percent) < 0.05) return "flat";
  return percent > 0 ? "up" : "down";
}

export interface ProductionSalesTile {
  id: string;
  label: string;
  value: string;
  changePercent: number | null;
  /** «نسبت به مهر ۱۴۰۴», after the change. */
  basis: string;
}

/** «فروردین تا مهر ۱۴۰۵», or «۶ ماه اخیر». */
export function periodTitle(data: ProductionSalesTrend): string {
  const { from, to } = data.cumulative;
  if (data.lastMonths !== null) return `${toPersianDigits(data.lastMonths)} ماه اخیر`;
  return from.year === to.year && from.month === to.month
    ? monthTitle(to)
    : `${monthName(from.month)} تا ${monthTitle(to)}`;
}

/** Four tiles; two when the period is only the latest month, whose figures would repeat. */
export function productionSalesTiles(data: ProductionSalesTrend): ProductionSalesTile[] {
  const latestTitle = monthTitle({ year: data.latestYear, month: data.latestMonth });
  const latestBasis = `نسبت به ${monthTitle({ year: data.latestYear - 1, month: data.latestMonth })}`;
  const tile = (
    id: string,
    label: string,
    value: number | null,
    changePercent: number | null,
    basis: string,
  ): ProductionSalesTile => ({ id, label, value: formatQuantity(value), changePercent, basis });
  const tiles = [
    tile(
      "latest-production",
      `تولید ${latestTitle}`,
      data.latestProduction.value,
      data.latestProduction.sameMonthPreviousYearChangePercent,
      latestBasis,
    ),
    tile(
      "latest-sales",
      `فروش ${latestTitle}`,
      data.latestSales.value,
      data.latestSales.sameMonthPreviousYearChangePercent,
      latestBasis,
    ),
  ];
  const { from, to, production, sales } = data.cumulative;
  if (from.year === to.year && from.month === to.month) return tiles;
  const period = periodTitle(data);
  const basis = "نسبت به دورهٔ مشابه سال قبل";
  return [
    ...tiles,
    tile(
      "period-production",
      `تولید ${period}`,
      production.current,
      production.changePercent,
      basis,
    ),
    tile("period-sales", `فروش ${period}`, sales.current, sales.changePercent, basis),
  ];
}

export interface ProductionSalesLegendEntry {
  key: "current" | "previous";
  label: string;
  total: string;
}

/** «۱۴۰۴ (کل سال): ۱۶٬۰۳۶» and «۱۴۰۵ تا مهر: ۶٬۸۲۷»; a total adds the months that have a value. */
export function panelLegend(
  data: ProductionSalesTrend,
  series: ProductionSalesSeries,
): ProductionSalesLegendEntry[] {
  const previousValues = data.pairs.map((pair) => pair.previous[series]);
  const reported = previousValues.filter((value): value is number => value !== null);
  const previousTotal = reported.length ? reported.reduce((sum, value) => sum + value, 0) : null;
  const first = data.pairs[0];
  const wholeYear = reported.length === 12;
  return [
    {
      key: "previous",
      label:
        data.lastMonths !== null
          ? "ماه‌های مشابه سال قبل"
          : `${toPersianDigits(first.previous.year)}${wholeYear ? " (کل سال)" : ""}`,
      total: formatQuantity(previousTotal),
    },
    {
      key: "current",
      label:
        data.lastMonths !== null
          ? periodTitle(data)
          : `${toPersianDigits(first.current.year)} تا ${monthName(data.latestMonth)}`,
      total: formatQuantity(data.cumulative[series].current),
    },
  ];
}

export interface ValueScale {
  minimum: number;
  maximum: number;
  ticks: number[];
}

/** One scale for both panels: round ticks, zero always on a tick, the bars never above the highest one. */
export function valueScale(values: ReadonlyArray<number | null>): ValueScale {
  const known = values.filter((value): value is number => value !== null);
  const lowest = Math.min(0, ...known);
  const highest = Math.max(0, ...known);
  if (lowest === 0 && highest === 0) return { minimum: 0, maximum: 1, ticks: [0] };
  const step = niceStep((highest - lowest) / 2);
  const from = Math.floor(lowest / step);
  const to = Math.ceil(highest / step);
  const ticks = Array.from({ length: to - from + 1 }, (_, index) =>
    Number(((from + index) * step).toPrecision(12)),
  );
  return { minimum: ticks[0], maximum: ticks[ticks.length - 1], ticks };
}

function niceStep(value: number): number {
  const magnitude = 10 ** Math.floor(Math.log10(value));
  const factor = [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10].find((item) => item * magnitude >= value);
  return Number(((factor ?? 10) * magnitude).toPrecision(12));
}

/** Where a bar starts and how tall it is, in percent of the plot; null for a missing value. */
export function barGeometry(
  value: number | null,
  scale: ValueScale,
): { bottom: number; height: number } | null {
  if (value === null) return null;
  const range = scale.maximum - scale.minimum;
  return {
    bottom: ((Math.min(value, 0) - scale.minimum) / range) * 100,
    height: (Math.abs(value) / range) * 100,
  };
}

export function tickPosition(value: number, scale: ValueScale): number {
  return ((value - scale.minimum) / (scale.maximum - scale.minimum)) * 100;
}

/** Sales against production over the compared period; null when the server could not compare. */
export function ratioLine(
  data: ProductionSalesTrend,
): { main: string; note: string | null } | null {
  const { currentSalesToProductionPercent: current, previousSalesToProductionPercent: previous } =
    data.cumulative;
  if (current === null) return null;
  return {
    main: `نسبت فروش به تولید، ${periodTitle(data)}: ${formatRatio(current)}`,
    note: previous === null ? null : `(دورهٔ مشابه سال قبل: ${formatRatio(previous)})`,
  };
}

function formatRatio(percent: number): string {
  return `${formatNumber(percent, { minimumFractionDigits: 1, maximumFractionDigits: 1 })}٪`;
}

/** Every figure of one hovered or selected month, for the tooltip of both panels and for screen readers. */
export interface MonthDetail {
  title: string;
  rows: Array<{ key: string; label: string; value: string; tone: string }>;
}

export function pairDetail(pair: ProductionSalesMonthPair): MonthDetail {
  const row = (
    series: ProductionSalesSeries,
    side: "current" | "previous",
  ): MonthDetail["rows"][number] => ({
    key: `${series}-${side}`,
    label: `${series === "production" ? "تولید" : "فروش"} ${toPersianDigits(pair[side].year)}`,
    value:
      side === "current" && !pair.currentReported
        ? "گزارش نشده"
        : formatQuantity(pair[side][series]),
    tone: side,
  });
  return {
    title: monthName(pair.current.month),
    rows: [
      row("production", "current"),
      row("production", "previous"),
      row("sales", "current"),
      row("sales", "previous"),
    ],
  };
}

export function monthDetail(value: ProductionSalesMonth): MonthDetail {
  return {
    title: monthTitle(value),
    rows: [
      {
        key: "production",
        label: "تولید",
        value: formatQuantity(value.production),
        tone: "production",
      },
      { key: "sales", label: "فروش", value: formatQuantity(value.sales), tone: "sales" },
    ],
  };
}

export function detailText(detail: MonthDetail, unit: string): string {
  return `${detail.title}: ${detail.rows.map((row) => `${row.label} ${row.value === MISSING ? "بدون مقدار" : row.value}`).join("، ")} (${unit})`;
}

export function companyLabel(data: ProductionSalesTrend): string {
  return data.companyName && data.companyName !== data.companySymbol
    ? `${data.companyName} (${data.companySymbol})`
    : data.companySymbol;
}
