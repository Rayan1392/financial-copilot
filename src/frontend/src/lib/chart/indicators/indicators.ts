/**
 * Feature 215 C1: the chart's indicator set, computed in the browser from the bars the chart API returns.
 * Formulas follow the C# engine (`RatingEngine`, `EngineIndicators`, `Pivots`) and `tests/fixtures/technical-engine/reference.py`;
 * the golden parity test compares them at 1e-6.
 */
import * as ta from "./ta";
import type { Series } from "./ta";

export interface IndicatorInput {
  /** Gregorian ISO dates (yyyy-MM-dd), oldest first. */
  dates: readonly string[];
  /** Shamsi dates (yyyy/MM/dd) for the same bars; used for monthly pivots. */
  shamsiDates: readonly string[];
  open: readonly number[];
  high: readonly number[];
  low: readonly number[];
  close: readonly number[];
  /** Null for an index (no volume). */
  volume: readonly number[] | null;
}

export type IndicatorLines = Record<string, Series>;
export type MaKind = "sma" | "ema" | "wma" | "hma" | "vwma";

const hl2 = (input: IndicatorInput): Series =>
  input.high.map((high, i) => (high + input.low[i]) / 2);
const hlc3 = (input: IndicatorInput): Series =>
  input.high.map((high, i) => (high + input.low[i] + input.close[i]) / 3);

function requireVolume(input: IndicatorInput): readonly number[] {
  if (!input.volume) throw new Error("This indicator needs volume; an index has none.");
  return input.volume;
}

export function movingAverage(input: IndicatorInput, kind: MaKind, period: number): IndicatorLines {
  const close = ta.of(input.close);
  switch (kind) {
    case "sma":
      return { ma: ta.sma(close, period) };
    case "ema":
      return { ma: ta.ema(close, period) };
    case "wma":
      return { ma: ta.wma(close, period) };
    case "hma":
      return { ma: ta.hma(close, period) };
    case "vwma":
      return { ma: ta.vwma(close, ta.of(requireVolume(input)), period) };
  }
}

export function bollinger(input: IndicatorInput, period = 20, multiplier = 2): IndicatorLines {
  const close = ta.of(input.close);
  const middle = ta.sma(close, period);
  const deviation = ta.stdev(close, period);
  return {
    middle,
    upper: ta.combine(middle, deviation, (m, d) => m + multiplier * d),
    lower: ta.combine(middle, deviation, (m, d) => m - multiplier * d),
  };
}

const donchian = (input: IndicatorInput, length: number) =>
  ta.combine(ta.highest(input.high, length), ta.lowest(input.low, length), (a, b) => (a + b) / 2);

/**
 * Ichimoku. `conversion`, `base`, `spanB` are the engine's undisplaced values (golden-checked). For drawing, the cloud
 * (`spanAShifted`, `spanBShifted`) is moved forward by `displacement` bars and `lagging` is the close moved back, as on
 * TradingView; the cloud's projection beyond the newest bar is not drawn in C1.
 */
export function ichimoku(
  input: IndicatorInput,
  conversionPeriod = 9,
  basePeriod = 26,
  spanBPeriod = 52,
  displacement = 26,
): IndicatorLines {
  const conversion = donchian(input, conversionPeriod);
  const base = donchian(input, basePeriod);
  const spanB = donchian(input, spanBPeriod);
  const spanA = ta.combine(conversion, base, (a, b) => (a + b) / 2);
  const shift = (series: Series, by: number): Series =>
    series.map((_, i) => (i - by >= 0 && i - by < series.length ? series[i - by] : null));
  return {
    conversion,
    base,
    spanA,
    spanB,
    spanAShifted: shift(spanA, displacement - 1),
    spanBShifted: shift(spanB, displacement - 1),
    lagging: shift(ta.of(input.close), -(displacement - 1)),
  };
}

/** Pine `ta.supertrend(factor, atrPeriod)`: the line and its direction (+1 price above the line, −1 below). */
export function supertrend(input: IndicatorInput, atrPeriod = 10, factor = 3): IndicatorLines {
  const { high, low, close } = input;
  const atr = ta.rma(ta.trueRange(high, low, close), atrPeriod);
  const line: Series = new Array(close.length).fill(null);
  const direction: Series = new Array(close.length).fill(null);
  let upperPrev: number | null = null;
  let lowerPrev: number | null = null;
  let linePrev: number | null = null;
  for (let i = 0; i < close.length; i++) {
    const range = atr[i];
    if (range === null) continue;
    const median = (high[i] + low[i]) / 2;
    let upper = median + factor * range;
    let lower = median - factor * range;
    const previousClose = i > 0 ? close[i - 1] : close[i];
    if (lowerPrev !== null && !(lower > lowerPrev || previousClose < lowerPrev)) lower = lowerPrev;
    if (upperPrev !== null && !(upper < upperPrev || previousClose > upperPrev)) upper = upperPrev;
    let down: boolean;
    if (linePrev === null) down = true;
    else if (linePrev === upperPrev) down = !(close[i] > upper);
    else down = close[i] < lower;
    line[i] = down ? upper : lower;
    direction[i] = down ? -1 : 1;
    upperPrev = upper;
    lowerPrev = lower;
    linePrev = line[i];
  }
  return { line, direction };
}

export type PivotPeriod = "daily" | "weekly" | "monthly";

/** Saturday that starts the Tehran trading week of an ISO date. */
export function weekStart(isoDate: string): string {
  const date = new Date(`${isoDate}T00:00:00Z`);
  const sinceSaturday = (date.getUTCDay() + 1) % 7;
  date.setUTCDate(date.getUTCDate() - sinceSaturday);
  return date.toISOString().slice(0, 10);
}

/**
 * Classic pivot levels ("Pivot Points Standard") drawn as steps: every bar shows the levels computed from the previous
 * complete period (session, Saturday week, Shamsi month), the same formulas as the engine's `Pivots.Levels`.
 */
export function pivotsClassic(
  input: IndicatorInput,
  period: PivotPeriod = "monthly",
): IndicatorLines {
  const key = (i: number) =>
    period === "daily"
      ? input.dates[i]
      : period === "weekly"
        ? weekStart(input.dates[i])
        : input.shamsiDates[i].slice(0, 7);
  const names = ["p", "r1", "s1", "r2", "s2", "r3", "s3"] as const;
  const lines: IndicatorLines = Object.fromEntries(
    names.map((name) => [name, new Array(input.close.length).fill(null)]),
  );
  let previous: [number, number, number] | null = null; // high, low, close of the previous complete period
  let current: [number, number, number] | null = null;
  let currentKey: string | null = null;
  for (let i = 0; i < input.close.length; i++) {
    const k = key(i);
    if (k !== currentKey) {
      previous = current;
      current = [input.high[i], input.low[i], input.close[i]];
      currentKey = k;
    } else if (current) {
      current = [
        Math.max(current[0], input.high[i]),
        Math.min(current[1], input.low[i]),
        input.close[i],
      ];
    }
    if (!previous) continue;
    const [high, low, close] = previous;
    const p = (high + low + close) / 3;
    const range = high - low;
    const levels = [
      p,
      2 * p - low,
      2 * p - high,
      p + range,
      p - range,
      p + 2 * range,
      p - 2 * range,
    ];
    names.forEach((name, n) => (lines[name][i] = levels[n]));
  }
  return lines;
}

export const rsi = (input: IndicatorInput, period = 14): IndicatorLines => ({
  rsi: ta.rsi(ta.of(input.close), period),
});

export function macd(
  input: IndicatorInput,
  fast = 12,
  slow = 26,
  signalPeriod = 9,
): IndicatorLines {
  const close = ta.of(input.close);
  const line = ta.combine(ta.ema(close, fast), ta.ema(close, slow), (a, b) => a - b);
  const signal = ta.ema(line, signalPeriod);
  return { macd: line, signal, histogram: ta.combine(line, signal, (a, b) => a - b) };
}

export function stochastic(
  input: IndicatorInput,
  period = 14,
  smoothK = 3,
  smoothD = 3,
): IndicatorLines {
  const k = ta.sma(ta.stoch(ta.of(input.close), input.high, input.low, period), smoothK);
  return { k, d: ta.sma(k, smoothD) };
}

export function stochRsi(
  input: IndicatorInput,
  rsiPeriod = 14,
  stochPeriod = 14,
  smoothK = 3,
  smoothD = 3,
): IndicatorLines {
  const r = ta.rsi(ta.of(input.close), rsiPeriod);
  const k = ta.sma(ta.stoch(r, r, r, stochPeriod), smoothK);
  return { k, d: ta.sma(k, smoothD) };
}

/** CCI on hlc3: (tp − SMA)/(0.015·mean deviation); null where the deviation is 0. */
export function cci(input: IndicatorInput, period = 20): IndicatorLines {
  const tp = hlc3(input);
  const mean = ta.sma(tp, period);
  const deviation = ta.dev(tp, period);
  const value = tp.map((t, i) => {
    const m = mean[i];
    const d = deviation[i];
    return t === null || m === null || d === null || d === 0 ? null : (t - m) / (0.015 * d);
  });
  return { cci: value };
}

/** ADX and DMI (Wilder): +DI, −DI and ADX. */
export function adx(input: IndicatorInput, period = 14): IndicatorLines {
  const { high, low, close } = input;
  const n = close.length;
  const plusDm: Series = new Array(n).fill(null);
  const minusDm: Series = new Array(n).fill(null);
  const range: Series = new Array(n).fill(null);
  for (let i = 1; i < n; i++) {
    const up = high[i] - high[i - 1];
    const down = low[i - 1] - low[i];
    plusDm[i] = up > down && up > 0 ? up : 0;
    minusDm[i] = down > up && down > 0 ? down : 0;
    range[i] = Math.max(
      high[i] - low[i],
      Math.abs(high[i] - close[i - 1]),
      Math.abs(low[i] - close[i - 1]),
    );
  }
  const atr = ta.rma(range, period);
  const plus = ta.combine(ta.rma(plusDm, period), atr, (a, b) => (b === 0 ? 0 : (100 * a) / b));
  const minus = ta.combine(ta.rma(minusDm, period), atr, (a, b) => (b === 0 ? 0 : (100 * a) / b));
  const dx = ta.combine(plus, minus, (p, m) => (p + m === 0 ? 0 : Math.abs(p - m) / (p + m)));
  return { adx: ta.map(ta.rma(dx, period), (x) => 100 * x), plusDi: plus, minusDi: minus };
}

export function williamsR(input: IndicatorInput, period = 14): IndicatorLines {
  const top = ta.highest(input.high, period);
  const bottom = ta.lowest(input.low, period);
  return {
    williamsR: input.close.map((c, i) => {
      const a = top[i];
      const b = bottom[i];
      return a === null || b === null || a === b ? null : (-100 * (a - c)) / (a - b);
    }),
  };
}

export function mfi(input: IndicatorInput, period = 14): IndicatorLines {
  const volume = requireVolume(input);
  const n = input.close.length;
  const positive: Series = new Array(n).fill(null);
  const negative: Series = new Array(n).fill(null);
  const tp = hlc3(input) as number[];
  for (let i = 1; i < n; i++) {
    const flow = tp[i] * volume[i];
    positive[i] = tp[i] > tp[i - 1] ? flow : 0;
    negative[i] = tp[i] < tp[i - 1] ? flow : 0;
  }
  return {
    mfi: ta.combine(ta.sma(positive, period), ta.sma(negative, period), (gain, loss) =>
      loss === 0 ? 100 : gain === 0 ? 0 : 100 - 100 / (1 + gain / loss),
    ),
  };
}

export function obv(input: IndicatorInput): IndicatorLines {
  const volume = requireVolume(input);
  let total = 0;
  return {
    obv: input.close.map((c, i) => {
      if (i > 0) total += Math.sign(c - input.close[i - 1]) * volume[i];
      return total;
    }),
  };
}

export const atr = (input: IndicatorInput, period = 14): IndicatorLines => ({
  atr: ta.rma(ta.trueRange(input.high, input.low, input.close), period),
});

export const momentum = (input: IndicatorInput, period = 10): IndicatorLines => ({
  momentum: ta.change(ta.of(input.close), period),
});

export function awesomeOscillator(input: IndicatorInput, fast = 5, slow = 34): IndicatorLines {
  const median = hl2(input);
  const ao = ta.combine(ta.sma(median, fast), ta.sma(median, slow), (a, b) => a - b);
  return { ao };
}

/** Relative volume: volume ÷ median volume of the `period` bars before; null when that median is 0. */
export function rvol(input: IndicatorInput, period = 20): IndicatorLines {
  const volume = requireVolume(input);
  return {
    rvol: volume.map((v, i) => {
      if (i < period) return null;
      const window = volume
        .slice(i - period, i)
        .slice()
        .sort((a, b) => a - b);
      const median =
        period % 2 === 1
          ? window[(period - 1) / 2]
          : (window[period / 2 - 1] + window[period / 2]) / 2;
      return median === 0 ? null : v / median;
    }),
  };
}

export const volume = (input: IndicatorInput): IndicatorLines => ({
  volume: ta.of(requireVolume(input)),
});
