/**
 * Feature 215 C1: catalog of the chart's indicators (design §6, user story "First indicator set").
 * Each entry names the indicator in Persian and English, its parameters with bounds, its lines with default colours,
 * whether it sits on the price pane or in its own pane, whether it needs volume (an index has none), and how many bars
 * it needs before its first point (warm-up points are null and are not drawn).
 */
import * as ind from "./indicators";
import type { IndicatorInput, IndicatorLines, MaKind, PivotPeriod } from "./indicators";

export type Placement = "overlay" | "pane";
export type LineStyle = "line" | "dashed" | "histogram" | "step";

export interface ParamSpec {
  key: string;
  labelFa: string;
  default: number;
  min: number;
  max: number;
  step?: number;
}

export interface LineSpec {
  key: string;
  labelFa: string;
  color: string;
  style?: LineStyle;
  /** Drawn only when true (e.g. the undisplaced Ichimoku spans stay hidden). */
  hidden?: boolean;
}

export type Params = Record<string, number>;

export interface IndicatorSpec {
  id: IndicatorId;
  nameFa: string;
  nameEn: string;
  placement: Placement;
  params: ParamSpec[];
  lines: LineSpec[];
  needsVolume?: boolean;
  /** Horizontal guide levels for a pane (e.g. RSI 30/70). */
  levels?: number[];
  /** Bars before the first value with the given parameters. */
  minimumBars: (params: Params) => number;
  compute: (input: IndicatorInput, params: Params) => IndicatorLines;
}

export type IndicatorId =
  | "volume"
  | "sma"
  | "ema"
  | "wma"
  | "hma"
  | "vwma"
  | "bollinger"
  | "ichimoku"
  | "supertrend"
  | "pivotsDaily"
  | "pivotsWeekly"
  | "pivotsMonthly"
  | "rsi"
  | "macd"
  | "stochastic"
  | "stochRsi"
  | "cci"
  | "adx"
  | "williamsR"
  | "mfi"
  | "obv"
  | "atr"
  | "momentum"
  | "ao"
  | "rvol";

const period = (fallback: number, max = 500): ParamSpec => ({
  key: "period",
  labelFa: "دوره",
  default: fallback,
  min: 1,
  max,
});

function ma(
  id: MaKind,
  nameFa: string,
  nameEn: string,
  color: string,
  fallback: number,
): IndicatorSpec {
  return {
    id,
    nameFa,
    nameEn,
    placement: "overlay",
    params: [{ ...period(fallback), min: id === "hma" ? 2 : 1 }],
    lines: [{ key: "ma", labelFa: nameFa, color }],
    needsVolume: id === "vwma",
    minimumBars: (p) => (id === "hma" ? p.period + Math.floor(Math.sqrt(p.period)) - 1 : p.period),
    compute: (input, p) => ind.movingAverage(input, id, p.period),
  };
}

const pivotLines: LineSpec[] = [
  { key: "p", labelFa: "P", color: "#8d6e63", style: "step" },
  { key: "r1", labelFa: "R1", color: "#e53935", style: "step" },
  { key: "r2", labelFa: "R2", color: "#e53935", style: "step" },
  { key: "r3", labelFa: "R3", color: "#e53935", style: "step" },
  { key: "s1", labelFa: "S1", color: "#43a047", style: "step" },
  { key: "s2", labelFa: "S2", color: "#43a047", style: "step" },
  { key: "s3", labelFa: "S3", color: "#43a047", style: "step" },
];

function pivots(
  id: IndicatorId,
  which: PivotPeriod,
  nameFa: string,
  nameEn: string,
): IndicatorSpec {
  return {
    id,
    nameFa,
    nameEn,
    placement: "overlay",
    params: [],
    lines: pivotLines,
    minimumBars: () => 2,
    compute: (input) => ind.pivotsClassic(input, which),
  };
}

export const INDICATORS: readonly IndicatorSpec[] = [
  {
    id: "volume",
    nameFa: "حجم",
    nameEn: "Volume",
    placement: "pane",
    params: [],
    lines: [{ key: "volume", labelFa: "حجم", color: "#90a4ae", style: "histogram" }],
    needsVolume: true,
    minimumBars: () => 1,
    compute: (input) => ind.volume(input),
  },
  ma("sma", "میانگین ساده", "SMA", "#1e88e5", 20),
  ma("ema", "میانگین نمایی", "EMA", "#fb8c00", 20),
  ma("wma", "میانگین وزنی", "WMA", "#8e24aa", 20),
  ma("hma", "میانگین هال", "Hull MA", "#00897b", 9),
  ma("vwma", "میانگین وزنی با حجم", "VWMA", "#6d4c41", 20),
  {
    id: "bollinger",
    nameFa: "باند بولینگر",
    nameEn: "Bollinger Bands",
    placement: "overlay",
    params: [
      period(20),
      { key: "multiplier", labelFa: "ضریب", default: 2, min: 0.5, max: 5, step: 0.1 },
    ],
    lines: [
      { key: "upper", labelFa: "باند بالا", color: "#5c6bc0" },
      { key: "middle", labelFa: "میانه", color: "#ef6c00" },
      { key: "lower", labelFa: "باند پایین", color: "#5c6bc0" },
    ],
    minimumBars: (p) => p.period,
    compute: (input, p) => ind.bollinger(input, p.period, p.multiplier),
  },
  {
    id: "ichimoku",
    nameFa: "ابر ایچیموکو",
    nameEn: "Ichimoku Cloud",
    placement: "overlay",
    params: [
      { key: "conversion", labelFa: "تنکان", default: 9, min: 1, max: 100 },
      { key: "base", labelFa: "کیجون", default: 26, min: 1, max: 200 },
      { key: "spanB", labelFa: "سنکو B", default: 52, min: 1, max: 300 },
      { key: "displacement", labelFa: "جابه‌جایی", default: 26, min: 1, max: 100 },
    ],
    lines: [
      { key: "conversion", labelFa: "تنکان‌سن", color: "#1e88e5" },
      { key: "base", labelFa: "کیجون‌سن", color: "#c62828" },
      { key: "spanAShifted", labelFa: "سنکو A", color: "#43a047" },
      { key: "spanBShifted", labelFa: "سنکو B", color: "#e53935" },
      { key: "lagging", labelFa: "چیکو", color: "#7b1fa2" },
    ],
    minimumBars: (p) => Math.max(p.conversion, p.base, p.spanB),
    compute: (input, p) => ind.ichimoku(input, p.conversion, p.base, p.spanB, p.displacement),
  },
  {
    id: "supertrend",
    nameFa: "سوپرترند",
    nameEn: "Supertrend",
    placement: "overlay",
    params: [
      { key: "atrPeriod", labelFa: "دوره ATR", default: 10, min: 1, max: 100 },
      { key: "factor", labelFa: "ضریب", default: 3, min: 0.5, max: 10, step: 0.1 },
    ],
    lines: [{ key: "line", labelFa: "سوپرترند", color: "#00897b" }],
    minimumBars: (p) => p.atrPeriod,
    compute: (input, p) => ind.supertrend(input, p.atrPeriod, p.factor),
  },
  pivots("pivotsDaily", "daily", "سطوح محاسباتی روزانه", "Pivot Points (daily)"),
  pivots("pivotsWeekly", "weekly", "سطوح محاسباتی هفتگی", "Pivot Points (weekly)"),
  pivots("pivotsMonthly", "monthly", "سطوح محاسباتی ماهانه", "Pivot Points (monthly)"),
  {
    id: "rsi",
    nameFa: "شاخص قدرت نسبی",
    nameEn: "RSI",
    placement: "pane",
    params: [period(14, 200)],
    lines: [{ key: "rsi", labelFa: "RSI", color: "#7e57c2" }],
    levels: [30, 50, 70],
    minimumBars: (p) => p.period + 1,
    compute: (input, p) => ind.rsi(input, p.period),
  },
  {
    id: "macd",
    nameFa: "مکدی",
    nameEn: "MACD",
    placement: "pane",
    params: [
      { key: "fast", labelFa: "سریع", default: 12, min: 1, max: 200 },
      { key: "slow", labelFa: "کند", default: 26, min: 1, max: 300 },
      { key: "signal", labelFa: "سیگنال", default: 9, min: 1, max: 100 },
    ],
    lines: [
      { key: "histogram", labelFa: "هیستوگرام", color: "#90a4ae", style: "histogram" },
      { key: "macd", labelFa: "مکدی", color: "#1e88e5" },
      { key: "signal", labelFa: "سیگنال", color: "#fb8c00" },
    ],
    levels: [0],
    minimumBars: (p) => Math.max(p.fast, p.slow) + p.signal - 1,
    compute: (input, p) => ind.macd(input, p.fast, p.slow, p.signal),
  },
  {
    id: "stochastic",
    nameFa: "استوکستیک",
    nameEn: "Stochastic",
    placement: "pane",
    params: [
      period(14, 200),
      { key: "smoothK", labelFa: "هموارسازی K", default: 3, min: 1, max: 50 },
      { key: "smoothD", labelFa: "هموارسازی D", default: 3, min: 1, max: 50 },
    ],
    lines: [
      { key: "k", labelFa: "%K", color: "#1e88e5" },
      { key: "d", labelFa: "%D", color: "#fb8c00" },
    ],
    levels: [20, 80],
    minimumBars: (p) => p.period + p.smoothK + p.smoothD - 2,
    compute: (input, p) => ind.stochastic(input, p.period, p.smoothK, p.smoothD),
  },
  {
    id: "stochRsi",
    nameFa: "استوکستیک RSI",
    nameEn: "Stochastic RSI",
    placement: "pane",
    params: [
      { key: "rsiPeriod", labelFa: "دوره RSI", default: 14, min: 1, max: 200 },
      { key: "stochPeriod", labelFa: "دوره استوکستیک", default: 14, min: 1, max: 200 },
      { key: "smoothK", labelFa: "هموارسازی K", default: 3, min: 1, max: 50 },
      { key: "smoothD", labelFa: "هموارسازی D", default: 3, min: 1, max: 50 },
    ],
    lines: [
      { key: "k", labelFa: "%K", color: "#1e88e5" },
      { key: "d", labelFa: "%D", color: "#fb8c00" },
    ],
    levels: [20, 80],
    minimumBars: (p) => p.rsiPeriod + p.stochPeriod + p.smoothK + p.smoothD - 2,
    compute: (input, p) => ind.stochRsi(input, p.rsiPeriod, p.stochPeriod, p.smoothK, p.smoothD),
  },
  {
    id: "cci",
    nameFa: "شاخص کانال کالا",
    nameEn: "CCI",
    placement: "pane",
    params: [period(20, 200)],
    lines: [{ key: "cci", labelFa: "CCI", color: "#00838f" }],
    levels: [-100, 0, 100],
    minimumBars: (p) => p.period,
    compute: (input, p) => ind.cci(input, p.period),
  },
  {
    id: "adx",
    nameFa: "ADX و DMI",
    nameEn: "ADX / DMI",
    placement: "pane",
    params: [period(14, 100)],
    lines: [
      { key: "adx", labelFa: "ADX", color: "#e53935" },
      { key: "plusDi", labelFa: "+DI", color: "#43a047" },
      { key: "minusDi", labelFa: "−DI", color: "#fb8c00" },
    ],
    levels: [20],
    minimumBars: (p) => 2 * p.period,
    compute: (input, p) => ind.adx(input, p.period),
  },
  {
    id: "williamsR",
    nameFa: "ویلیامز ‎%R",
    nameEn: "Williams %R",
    placement: "pane",
    params: [period(14, 200)],
    lines: [{ key: "williamsR", labelFa: "%R", color: "#6a1b9a" }],
    levels: [-80, -20],
    minimumBars: (p) => p.period,
    compute: (input, p) => ind.williamsR(input, p.period),
  },
  {
    id: "mfi",
    nameFa: "شاخص جریان پول",
    nameEn: "MFI",
    placement: "pane",
    params: [period(14, 200)],
    lines: [{ key: "mfi", labelFa: "MFI", color: "#2e7d32" }],
    levels: [20, 80],
    needsVolume: true,
    minimumBars: (p) => p.period + 1,
    compute: (input, p) => ind.mfi(input, p.period),
  },
  {
    id: "obv",
    nameFa: "حجم تعادلی",
    nameEn: "OBV",
    placement: "pane",
    params: [],
    lines: [{ key: "obv", labelFa: "OBV", color: "#3949ab" }],
    needsVolume: true,
    minimumBars: () => 1,
    compute: (input) => ind.obv(input),
  },
  {
    id: "atr",
    nameFa: "میانگین دامنهٔ واقعی",
    nameEn: "ATR",
    placement: "pane",
    params: [period(14, 200)],
    lines: [{ key: "atr", labelFa: "ATR", color: "#d81b60" }],
    minimumBars: (p) => p.period,
    compute: (input, p) => ind.atr(input, p.period),
  },
  {
    id: "momentum",
    nameFa: "مومنتوم",
    nameEn: "Momentum",
    placement: "pane",
    params: [period(10, 200)],
    lines: [{ key: "momentum", labelFa: "مومنتوم", color: "#0277bd" }],
    levels: [0],
    minimumBars: (p) => p.period + 1,
    compute: (input, p) => ind.momentum(input, p.period),
  },
  {
    id: "ao",
    nameFa: "اسیلاتور شگفت‌انگیز",
    nameEn: "Awesome Oscillator",
    placement: "pane",
    params: [
      { key: "fast", labelFa: "سریع", default: 5, min: 1, max: 100 },
      { key: "slow", labelFa: "کند", default: 34, min: 1, max: 200 },
    ],
    lines: [{ key: "ao", labelFa: "AO", color: "#26a69a", style: "histogram" }],
    levels: [0],
    minimumBars: (p) => Math.max(p.fast, p.slow),
    compute: (input, p) => ind.awesomeOscillator(input, p.fast, p.slow),
  },
  {
    id: "rvol",
    nameFa: "حجم نسبی",
    nameEn: "Relative Volume",
    placement: "pane",
    params: [period(20, 200)],
    lines: [{ key: "rvol", labelFa: "RVOL", color: "#f9a825", style: "histogram" }],
    levels: [1, 2],
    needsVolume: true,
    minimumBars: (p) => p.period + 1,
    compute: (input, p) => ind.rvol(input, p.period),
  },
];

const byId = new Map(INDICATORS.map((spec) => [spec.id, spec]));

export function indicatorSpec(id: IndicatorId): IndicatorSpec {
  const spec = byId.get(id);
  if (!spec) throw new Error(`Unknown indicator ${id}`);
  return spec;
}

export function isIndicatorId(value: string): value is IndicatorId {
  return byId.has(value as IndicatorId);
}

export function defaultParams(spec: IndicatorSpec): Params {
  return Object.fromEntries(spec.params.map((param) => [param.key, param.default]));
}

/** Fills missing parameters with defaults and clamps out-of-range ones (stored choices may be stale or edited). */
export function normalizeParams(spec: IndicatorSpec, params: Partial<Params> | undefined): Params {
  return Object.fromEntries(
    spec.params.map((param) => {
      const raw = params?.[param.key];
      const value = typeof raw === "number" && Number.isFinite(raw) ? raw : param.default;
      const clamped = Math.min(param.max, Math.max(param.min, value));
      return [param.key, param.step ? clamped : Math.round(clamped)];
    }),
  );
}

/** Indicators that can be offered for a series: volume-based ones are hidden for an index. */
export function availableIndicators(hasVolume: boolean): IndicatorSpec[] {
  return INDICATORS.filter((spec) => hasVolume || !spec.needsVolume);
}

/** Maximum simultaneous indicator panes (design §6): 5 on a phone, 8 on a desktop. */
export const MAX_PANES = { phone: 5, desktop: 8 } as const;
