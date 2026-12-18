import { describe, expect, it } from "vitest";
import {
  INDICATOR_MEMORY_KEY,
  defaultIndicators,
  loadIndicators,
  paneCount,
  parseIndicators,
  saveIndicators,
} from "../indicator-memory";
import { validateChartSearch } from "../chart-search";
import { toDesktopPath, toMobileAutoPath } from "@/lib/experience/path-map";

const memory = () => {
  const store = new Map<string, string>();
  return {
    getItem: (key: string) => store.get(key) ?? null,
    setItem: (key: string, value: string) => void store.set(key, value),
  };
};

describe("indicator memory", () => {
  it("defaults to MA 20/50/200, volume and RSI (Gate B)", () => {
    const list = loadIndicators(memory());
    expect(list.map((item) => [item.id, item.params.period ?? null])).toEqual([
      ["sma", 20],
      ["sma", 50],
      ["sma", 200],
      ["volume", null],
      ["rsi", 14],
    ]);
    expect(paneCount(list)).toBe(2);
  });

  it("round-trips the user's choice and drops unknown or malformed entries", () => {
    const storage = memory();
    saveIndicators([{ uid: "a", id: "ema", params: { period: 9 }, visible: false }], storage);
    expect(loadIndicators(storage)).toEqual([
      { uid: "a", id: "ema", params: { period: 9 }, visible: false },
    ]);
    expect(
      parseIndicators([
        { uid: "x", id: "nope", params: {} },
        { uid: "y", id: "rsi", params: { period: 999 } },
        { uid: "y", id: "rsi", params: {} },
        "junk",
      ]),
    ).toEqual([{ uid: "y", id: "rsi", params: { period: 200 }, visible: true }]);
  });

  it("falls back to the defaults on unreadable storage", () => {
    const storage = memory();
    storage.setItem(INDICATOR_MEMORY_KEY, "{not json");
    expect(loadIndicators(storage)).toEqual(defaultIndicators());
    expect(loadIndicators(null)).toEqual(defaultIndicators());
  });
});

describe("chart routes", () => {
  it("accepts only known timeframe and basis values", () => {
    expect(validateChartSearch({ tf: "W", basis: "raw" })).toEqual({ tf: "W", basis: "raw" });
    expect(validateChartSearch({ tf: "X", basis: "unknown" })).toEqual({});
    // Explicit defaults must override a previously saved weekly/raw working slot.
    expect(validateChartSearch({ tf: "X", basis: "adjusted" })).toEqual({ basis: "adjusted" });
    expect(validateChartSearch({ tf: "D", basis: "adjusted" })).toEqual({
      tf: "D",
      basis: "adjusted",
    });
  });

  it("maps the web chart to the phone chart and back", () => {
    const symbol = encodeURIComponent("فولاد");
    expect(toMobileAutoPath(`/chart/${symbol}?tf=W`)).toBe(`/m/chart/${symbol}?tf=W`);
    expect(toDesktopPath(`/m/chart/${symbol}`)).toBe(`/chart/${symbol}`);
  });
});
