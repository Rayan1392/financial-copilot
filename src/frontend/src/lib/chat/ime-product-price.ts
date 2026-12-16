import { formatNumber } from "@/lib/format/persian";

/*
 * Feature 208 Slice B: a company's product price on the commodity exchange («روند قیمت گندله کگهر در بورس کالا»), or
 * its product list («محصولات کگهر در بورس کالا»). The server computes every price, change and Codal rate; prices
 * arrive in the series' price unit (toman per ton for rial lines). This module validates the payload. An unknown shape
 * gives null, and the chat then shows the text answer.
 */

export type ImeProductPriceBucket = "Cash" | "Credit" | "Forward" | "Export" | "Other";

export interface ImeProductPricePoint {
  from: string;
  yearMonth: number;
  price: number | null;
  basePrice: number | null;
  competitionPercent: number | null;
  demandToSupply: number | null;
  soldQuantity: number;
}

export interface ImeProductPriceSeries {
  bucket: ImeProductPriceBucket;
  currency: string | null;
  priceUnit: string;
  quantityUnit: string;
  days: ImeProductPricePoint[];
  months: ImeProductPricePoint[];
}

export interface ImeProductPriceSummary {
  lastTradeDateFa: string;
  lastPrice: number;
  lastMonthLabelFa: string;
  lastMonthPrice: number | null;
  previousMonthLabelFa: string | null;
  monthChangePercent: number | null;
  firstMonthLabelFa: string;
  windowChangePercent: number | null;
  lastMonthCompetitionPercent: number | null;
  lastMonthDemandToSupply: number | null;
  lastMonthSoldQuantity: number;
}

export interface ImeProductPriceCodalPoint {
  yearMonth: number;
  monthLabelFa: string;
  rateToman: number;
}

export interface ImeProductPriceListItem {
  key: string;
  label: string;
  grades: string[];
  lastTradeDateFa: string | null;
  lastPrice: number | null;
  priceUnit: string | null;
}

/** Feature 214: which trades a set of figures covers; `All` is every market and contract type. */
export type ImeCompanyProductsSegment = "All" | "Cash" | "Credit" | "Forward" | "Export";

export interface ImeCompanyProductFigures {
  segment: ImeCompanyProductsSegment;
  valueBillionToman: number;
  sharePercent: number | null;
  soldQuantity: number;
  offeredQuantity: number;
  quantityUnit: string | null;
  lastPrice: number | null;
  priceUnit: string | null;
  monthChangePercent: number | null;
  competitionPercent: number | null;
  demandToSupply: number | null;
  lastTradeDateFa: string | null;
  unsoldOffers: number;
  lastOfferDateFa: string | null;
}

export interface ImeCompanyProductRow {
  key: string;
  label: string;
  grades: { name: string; figures: ImeCompanyProductFigures }[];
  /** `All` first, then each segment the product has rows in. */
  segments: ImeCompanyProductFigures[];
}

export interface ImeCompanyProductsTotals {
  segment: ImeCompanyProductsSegment;
  valueBillionToman: number;
  soldOfOfferedPercent: number | null;
  products: number;
}

export interface ImeCompanyProductsView {
  days: number;
  previousValueBillionToman: number;
  changePercent: number | null;
  exportSharePercent: number | null;
  forwardSharePercent: number | null;
  /** `All` first. */
  totals: ImeCompanyProductsTotals[];
  products: ImeCompanyProductRow[];
}

export interface ImeProductPriceCard {
  mode: "Trend" | "ProductList" | "CompanyProducts";
  symbol: string;
  companyName: string;
  fromLabelFa: string;
  toLabelFa: string;
  productLabel: string | null;
  grades: string[];
  mainSeries: ImeProductPriceSeries | null;
  otherSeries: ImeProductPriceSeries[];
  summary: ImeProductPriceSummary | null;
  codalRates: ImeProductPriceCodalPoint[];
  codalTitle: string | null;
  codalNoteFa: string | null;
  products: ImeProductPriceListItem[];
  noteFa: string | null;
  disclaimerFa: string;
  companyProducts: ImeCompanyProductsView | null;
}

const BUCKETS: readonly ImeProductPriceBucket[] = ["Cash", "Credit", "Forward", "Export", "Other"];

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isString = (value: unknown): value is string => typeof value === "string";
const nullableNumber = (value: unknown): number | null => (isNumber(value) ? value : null);
const nullableString = (value: unknown): string | null => (isString(value) ? value : null);
const strings = (value: unknown): string[] =>
  Array.isArray(value) ? value.filter((item): item is string => isString(item)) : [];

/** The bucket arrives as a name; an older serializer may send its number. */
const parseBucket = (value: unknown): ImeProductPriceBucket | null => {
  if (isString(value) && (BUCKETS as readonly string[]).includes(value))
    return value as ImeProductPriceBucket;
  if (isNumber(value) && Number.isInteger(value) && value >= 0 && value < BUCKETS.length)
    return BUCKETS[value];
  return null;
};

const parsePoint = (value: unknown): ImeProductPricePoint | null =>
  isRecord(value) && isString(value.from) && isNumber(value.yearMonth)
    ? {
        from: value.from,
        yearMonth: value.yearMonth,
        price: nullableNumber(value.price),
        basePrice: nullableNumber(value.basePrice),
        competitionPercent: nullableNumber(value.competitionPercent),
        demandToSupply: nullableNumber(value.demandToSupply),
        soldQuantity: nullableNumber(value.soldQuantity) ?? 0,
      }
    : null;

const parsePoints = (value: unknown): ImeProductPricePoint[] | null => {
  if (!Array.isArray(value)) return null;
  const points = value.map(parsePoint);
  return points.some((point) => point === null) ? null : (points as ImeProductPricePoint[]);
};

const parseSeries = (value: unknown): ImeProductPriceSeries | null => {
  if (!isRecord(value) || !isString(value.priceUnit)) return null;
  const bucket = parseBucket(value.bucket);
  const days = parsePoints(value.days);
  const months = parsePoints(value.months);
  if (!bucket || !days || !months) return null;
  return {
    bucket,
    currency: nullableString(value.currency),
    priceUnit: value.priceUnit,
    quantityUnit: nullableString(value.quantityUnit) ?? "",
    days,
    months,
  };
};

const parseSummary = (value: unknown): ImeProductPriceSummary | null =>
  isRecord(value) &&
  isString(value.lastTradeDateFa) &&
  isNumber(value.lastPrice) &&
  isString(value.lastMonthLabelFa) &&
  isString(value.firstMonthLabelFa)
    ? {
        lastTradeDateFa: value.lastTradeDateFa,
        lastPrice: value.lastPrice,
        lastMonthLabelFa: value.lastMonthLabelFa,
        lastMonthPrice: nullableNumber(value.lastMonthPrice),
        previousMonthLabelFa: nullableString(value.previousMonthLabelFa),
        monthChangePercent: nullableNumber(value.monthChangePercent),
        firstMonthLabelFa: value.firstMonthLabelFa,
        windowChangePercent: nullableNumber(value.windowChangePercent),
        lastMonthCompetitionPercent: nullableNumber(value.lastMonthCompetitionPercent),
        lastMonthDemandToSupply: nullableNumber(value.lastMonthDemandToSupply),
        lastMonthSoldQuantity: nullableNumber(value.lastMonthSoldQuantity) ?? 0,
      }
    : null;

const parseCodal = (value: unknown): ImeProductPriceCodalPoint | null =>
  isRecord(value) &&
  isNumber(value.yearMonth) &&
  isString(value.monthLabelFa) &&
  isNumber(value.rateToman)
    ? { yearMonth: value.yearMonth, monthLabelFa: value.monthLabelFa, rateToman: value.rateToman }
    : null;

const parseListItem = (value: unknown): ImeProductPriceListItem | null =>
  isRecord(value) && isString(value.key) && isString(value.label)
    ? {
        key: value.key,
        label: value.label,
        grades: strings(value.grades),
        lastTradeDateFa: nullableString(value.lastTradeDateFa),
        lastPrice: nullableNumber(value.lastPrice),
        priceUnit: nullableString(value.priceUnit),
      }
    : null;

const SEGMENTS: readonly ImeCompanyProductsSegment[] = [
  "All",
  "Cash",
  "Credit",
  "Forward",
  "Export",
];

const parseSegment = (value: unknown): ImeCompanyProductsSegment | null => {
  if (isString(value) && (SEGMENTS as readonly string[]).includes(value))
    return value as ImeCompanyProductsSegment;
  if (isNumber(value) && Number.isInteger(value) && value >= 0 && value < SEGMENTS.length)
    return SEGMENTS[value];
  return null;
};

const parseFigures = (value: unknown): ImeCompanyProductFigures | null => {
  if (!isRecord(value) || !isNumber(value.valueBillionToman)) return null;
  const segment = parseSegment(value.segment);
  if (!segment) return null;
  return {
    segment,
    valueBillionToman: value.valueBillionToman,
    sharePercent: nullableNumber(value.sharePercent),
    soldQuantity: nullableNumber(value.soldQuantity) ?? 0,
    offeredQuantity: nullableNumber(value.offeredQuantity) ?? 0,
    quantityUnit: nullableString(value.quantityUnit),
    lastPrice: nullableNumber(value.lastPrice),
    priceUnit: nullableString(value.priceUnit),
    monthChangePercent: nullableNumber(value.monthChangePercent),
    competitionPercent: nullableNumber(value.competitionPercent),
    demandToSupply: nullableNumber(value.demandToSupply),
    lastTradeDateFa: nullableString(value.lastTradeDateFa),
    unsoldOffers: nullableNumber(value.unsoldOffers) ?? 0,
    lastOfferDateFa: nullableString(value.lastOfferDateFa),
  };
};

const parseProductRow = (value: unknown): ImeCompanyProductRow | null => {
  if (
    !isRecord(value) ||
    !isString(value.key) ||
    !isString(value.label) ||
    !Array.isArray(value.segments)
  )
    return null;
  const segments = value.segments
    .map(parseFigures)
    .filter((figures): figures is ImeCompanyProductFigures => figures !== null);
  if (segments.length === 0 || segments[0].segment !== "All") return null;
  const grades = Array.isArray(value.grades)
    ? value.grades.flatMap((grade) => {
        if (!isRecord(grade) || !isString(grade.name)) return [];
        const figures = parseFigures(grade.figures);
        return figures ? [{ name: grade.name, figures }] : [];
      })
    : [];
  return { key: value.key, label: value.label, grades, segments };
};

const parseCompanyProducts = (value: unknown): ImeCompanyProductsView | null => {
  if (
    !isRecord(value) ||
    !isNumber(value.days) ||
    !Array.isArray(value.totals) ||
    !Array.isArray(value.products)
  )
    return null;
  const totals = value.totals.flatMap((total): ImeCompanyProductsTotals[] => {
    if (!isRecord(total) || !isNumber(total.valueBillionToman)) return [];
    const segment = parseSegment(total.segment);
    return segment
      ? [
          {
            segment,
            valueBillionToman: total.valueBillionToman,
            soldOfOfferedPercent: nullableNumber(total.soldOfOfferedPercent),
            products: nullableNumber(total.products) ?? 0,
          },
        ]
      : [];
  });
  const products = value.products
    .map(parseProductRow)
    .filter((row): row is ImeCompanyProductRow => row !== null);
  if (totals.length === 0 || totals[0].segment !== "All" || products.length === 0) return null;
  return {
    days: value.days,
    previousValueBillionToman: nullableNumber(value.previousValueBillionToman) ?? 0,
    changePercent: nullableNumber(value.changePercent),
    exportSharePercent: nullableNumber(value.exportSharePercent),
    forwardSharePercent: nullableNumber(value.forwardSharePercent),
    totals,
    products,
  };
};

export function parseImeProductPriceCard(value: unknown): ImeProductPriceCard | null {
  if (
    !isRecord(value) ||
    !isString(value.symbol) ||
    !isString(value.companyName) ||
    !isString(value.disclaimerFa)
  ) {
    return null;
  }
  const mode =
    value.mode === "ProductList" || value.mode === 1
      ? "ProductList"
      : value.mode === "Trend" || value.mode === 0
        ? "Trend"
        : value.mode === "CompanyProducts" || value.mode === 2
          ? "CompanyProducts"
          : null;
  if (!mode) return null;
  const companyProducts =
    value.companyProducts == null ? null : parseCompanyProducts(value.companyProducts);
  if (mode === "CompanyProducts" && !companyProducts) return null;
  const mainSeries = value.mainSeries == null ? null : parseSeries(value.mainSeries);
  if (mode === "Trend" && !mainSeries) return null;
  const otherSeries = Array.isArray(value.otherSeries)
    ? value.otherSeries
        .map(parseSeries)
        .filter((series): series is ImeProductPriceSeries => series !== null)
    : [];
  const products = Array.isArray(value.products)
    ? value.products
        .map(parseListItem)
        .filter((item): item is ImeProductPriceListItem => item !== null)
    : [];
  if (mode === "ProductList" && products.length === 0) return null;
  return {
    mode,
    symbol: value.symbol,
    companyName: value.companyName,
    fromLabelFa: nullableString(value.fromLabelFa) ?? "",
    toLabelFa: nullableString(value.toLabelFa) ?? "",
    productLabel: nullableString(value.productLabel),
    grades: strings(value.grades),
    mainSeries,
    otherSeries,
    summary: parseSummary(value.summary),
    codalRates: Array.isArray(value.codalRates)
      ? value.codalRates
          .map(parseCodal)
          .filter((point): point is ImeProductPriceCodalPoint => point !== null)
      : [],
    codalTitle: nullableString(value.codalTitle),
    codalNoteFa: nullableString(value.codalNoteFa),
    products,
    noteFa: nullableString(value.noteFa),
    disclaimerFa: value.disclaimerFa,
    companyProducts,
  };
}

export const SEGMENT_LABEL_FA: Record<ImeCompanyProductsSegment, string> = {
  All: "همه",
  Cash: "نقدی",
  Credit: "نسیه",
  Forward: "سلف",
  Export: "صادراتی",
};

/** Feature 214: the windows of the card's switch, as the question words the server reads. */
export const PRODUCTS_WINDOWS: readonly { days: number; label: string; words: string }[] = [
  { days: 30, label: "۳۰ روز", words: "۳۰ روز اخیر" },
  { days: 90, label: "۹۰ روز", words: "۹۰ روز اخیر" },
  { days: 365, label: "۱۲ ماه", words: "۱۲ ماه اخیر" },
];

/** The question a window switch asks («محصولات شاراک در بورس کالا ۳۰ روز اخیر»). */
export function companyProductsQuestion(symbol: string, words?: string): string {
  return words ? `محصولات ${symbol} در بورس کالا ${words}` : `محصولات ${symbol} در بورس کالا`;
}

/** «۶۸٫۴ میلیون تومان/تن» for toman lines from a million up; the plain price and unit otherwise. */
export function compactPriceText(price: number, unit: string | null): string {
  const shortUnit = (unit ?? "").replace(" بر ", "/");
  if (shortUnit.startsWith("تومان") && Math.abs(price) >= 1_000_000) {
    const millions = formatNumber(price / 1_000_000, { maximumFractionDigits: 1 });
    return `${millions} میلیون ${shortUnit}`;
  }
  return `${priceText(price)} ${shortUnit}`.trim();
}

/** The row's figures for a segment, or null when the product has no row there. */
export function figuresFor(
  row: ImeCompanyProductRow,
  segment: ImeCompanyProductsSegment,
): ImeCompanyProductFigures | null {
  return row.segments.find((figures) => figures.segment === segment) ?? null;
}

export const BUCKET_LABEL_FA: Record<ImeProductPriceBucket, string> = {
  Cash: "نقدی",
  Credit: "نسیه",
  Forward: "سلف",
  Export: "صادراتی",
  Other: "سایر",
};

/** «۵٬۱۲۳٬۰۰۰» — no decimals from 1,000 up. */
export function priceText(value: number): string {
  return formatNumber(value, { maximumFractionDigits: Math.abs(value) >= 1000 ? 0 : 2 });
}

/** The question a product or grade chip asks. */
export function trendQuestion(product: string, symbol: string): string {
  return `روند قیمت ${product} ${symbol} در بورس کالا`;
}

export interface ImeProductPriceChartRow {
  key: string;
  label: string;
  price: number | null;
  basePrice: number | null;
  codal: number | null;
}

/**
 * Daily points of the main line, with the Codal rate of the point's month on the first trading day of that month,
 * so the Codal dots sit at the month's start.
 */
export function chartRows(card: ImeProductPriceCard): ImeProductPriceChartRow[] {
  const main = card.mainSeries;
  if (!main) return [];
  const codal = new Map(card.codalRates.map((point) => [point.yearMonth, point.rateToman]));
  const seen = new Set<number>();
  return main.days.map((point) => {
    const first = !seen.has(point.yearMonth);
    seen.add(point.yearMonth);
    return {
      key: point.from,
      label: monthOfLabel(point.yearMonth),
      price: point.price,
      basePrice: point.basePrice,
      codal: first ? (codal.get(point.yearMonth) ?? null) : null,
    };
  });
}

const MONTHS = [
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
];

export function monthOfLabel(yearMonth: number): string {
  return MONTHS[(yearMonth % 100) - 1] ?? "";
}
