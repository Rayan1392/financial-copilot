import type { ScannerTable } from "@/lib/chat.functions";
import { formatNumber, toPersianDigits, toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 210: turns a scanner table (F116 sales growth, P/E-P/S scanner, F204 market-filter expression screen, symbol
 * lookups) into what the screener shell shows: an optional title, chips, up to four data columns, an optional headline
 * metric and a unit note. Pure functions only; the shell owns layout.
 */

/** Feature 210: data columns shown side by side; more go to a second line under the symbol. */
export const MAX_DATA_COLUMNS = 4;

/** F116 monthly sales amounts are stored in million rials (Codal monthly activity); shown in billion tomans. */
const MILLION_RIAL_PER_BILLION_TOMAN = 10_000;

export type Tone = "up" | "down" | "neutral";

export type ScreenerValue = { text: string; tone?: Tone; muted?: boolean; ltr?: boolean };

export type ScreenerColumnModel = {
  key: string;
  label: string;
  /** Phone detail line prefix («آبان ۸۸۱٫۹»); defaults to the label. */
  shortLabel?: string;
  emphasis?: "strong" | "muted";
};

export type ScreenerRowModel = {
  key: string;
  symbol: string;
  company?: string;
  values: Record<string, ScreenerValue | undefined>;
  headline?: ScreenerHeadline;
  /** Values that did not fit the data columns, or the F204 expression values. */
  extra?: string;
  warning?: string;
};

export type ScreenerHeadline = {
  text: string;
  tone: Tone;
  /** 0–1, for the bar on wide layouts. */ bar?: number;
};

export type ScreenerChip = {
  label: string;
  tone?: "filter" | "muted" | "warn";
  coverage?: { have: number; of: number };
};

export type ScreenerTableModel = {
  title?: string;
  subtitle?: string;
  chips: ScreenerChip[];
  columns: ScreenerColumnModel[];
  headlineLabel?: string;
  rows: ScreenerRowModel[];
  unitNote?: string;
  notes: string[];
  isSalesGrowth: boolean;
  total: number;
  /** The second line under a symbol wraps instead of truncating (technical explain-why lines). */
  wrapExtra?: boolean;
};

const SYMBOL_KEYS = new Set(["SYMBOL"]);
const COMPANY_KEYS = new Set(["COMPANY", "COMPANY_NAME"]);
const GROWTH_PERCENT_KEYS = new Set([
  "MONTHLY_SALES_GROWTH_PERCENT",
  "MONTHLY_SALES_GROWTH_MOM",
  "MONTHLY_SALES_GROWTH_YOY",
]);
const GROWTH_MULTIPLE_KEY = "MONTHLY_SALES_GROWTH_MULTIPLE";

const jalaliParts = new Intl.DateTimeFormat("fa-IR-u-ca-persian", {
  month: "long",
  year: "numeric",
  timeZone: "Asia/Tehran",
});

const JALALI_MONTHS = [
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

/** Years below this are Jalali already (BUG-160: F116 periods are «1405-08-01»); older answers carry Gregorian dates. */
const FIRST_GREGORIAN_YEAR = 1700;

/**
 * A sales-growth period → «آبان ۱۴۰۵». Since BUG-160 the period is the Jalali month itself («1405-08-01»); answers
 * stored before it carry the Gregorian first day of the Jalali month («2026-10-23»). Falls back to Persian digits.
 */
export function jalaliPeriod(value: string | undefined, withYear = true): string {
  const jalali = value?.match(/^(\d{4})-(\d{2})/u);
  if (jalali && Number(jalali[1]) < FIRST_GREGORIAN_YEAR) {
    const month = JALALI_MONTHS[Number(jalali[2]) - 1];
    if (month) return toPersianDigits(withYear ? `${month} ${jalali[1]}` : month);
  }
  const date = parsePeriod(value);
  if (!date) return value ? toPersianDigits(value) : "";
  // Built from parts: engines disagree on the order of month and year in «fa-IR».
  const parts = jalaliParts.formatToParts(date);
  const month = parts.find((part) => part.type === "month")?.value ?? "";
  const year = parts.find((part) => part.type === "year")?.value ?? "";
  return toPersianDigits(withYear ? `${month} ${year}` : month);
}

function parsePeriod(value: string | undefined) {
  const match = value?.match(/^(\d{4})-(\d{2})-(\d{2})/u);
  if (!match) return undefined;
  return new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]), 12));
}

/** Million rials → «۸۸۱٫۹» / «۱٬۴۸۵» billion tomans. */
export function billionToman(millionRial: number): string {
  const value = millionRial / MILLION_RIAL_PER_BILLION_TOMAN;
  return formatNumber(value, { maximumFractionDigits: Math.abs(value) >= 1000 ? 0 : 1 });
}

/** Signed percent with an arrow-free sign, e.g. «+۴٫۶٪», «−۱٫۸٪»; big values lose their decimals («۸۹۰٪»). */
export function signedPercent(value: number, sign = true): string {
  const magnitude = Math.abs(value);
  const digits = magnitude >= 100 ? 0 : 1;
  const text = formatNumber(magnitude, { maximumFractionDigits: digits, minimumFractionDigits: 0 });
  const prefix = !sign || value === 0 ? "" : value > 0 ? "+" : "−";
  return `${prefix}${text}٪`;
}

/** Volumes and other large counts: «۲۵۰ میلیون», «۱٫۲ میلیارد». */
export function compactNumber(value: number): string {
  const magnitude = Math.abs(value);
  if (magnitude >= 1e9) return `${formatNumber(value / 1e9, { maximumFractionDigits: 1 })} میلیارد`;
  if (magnitude >= 1e6) return `${formatNumber(value / 1e6, { maximumFractionDigits: 1 })} میلیون`;
  return formatNumber(value, { maximumFractionDigits: 2 });
}

const toneOf = (value: number): Tone => (value > 0 ? "up" : value < 0 ? "down" : "neutral");

const LOCALIZED_LABELS: Record<string, string> = {
  SYMBOL: "نماد",
  COMPANY: "شرکت",
  PE_TTM: "P/E",
  PS_TTM: "P/S",
  LATEST_PRICE: "آخرین قیمت",
  DAILY_CHANGE_PERCENT: "تغییر روزانه",
  MARKET_CAP: "ارزش بازار",
  AVG_12M_MONTHLY_SALES: "متوسط فروش ۱۲ ماهه",
  MONTHLY_SALES: "فروش آخرین ماه",
  MONTHLY_SALES_YTD: "فروش از ابتدای سال",
};

/** F204 expression value names in words; unknown names stay as written. */
const EXPRESSION_LABELS: Record<string, string> = {
  volume: "حجم",
  value: "ارزش معاملات",
  close: "قیمت پایانی",
  last: "آخرین قیمت",
  close_pct: "تغییر قیمت",
  last_pct: "تغییر آخرین قیمت",
  rsi: "RSI",
};

function columnLabel(column: ScannerTable["columns"][number]): string {
  const key = column.identifier.toUpperCase();
  return (
    LOCALIZED_LABELS[key] ??
    LOCALIZED_LABELS[column.displayName.toUpperCase()] ??
    column.displayName
  );
}

function isPercentKey(key: string) {
  return key.includes("PERCENT") || key.includes("CHANGE_PCT") || key.endsWith("_PCT");
}

function genericValue(
  cell: ScannerTable["rows"][number]["cells"][string] | undefined,
  key: string,
): ScreenerValue | undefined {
  if (!cell) return undefined;
  if (cell.value !== undefined && cell.value !== null) {
    if (isPercentKey(key))
      return { text: signedPercent(cell.value), tone: toneOf(cell.value), ltr: true };
    if (key === "PE_TTM" || key === "PS_TTM")
      return { text: formatNumber(cell.value, { maximumFractionDigits: 2 }) };
    if (cell.formattedValue != null) return { text: toPersianNumerals(cell.formattedValue) };
    return {
      text:
        Math.abs(cell.value) >= 1e6
          ? compactNumber(cell.value)
          : formatNumber(cell.value, { maximumFractionDigits: 2 }),
    };
  }
  // BUG-166: the API sends `formattedValue: null` for a missing cell; it must not print «null».
  if (cell.formattedValue != null && cell.formattedValue !== "")
    return { text: toPersianNumerals(cell.formattedValue) };
  return undefined;
}

const EXPRESSION_KEY_PREFIX = "expr:";

const EXPRESSION_FIELDS: Record<string, string> = {
  volume: "حجم",
  value: "ارزش معاملات",
  close: "قیمت پایانی",
  last: "آخرین قیمت",
  open: "قیمت اولیه",
  high: "بیشترین قیمت",
  low: "کمترین قیمت",
  count: "تعداد معاملات",
  close_pct: "تغییر قیمت",
  last_pct: "تغییر آخرین قیمت",
  rsi: "RSI",
};

const EXPRESSION_FUNCTIONS: Record<string, string> = {
  avg: "میانگین",
  max: "بیشترین",
  min: "کمترین",
  sum: "جمع",
  std: "انحراف معیار",
  median: "میانه",
  count: "تعداد روزهای",
};

/** One term of an expression in Persian: «avg(volume, 20)» → «میانگین حجم ۲۰ روزه», «close[1]» → «قیمت پایانی ۱ روز قبل». */
function persianTerm(term: string): string | undefined {
  const text = term.trim();
  const field = EXPRESSION_FIELDS[text];
  if (field) return field;
  const windowed = /^([a-z_]+)\(\s*([a-z_.]+)\s*,\s*(\d+)\s*\)$/i.exec(text);
  if (windowed) {
    const days = toPersianDigits(windowed[3]);
    const pair = `${windowed[1]}(${windowed[2]})`.toLowerCase();
    if (pair === "max(high)" || pair === "max(close)") return `سقف ${days} روزه`;
    if (pair === "min(low)" || pair === "min(close)") return `کف ${days} روزه`;
    const fn = EXPRESSION_FUNCTIONS[windowed[1].toLowerCase()];
    const inner = EXPRESSION_FIELDS[windowed[2].toLowerCase()];
    if (fn && inner) return `${fn} ${inner} ${toPersianDigits(windowed[3])} روزه`;
  }
  const lagged = /^([a-z_]+)\[(\d+)\]$/i.exec(text);
  if (lagged && EXPRESSION_FIELDS[lagged[1].toLowerCase()])
    return `${EXPRESSION_FIELDS[lagged[1].toLowerCase()]} ${toPersianDigits(lagged[2])} روز قبل`;
  const number = /^\d+(?:\.\d+)?$/.exec(text);
  if (number) return toPersianDigits(text.replace(".", "٫"));
  return undefined;
}

/**
 * Column header of an expression value in Persian (owner 2026-12-16: «2 * avg(volume, 20)» rendered broken in RTL).
 * Products like «2 * avg(volume, 20)» become «۲ × میانگین حجم ۲۰ روزه»; anything not understood stays as written,
 * isolated left-to-right so the browser does not reorder it.
 */
export function expressionLabel(name: string) {
  const known = EXPRESSION_LABELS[name] ?? EXPRESSION_LABELS[name.replace(/\s+/g, "")];
  if (known) return known;
  const whole = persianTerm(name);
  if (whole) return whole;
  const product = name.split("*");
  if (product.length === 2) {
    const left = persianTerm(product[0]);
    const right = persianTerm(product[1]);
    if (left && right) return `${left} × ${right}`;
  }
  return `\u2066${name}\u2069`;
}

function expressionValueNames(table: ScannerTable): string[] {
  const names: string[] = [];
  for (const row of table.rows)
    for (const item of row.expressionExplanations ?? [])
      for (const [name, value] of Object.entries(item.values))
        if (value !== null && value !== undefined && !names.includes(name)) names.push(name);
  return names;
}

function expressionValueOf(row: ScannerTable["rows"][number], name: string): number | undefined {
  for (const item of row.expressionExplanations ?? []) {
    const value = item.values[name];
    if (value !== null && value !== undefined) return value;
  }
  return undefined;
}

function expressionText(name: string, value: number) {
  const label = expressionLabel(name);
  const number = name.endsWith("_pct") ? signedPercent(value) : compactNumber(value);
  return `${label} ${number}`;
}

function expressionValues(row: ScannerTable["rows"][number]): string | undefined {
  const values = (row.expressionExplanations ?? [])
    .flatMap((item) => Object.entries(item.values))
    .filter((entry): entry is [string, number] => entry[1] !== null && entry[1] !== undefined)
    .slice(0, 4);
  return values.length === 0
    ? undefined
    : values.map(([name, value]) => expressionText(name, value)).join(" · ");
}

function baselineLabel(key: string, row: ScannerTable["rows"][number] | undefined) {
  const metadata = row?.salesGrowthMetadata;
  if (key.endsWith("AVERAGE_PREVIOUS_12_MONTHS"))
    return { label: "میانگین ۱۲ ماه قبل", short: "میانگین ۱۲ ماه" };
  if (metadata?.baselinePeriod) {
    const sameMonthLastYear = key.endsWith("SAME_MONTH_PREVIOUS_YEAR");
    const month = jalaliPeriod(metadata.baselinePeriod, sameMonthLastYear);
    return { label: `فروش ${month}`, short: month };
  }
  return key.endsWith("SAME_MONTH_PREVIOUS_YEAR")
    ? { label: "فروش ماه مشابه سال قبل", short: "سال قبل" }
    : { label: "فروش ماه قبل", short: "ماه قبل" };
}

function baselineChip(key: string | undefined) {
  if (!key) return undefined;
  if (key.endsWith("PREVIOUS_MONTH")) return "مبنا: ماه قبل";
  if (key.endsWith("SAME_MONTH_PREVIOUS_YEAR")) return "مبنا: ماه مشابه سال قبل";
  if (key.endsWith("AVERAGE_PREVIOUS_12_MONTHS")) return "مبنا: میانگین ۱۲ ماه قبل";
  return undefined;
}

function salesGrowthTitle(table: ScannerTable, baselineKey: string | undefined) {
  const target = table.salesGrowthMetadata?.targetCommonPeriod;
  if (!target) return undefined;
  const month = jalaliPeriod(target);
  const first = table.rows[0]?.salesGrowthMetadata;
  if (baselineKey?.endsWith("AVERAGE_PREVIOUS_12_MONTHS"))
    return `بیشترین رشد فروش ${month} نسبت به میانگین ۱۲ ماه قبل`;
  if (baselineKey?.endsWith("SAME_MONTH_PREVIOUS_YEAR"))
    return `بیشترین رشد فروش ${month} نسبت به ${first?.baselinePeriod ? jalaliPeriod(first.baselinePeriod) : "ماه مشابه سال قبل"}`;
  return `بیشترین رشد فروش ${month} نسبت به ${first?.baselinePeriod ? jalaliPeriod(first.baselinePeriod, false) : "ماه قبل"}`;
}

export function buildScreenerTableModel(
  table: ScannerTable,
  options: { filters?: Array<{ label: string; value: string }>; unitNote?: string } = {},
): ScreenerTableModel {
  const isSalesGrowth = Boolean(table.salesGrowthMetadata);
  const dataColumns = table.columns.filter((column) => {
    const key = column.identifier.toUpperCase();
    return !SYMBOL_KEYS.has(key) && !COMPANY_KEYS.has(key);
  });
  const headlineColumn = isSalesGrowth
    ? (dataColumns.find((column) => GROWTH_PERCENT_KEYS.has(column.identifier.toUpperCase())) ??
      dataColumns.find((column) => column.identifier.toUpperCase() === GROWTH_MULTIPLE_KEY))
    : undefined;
  const shownColumns = dataColumns.filter((column) => column !== headlineColumn);
  const baselineKey = shownColumns
    .map((column) => column.identifier.toUpperCase())
    .find((key) => key.startsWith("MONTHLY_SALES_BASELINE_"));
  const firstRow = table.rows[0];
  const currentMonth = isSalesGrowth
    ? jalaliPeriod(
        firstRow?.salesGrowthMetadata?.currentPeriod ??
          table.salesGrowthMetadata?.targetCommonPeriod,
        false,
      )
    : "";

  const columns: ScreenerColumnModel[] = shownColumns.map((column) => {
    const key = column.identifier.toUpperCase();
    if (isSalesGrowth && key === "MONTHLY_SALES" && currentMonth)
      return {
        key: column.identifier,
        label: `فروش ${currentMonth}`,
        shortLabel: currentMonth,
        emphasis: "strong",
      };
    if (isSalesGrowth && key.startsWith("MONTHLY_SALES_BASELINE_")) {
      const { label, short } = baselineLabel(key, firstRow);
      return { key: column.identifier, label, shortLabel: short, emphasis: "muted" };
    }
    if (key === GROWTH_MULTIPLE_KEY) return { key: column.identifier, label: "نسبت فروش" };
    return { key: column.identifier, label: columnLabel(column) };
  });
  // F204 expression screen: the values behind the expression become the columns when the table has none of its own.
  const expressionNames =
    columns.length === 0 ? expressionValueNames(table).slice(0, MAX_DATA_COLUMNS) : [];
  for (const name of expressionNames)
    columns.push({ key: `${EXPRESSION_KEY_PREFIX}${name}`, label: expressionLabel(name) });
  const visible = columns.slice(0, MAX_DATA_COLUMNS);
  const overflow = columns.slice(MAX_DATA_COLUMNS);

  const growthValues = headlineColumn
    ? table.rows
        .map((row) => row.cells[headlineColumn.identifier]?.value)
        .filter((v): v is number => typeof v === "number")
    : [];
  const maxGrowth = Math.max(1, ...growthValues.map((value) => Math.abs(value)));

  const rows: ScreenerRowModel[] = table.rows.map((row, index) => {
    const values: Record<string, ScreenerValue | undefined> = {};
    for (const name of expressionNames) {
      const value = expressionValueOf(row, name);
      values[`${EXPRESSION_KEY_PREFIX}${name}`] =
        value === undefined
          ? undefined
          : name.endsWith("_pct")
            ? { text: signedPercent(value), tone: toneOf(value), ltr: true }
            : { text: compactNumber(value) };
    }
    for (const column of columns) {
      if (column.key.startsWith(EXPRESSION_KEY_PREFIX)) continue;
      const key = column.key.toUpperCase();
      const cell = row.cells[column.key];
      if (
        isSalesGrowth &&
        key.startsWith("MONTHLY_SALES") &&
        key !== GROWTH_MULTIPLE_KEY &&
        typeof cell?.value === "number"
      ) {
        values[column.key] = { text: billionToman(cell.value), muted: column.emphasis === "muted" };
      } else if (key === GROWTH_MULTIPLE_KEY && typeof cell?.value === "number") {
        values[column.key] = {
          text: `${formatNumber(cell.value, { maximumFractionDigits: 1 })} برابر`,
        };
      } else {
        values[column.key] = genericValue(cell, key);
      }
    }
    let headline: ScreenerHeadline | undefined;
    const headlineCell = headlineColumn ? row.cells[headlineColumn.identifier] : undefined;
    if (headlineColumn && typeof headlineCell?.value === "number") {
      const value = headlineCell.value;
      const isMultiple = headlineColumn.identifier.toUpperCase() === GROWTH_MULTIPLE_KEY;
      headline = isMultiple
        ? {
            text: `${formatNumber(value, { maximumFractionDigits: 1 })} برابر`,
            tone: value >= 1 ? "up" : "down",
          }
        : {
            text: signedPercent(value, false),
            tone: toneOf(value),
            bar: Math.log10(1 + Math.abs(value)) / Math.log10(1 + maxGrowth),
          };
    }
    const extraParts = [
      ...overflow.map((column) => {
        const value = values[column.key];
        return value ? `${column.label} ${value.text}` : undefined;
      }),
      expressionNames.length === 0 ? expressionValues(row) : undefined,
    ].filter(Boolean);
    const company = row.companyName?.trim();
    return {
      key: `${row.symbolCode || "row"}-${index}`,
      symbol: row.symbolCode || toPersianNumerals(String(row.cells.SYMBOL?.formattedValue ?? "—")),
      company:
        company && normalizeName(company) !== normalizeName(row.symbolCode) ? company : undefined,
      values,
      headline,
      extra: extraParts.length ? extraParts.join(" · ") : undefined,
      warning:
        headlineColumn && headlineCell?.value === undefined ? "داده در دسترس نیست" : undefined,
    };
  });

  const chips: ScreenerChip[] = (options.filters ?? []).map((filter) => ({
    label: `${filter.label}: ${toPersianNumerals(filter.value)}`,
    tone: "filter",
  }));
  const notes: string[] = [];
  const metadata = table.salesGrowthMetadata;
  if (metadata) {
    const basis = baselineChip(baselineKey);
    if (basis) chips.push({ label: basis });
    if (metadata.coverageDenominator > 0)
      chips.push({
        label: "پوشش",
        coverage: { have: metadata.coverageNumerator, of: metadata.coverageDenominator },
      });
    if (metadata.selectionStatus === "Partial")
      chips.push({ label: "گزارش‌های این ماه هنوز کامل نیست", tone: "warn" });
    if (metadata.selectionStatus === "Unavailable")
      chips.push({ label: "داده این ماه در دسترس نیست", tone: "warn" });
    if (metadata.mixedPeriods) chips.push({ label: "دوره‌های ترکیبی", tone: "warn" });
  }
  notes.push(...table.missingDataWarnings);
  if (table.rows.length === 0) notes.push("داده‌ای برای نمایش وجود ندارد.");

  return {
    title: isSalesGrowth ? salesGrowthTitle(table, baselineKey) : undefined,
    subtitle: isSalesGrowth ? "بر پایهٔ گزارش‌های ماهانهٔ کدال · مرتب از بیشترین رشد" : undefined,
    chips,
    columns: visible,
    headlineLabel: headlineColumn
      ? headlineColumn.identifier.toUpperCase() === GROWTH_MULTIPLE_KEY
        ? "نسبت فروش"
        : "رشد"
      : undefined,
    rows,
    unitNote: isSalesGrowth ? "ارقام فروش به میلیارد تومان" : options.unitNote,
    notes,
    isSalesGrowth,
    total: table.executionFacts.matchingSymbolCount || table.rows.length,
  };
}

function normalizeName(value: string) {
  return value
    .replace(/[\s‌‏‎]/g, "")
    .replace(/ي/g, "ی")
    .replace(/ك/g, "ک");
}
