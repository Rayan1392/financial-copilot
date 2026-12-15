import { formatNumber, toPersianDigits } from "@/lib/format/persian";
import { formatTehranDate } from "@/lib/chat/valuation-gauges";

/*
 * Feature 199 phase 1 D2: the technical overview card of one symbol (three gauges per timeframe, supplementary
 * indicators, monthly Classic pivots, recent crossings, data notes). The server computes every value and label from
 * stored snapshots; this module validates the payload and words it. An unknown shape gives null, and the chat then
 * shows the text answer.
 */

export type TechnicalLabel =
  | "StrongNegative"
  | "Negative"
  | "Neutral"
  | "Positive"
  | "StrongPositive";

export interface TechnicalGauge {
  value: number | null;
  label: TechnicalLabel | null;
  showNeedle: boolean;
  present: number;
  applicable: number;
  negative: number;
  neutral: number;
  positive: number;
}

export interface TechnicalIndicator {
  code: string;
  value: number | null;
  state: string;
  direction: number | null;
  since: string | null;
}

export interface TechnicalTimeframe {
  timeframe: "Daily" | "Weekly";
  tradingDate: string;
  summary: TechnicalGauge;
  oscillators: TechnicalGauge;
  movingAverages: TechnicalGauge;
  indicators: TechnicalIndicator[];
  distanceToSma200Percent: number | null;
}

export interface TechnicalPivotSet {
  kind: string;
  period: string;
  levels: { name: string; value: number }[];
}

export interface TechnicalCrossing {
  signalType: string;
  timeframe: string;
  direction: "Up" | "Down";
  occurredOn: string;
  confirmedOn: string | null;
  state: "Confirmed" | "Pending" | "Failed";
  distancePercent: number;
}

export interface TechnicalNote {
  code: string;
  textFa: string;
}

/** D5: the latest traded price now, beside the closed-day close the gauges use. */
export interface TechnicalLivePrice {
  price: number;
  changePercent: number;
  tradingDate: string;
  live: boolean;
}

export interface TechnicalOverviewCard {
  symbol: string;
  name: string;
  tradingDate: string;
  basis: string;
  close: number | null;
  changePercent: number | null;
  timeframes: TechnicalTimeframe[];
  pivots: TechnicalPivotSet[];
  recentCrossings: TechnicalCrossing[];
  notes: TechnicalNote[];
  eligible: boolean;
  disclaimer: string;
  livePrice: TechnicalLivePrice | null;
}

const LABELS: readonly TechnicalLabel[] = [
  "StrongNegative",
  "Negative",
  "Neutral",
  "Positive",
  "StrongPositive",
];

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isString = (value: unknown): value is string => typeof value === "string";
const nullableNumber = (value: unknown): number | null => (isNumber(value) ? value : null);
const nullableString = (value: unknown): string | null => (isString(value) ? value : null);
const count = (value: unknown): number => (isNumber(value) ? value : 0);

function parseGauge(value: unknown): TechnicalGauge | null {
  if (!isRecord(value) || typeof value.showNeedle !== "boolean") return null;
  const label = LABELS.find((item) => item === value.label) ?? null;
  return {
    value: nullableNumber(value.value),
    label,
    showNeedle: value.showNeedle && label !== null && isNumber(value.value),
    present: count(value.present),
    applicable: count(value.applicable),
    negative: count(value.negative),
    neutral: count(value.neutral),
    positive: count(value.positive),
  };
}

function parseTimeframe(value: unknown): TechnicalTimeframe | null {
  if (!isRecord(value) || (value.timeframe !== "Daily" && value.timeframe !== "Weekly"))
    return null;
  if (!isString(value.tradingDate)) return null;
  const summary = parseGauge(value.summary);
  const oscillators = parseGauge(value.oscillators);
  const movingAverages = parseGauge(value.movingAverages);
  if (!summary || !oscillators || !movingAverages) return null;
  const indicators = Array.isArray(value.indicators)
    ? value.indicators.filter(isRecord).flatMap((item) =>
        isString(item.code)
          ? [
              {
                code: item.code,
                value: nullableNumber(item.value),
                state: isString(item.state) ? item.state : "",
                direction: nullableNumber(item.direction),
                since: nullableString(item.since),
              },
            ]
          : [],
      )
    : [];
  return {
    timeframe: value.timeframe,
    tradingDate: value.tradingDate,
    summary,
    oscillators,
    movingAverages,
    indicators,
    distanceToSma200Percent: nullableNumber(value.distanceToSma200Percent),
  };
}

function parsePivot(value: unknown): TechnicalPivotSet | null {
  if (!isRecord(value) || !isString(value.kind) || !isString(value.period)) return null;
  const levels = Array.isArray(value.levels)
    ? value.levels
        .filter(isRecord)
        .flatMap((level) =>
          isString(level.name) && isNumber(level.value)
            ? [{ name: level.name, value: level.value }]
            : [],
        )
    : [];
  return { kind: value.kind, period: value.period, levels };
}

function parseCrossing(value: unknown): TechnicalCrossing | null {
  if (
    !isRecord(value) ||
    !isString(value.signalType) ||
    !isString(value.timeframe) ||
    (value.direction !== "Up" && value.direction !== "Down") ||
    !isString(value.occurredOn)
  ) {
    return null;
  }
  const state =
    value.state === "Confirmed" || value.state === "Failed" ? value.state : ("Pending" as const);
  return {
    signalType: value.signalType,
    timeframe: value.timeframe,
    direction: value.direction,
    occurredOn: value.occurredOn,
    confirmedOn: nullableString(value.confirmedOn),
    state,
    distancePercent: nullableNumber(value.distancePercent) ?? 0,
  };
}

export function parseTechnicalOverviewCard(value: unknown): TechnicalOverviewCard | null {
  if (
    !isRecord(value) ||
    !isString(value.symbol) ||
    !isString(value.tradingDate) ||
    !isString(value.disclaimer) ||
    !Array.isArray(value.timeframes)
  ) {
    return null;
  }
  const timeframes = value.timeframes.map(parseTimeframe);
  if (timeframes.length === 0 || timeframes.some((frame) => frame === null)) return null;
  const list = <T>(items: unknown, parse: (item: unknown) => T | null): T[] =>
    Array.isArray(items) ? items.map(parse).filter((item): item is T => item !== null) : [];
  return {
    symbol: value.symbol,
    name: isString(value.name) ? value.name : value.symbol,
    tradingDate: value.tradingDate,
    basis: isString(value.basis) ? value.basis : "Close",
    close: nullableNumber(value.close),
    changePercent: nullableNumber(value.changePercent),
    timeframes: timeframes as TechnicalTimeframe[],
    pivots: list(value.pivots, parsePivot),
    recentCrossings: list(value.recentCrossings, parseCrossing),
    notes: list(value.notes, (item) =>
      isRecord(item) && isString(item.code) && isString(item.textFa)
        ? { code: item.code, textFa: item.textFa }
        : null,
    ),
    eligible: value.eligible !== false,
    livePrice:
      isRecord(value.livePrice) &&
      isNumber(value.livePrice.price) &&
      isNumber(value.livePrice.changePercent) &&
      isString(value.livePrice.tradingDate)
        ? {
            price: value.livePrice.price,
            changePercent: value.livePrice.changePercent,
            tradingDate: value.livePrice.tradingDate,
            live: value.livePrice.live === true,
          }
        : null,
    disclaimer: value.disclaimer,
  };
}

export const LABEL_FA: Record<TechnicalLabel, string> = {
  StrongNegative: "منفی قوی",
  Negative: "منفی",
  Neutral: "خنثی",
  Positive: "مثبت",
  StrongPositive: "مثبت قوی",
};

export const TIMEFRAME_FA: Record<string, string> = {
  Daily: "روزانه",
  Weekly: "هفتگی",
  Monthly: "ماهانه",
};

/** «۲۰۲۶-۱۲-۰۹» (a DateOnly) → «۱۴۰۵/۰۹/۱۸». */
export function shamsiDate(dateOnly: string): string {
  return formatTehranDate(`${dateOnly}T12:00:00Z`);
}

export function signedPercentText(percent: number): string {
  const rounded = Math.round(percent * 100) / 100;
  if (rounded === 0) return "۰٪";
  const magnitude = formatNumber(Math.abs(rounded), { maximumFractionDigits: 2 });
  return `${rounded > 0 ? "+" : "−"}${magnitude}٪`;
}

/** PRICE_X_SMA50 → «قیمت از SMA ۵۰»; EMA20_X_EMA50 → «EMA ۲۰ از EMA ۵۰». */
export function crossingText(crossing: TechnicalCrossing): string {
  const [first, second] = crossing.signalType.split("_X_");
  if (!first || !second) return crossing.signalType;
  const line = (code: string) => {
    const match = /^([A-Z]+)(\d+)$/.exec(code);
    return match ? `${match[1]} ${toPersianDigits(match[2])}` : code;
  };
  const subject = first === "PRICE" ? "قیمت" : line(first);
  const side = crossing.direction === "Up" ? "بالای" : "پایین";
  return `${subject} به ${side} ${line(second)} رفت`;
}

export const CROSSING_STATE_FA: Record<TechnicalCrossing["state"], string> = {
  Confirmed: "تأییدشده",
  Pending: "رخ داده، منتظر تأیید",
  Failed: "تأیید نشد",
};

/** One supplementary indicator chip: its title and value, or null when it has no value. */
export function indicatorChip(
  indicator: TechnicalIndicator,
): { title: string; value: string; tone?: "pos" | "neg" } | null {
  const value = indicator.value;
  switch (indicator.code) {
    case "ATR_PERCENT":
      return value === null
        ? null
        : { title: "ATR ۱۴", value: `${formatNumber(value, { maximumFractionDigits: 1 })}٪ قیمت` };
    case "MFI":
      return value === null
        ? null
        : { title: "MFI ۱۴", value: formatNumber(value, { maximumFractionDigits: 0 }) };
    case "RVOL":
      return value === null
        ? null
        : {
            title: "حجم نسبی (RVOL)",
            value: `${formatNumber(value, { maximumFractionDigits: 1 })}×`,
          };
    case "BB_BANDWIDTH":
      return value === null
        ? null
        : {
            title: "پهنای باند بولینگر",
            value: `${formatNumber(value, { maximumFractionDigits: 1 })}٪`,
          };
    case "SUPERTREND": {
      if (indicator.direction === null || indicator.direction === 0) return null;
      const since = indicator.since ? ` از ${shamsiDate(indicator.since).slice(5)}` : "";
      return indicator.direction > 0
        ? { title: "سوپرترند ۱۰/۳", value: `صعودی${since}`, tone: "pos" }
        : { title: "سوپرترند ۱۰/۳", value: `نزولی${since}`, tone: "neg" };
    }
    case "OBV_SLOPE20":
      if (indicator.direction === null) return null;
      return {
        title: "OBV",
        value:
          indicator.direction > 0
            ? "رو به بالا (۲۰ روز)"
            : indicator.direction < 0
              ? "رو به پایین (۲۰ روز)"
              : "بدون جهت (۲۰ روز)",
      };
    default:
      return null;
  }
}
