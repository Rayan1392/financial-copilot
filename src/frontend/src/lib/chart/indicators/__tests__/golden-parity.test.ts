/**
 * Feature 215 C1 task 3.2: the browser indicators equal the C# engine. Both are held to the same golden file,
 * tests/fixtures/technical-engine/golden.json (written by reference.py; the C# side is TechnicalEngine199Tests).
 */
import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import * as ind from "../indicators";
import type { IndicatorInput, IndicatorLines } from "../indicators";
import {
  INDICATORS,
  availableIndicators,
  defaultParams,
  normalizeParams,
  indicatorSpec,
} from "../catalog";

interface Golden {
  dates: string[];
  open: number[];
  high: number[];
  low: number[];
  close: number[];
  volume: number[];
  checks: { index: number; values: Record<string, number | null> }[];
}

const here = dirname(fileURLToPath(import.meta.url));
const golden: Golden = JSON.parse(
  readFileSync(
    resolve(here, "../../../../../../../tests/fixtures/technical-engine/golden.json"),
    "utf8",
  ),
);

const input: IndicatorInput = {
  dates: golden.dates,
  shamsiDates: golden.dates.map(() => "1404/01/01"),
  open: golden.open,
  high: golden.high,
  low: golden.low,
  close: golden.close,
  volume: golden.volume,
};

const pick = (lines: IndicatorLines, key: string) => {
  const series = lines[key];
  if (!series) throw new Error(`missing line ${key}`);
  return series;
};

/** Golden value name → the browser series that must equal it. */
const cases: Record<string, () => (number | null)[]> = {
  Hull9: () => pick(ind.movingAverage(input, "hma", 9), "ma"),
  VWMA20: () => pick(ind.movingAverage(input, "vwma", 20), "ma"),
  "Ichimoku9-26-52": () => pick(ind.ichimoku(input), "base"),
  IchimokuConversion9: () => pick(ind.ichimoku(input), "conversion"),
  IchimokuSpanB52: () => pick(ind.ichimoku(input), "spanB"),
  RSI14: () => pick(ind.rsi(input), "rsi"),
  "Stochastic14-3-3": () => pick(ind.stochastic(input), "k"),
  StochasticD3: () => pick(ind.stochastic(input), "d"),
  CCI20: () => pick(ind.cci(input), "cci"),
  ADX14: () => pick(ind.adx(input), "adx"),
  PlusDI14: () => pick(ind.adx(input), "plusDi"),
  MinusDI14: () => pick(ind.adx(input), "minusDi"),
  AwesomeOscillator: () => pick(ind.awesomeOscillator(input), "ao"),
  Momentum10: () => pick(ind.momentum(input), "momentum"),
  "MACD12-26-9": () => pick(ind.macd(input), "macd"),
  MACDSignal9: () => pick(ind.macd(input), "signal"),
  "StochRSI3-3-14-14": () => pick(ind.stochRsi(input), "k"),
  StochRSID3: () => pick(ind.stochRsi(input), "d"),
  WilliamsR14: () => pick(ind.williamsR(input), "williamsR"),
  ATR14: () => pick(ind.atr(input), "atr"),
  MFI14: () => pick(ind.mfi(input), "mfi"),
  OBV: () => pick(ind.obv(input), "obv"),
  BB20Middle: () => pick(ind.bollinger(input), "middle"),
  BB20Upper: () => pick(ind.bollinger(input), "upper"),
  BB20Lower: () => pick(ind.bollinger(input), "lower"),
  "Supertrend10-3": () => pick(ind.supertrend(input), "line"),
};
for (const n of [10, 20, 30, 50, 100, 200]) {
  cases[`SMA${n}`] = () => pick(ind.movingAverage(input, "sma", n), "ma");
  cases[`EMA${n}`] = () => pick(ind.movingAverage(input, "ema", n), "ma");
}

function expectClose(expected: number | null, actual: number | null | undefined, what: string) {
  if (expected === null) {
    expect(actual ?? null, what).toBeNull();
    return;
  }
  expect(actual, what).not.toBeNull();
  const tolerance = Math.max(1e-6 * Math.abs(expected), 1e-6);
  expect(
    Math.abs(expected - (actual as number)),
    `${what}: expected ${expected}, got ${actual}`,
  ).toBeLessThanOrEqual(tolerance);
}

describe("indicator golden parity with the C# engine", () => {
  it.each(Object.keys(cases))("%s matches at every golden bar", (name) => {
    const series = cases[name]();
    expect(series).toHaveLength(golden.close.length);
    let compared = 0;
    for (const check of golden.checks) {
      if (!(name in check.values)) throw new Error(`golden has no ${name}`);
      expectClose(check.values[name], series[check.index], `${name} at ${check.index}`);
      if (check.values[name] !== null) compared++;
    }
    expect(compared).toBeGreaterThan(0);
  });

  it("covers every golden value except the rating-only ones", () => {
    const ratingOnly = new Set(["BullBearPower13", "UltimateOscillator7-14-28"]);
    const missing = Object.keys(golden.checks[0].values).filter(
      (key) => !ratingOnly.has(key) && !(key in cases),
    );
    expect(missing).toEqual([]);
  });
});

describe("indicators beyond the golden file", () => {
  it("draws Ichimoku's cloud forward and the lagging line back by displacement − 1", () => {
    const lines = ind.ichimoku(input);
    expect(lines.spanAShifted[300]).toBe(lines.spanA[275]);
    expect(lines.spanBShifted[300]).toBe(lines.spanB[275]);
    expect(lines.lagging[300]).toBe(golden.close[325]);
    expect(lines.lagging[golden.close.length - 1]).toBeNull();
  });

  it("supertrend direction is +1 when the close is above the line", () => {
    const { line, direction } = ind.supertrend(input);
    const last = golden.close.length - 1;
    expect(direction[last]).toBe(golden.close[last] > (line[last] as number) ? 1 : -1);
  });

  it("classic pivots use the previous complete Shamsi month", () => {
    const pivotInput: IndicatorInput = {
      dates: ["2026-03-15", "2026-03-16", "2026-03-22", "2026-03-23"],
      shamsiDates: ["1404/12/24", "1404/12/25", "1405/01/02", "1405/01/03"],
      open: [100, 100, 100, 100],
      high: [110, 120, 130, 140],
      low: [90, 95, 99, 98],
      close: [100, 115, 125, 135],
      volume: [1, 1, 1, 1],
    };
    const lines = ind.pivotsClassic(pivotInput, "monthly");
    expect(lines.p[0]).toBeNull();
    expect(lines.p[1]).toBeNull();
    const p = (120 + 90 + 115) / 3;
    expect(lines.p[2]).toBeCloseTo(p, 10);
    expect(lines.r1[3]).toBeCloseTo(2 * p - 90, 10);
    expect(lines.s3[3]).toBeCloseTo(p - 2 * 30, 10);
  });

  it("weeks start on Saturday", () => {
    expect(ind.weekStart("2026-12-16")).toBe("2026-12-12"); // Wednesday → Saturday
    expect(ind.weekStart("2026-12-12")).toBe("2026-12-12");
  });

  it("RVOL divides by the median of the previous bars", () => {
    const volumes = [10, 30, 20, 0, 40];
    const lines = ind.rvol(
      { ...input, close: volumes, high: volumes, low: volumes, volume: volumes },
      3,
    );
    expect(lines.rvol.slice(0, 3)).toEqual([null, null, null]);
    expect(lines.rvol[3]).toBe(0); // median(10,30,20)=20
    expect(lines.rvol[4]).toBe(2); // median(30,20,0)=20
  });

  it("volume indicators refuse an index", () => {
    expect(() => ind.obv({ ...input, volume: null })).toThrow();
  });
});

describe("catalog", () => {
  it("every indicator computes with its defaults and its minimum bars is when all its lines have started", () => {
    const shifted = new Set(["lagging", "spanAShifted", "spanBShifted"]);
    const mismatches: Record<string, [number, number]> = {};
    for (const spec of INDICATORS) {
      const params = defaultParams(spec);
      const lines = spec.compute(input, params);
      for (const line of spec.lines)
        expect(lines[line.key], `${spec.id}.${line.key}`).toHaveLength(golden.close.length);
      if (spec.id.startsWith("pivots")) continue; // depends on period boundaries, not a bar count
      const started = Object.entries(lines)
        .filter(([key]) => !shifted.has(key))
        .reduce(
          (latest, [, series]) => Math.max(latest, series.findIndex((value) => value !== null) + 1),
          0,
        );
      mismatches[spec.id] = [started, spec.minimumBars(params)];
    }
    expect(Object.entries(mismatches).filter(([, [a, b]]) => a !== b)).toEqual([]);
  });

  it("hides volume indicators for an index and normalizes stored parameters", () => {
    expect(availableIndicators(false).some((spec) => spec.needsVolume)).toBe(false);
    expect(availableIndicators(true)).toHaveLength(INDICATORS.length);
    const bb = indicatorSpec("bollinger");
    expect(normalizeParams(bb, { period: 9999, multiplier: Number.NaN })).toEqual({
      period: 500,
      multiplier: 2,
    });
    expect(normalizeParams(indicatorSpec("rsi"), { period: 7.6 })).toEqual({ period: 8 });
  });
});
