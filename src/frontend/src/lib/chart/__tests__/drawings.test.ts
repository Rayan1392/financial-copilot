import {
  validNote,
  snapPrice,
  daysBetween,
  riskReward,
  priceMove,
  extension,
  extensionLevels,
} from "../advanced-drawings";
import { describe, it, expect } from "vitest";
import {
  DrawingSession,
  documentKey,
  validDrawing,
  levels,
  retracement,
  tools,
  type Tool,
} from "../drawings";
import type { ChartBarsPage, ChartBar } from "../types";
const a = { date: "2026-01-01", price: 100 },
  b = { date: "2026-01-02", price: 200 },
  c = { date: "2026-01-03", price: 140 };
const index = (date: string) => [a, b, c].findIndex((x) => x.date === date);
function add(m: DrawingSession, touch = false) {
  m.begin("segment");
  const id = m.snapshot().draft!.id;
  m.complete(id, [a, b], touch);
  return id;
}
describe("manual drawings", () => {
  it("preserves drawings when only the price source changes", () => {
    const m = new DrawingSession();
    const bars = (close: number) =>
      [a, b].map(({ date }) => ({ date, open: 90, high: 110, low: 80, close }) as ChartBar);
    m.observe(bars(95));
    add(m);
    expect(m.observe(bars(100), "Last")).toBe(false);
    expect(m.observe(bars(95), "Close")).toBe(false);
    expect(m.snapshot().items).toHaveLength(1);
    expect(m.observe(bars(102), "Last")).toBe(true);
  });
  for (const tool of Object.keys(tools) as Tool[])
    it(tool + " requires valid anchors", () => {
      const points =
        tool === "longPosition"
          ? [a, { ...b, price: 95 }, c]
          : tool === "shortPosition"
            ? [a, b, { ...c, price: 80 }]
            : [a, b, c].slice(0, tools[tool][1]);
      expect(validDrawing(tool, points, index)).toBe(true);
      expect(validDrawing(tool, points.slice(1), index)).toBe(false);
      expect(validDrawing(tool, points, () => -1)).toBe(false);
      expect(validDrawing(tool, [{ ...a, price: NaN }, ...points.slice(1)], index)).toBe(false);
    });
  it("rejects degenerate geometry", () => {
    expect(validDrawing("segment", [a, a], index)).toBe(false);
    expect(validDrawing("parallelStraightLine", [a, b, { ...c, price: 300 }], index)).toBe(false);
    expect(validDrawing("fibonacciLine", [a, { ...b, price: 100 }], index)).toBe(false);
  });
  it("reverses retracement levels", () => {
    expect(levels.map((p) => retracement(100, 200, p))).toEqual([
      200, 176.4, 161.8, 150, 138.2, 121.4, 100,
    ]);
    expect(levels.map((p) => retracement(200, 100, p))).toEqual([
      100, 123.6, 138.2, 150, 161.8, 178.6, 200,
    ]);
  });
  it("isolates contexts", () => {
    const page = { instrument: { insCode: 1 }, timeframe: "Daily", basis: "Raw" } as ChartBarsPage;
    expect(
      new Set(
        [
          page,
          { ...page, basis: "Adjusted" },
          { ...page, timeframe: "Weekly" },
          { ...page, instrument: { insCode: 2 } },
        ].map((p) => documentKey(p as ChartBarsPage)),
      ).size,
    ).toBe(4);
  });
  it("cancels touch previews and ignores stale completions", () => {
    const m = new DrawingSession();
    const id = add(m, true);
    expect(m.snapshot().items).toHaveLength(0);
    m.cancel();
    m.complete(id, [a, b], false);
    m.finish();
    expect(m.canUndo).toBe(false);
    add(m, true);
    m.finish();
    expect(m.snapshot().items).toHaveLength(1);
  });
  it("locks, edits and branches history", () => {
    const m = new DrawingSession();
    const id = add(m);
    m.edit(id, { locked: true });
    m.remove();
    m.edit(id, { width: 4 });
    expect(m.snapshot().items[0].width).toBe(2);
    m.edit(id, { locked: false });
    m.remove();
    m.travel(false);
    expect(m.snapshot().items[0].id).toBe(id);
    m.edit(id, { dashed: true });
    expect(m.canRedo).toBe(false);
    m.toggle();
    expect(m.snapshot().hidden).toBe(true);
    expect(m.snapshot().items).toHaveLength(1);
  });
  it("enforces capacity and frees space after deletion", () => {
    const m = new DrawingSession();
    for (let i = 0; i < 200; i++) add(m);
    m.begin("segment");
    expect(m.snapshot().draft).toBeUndefined();
    m.remove();
    add(m);
    expect(m.snapshot().items).toHaveLength(200);
  });
  it("keeps live refresh and backfill, clears history on confirmed correction", () => {
    const bar = (date: string, close: number) =>
      ({ date, close, open: 90, high: 110, low: 80 }) as ChartBar;
    const m = new DrawingSession();
    m.observe([bar(b.date, 100), bar(c.date, 101)]);
    add(m);
    expect(m.observe([bar(a.date, 100)])).toBe(false);
    expect(m.observe([bar(b.date, 100), bar(c.date, 103)])).toBe(false);
    expect(m.observe([bar(b.date, 99), bar(c.date, 103)])).toBe(true);
    m.travel(false);
    expect(m.snapshot().items).toHaveLength(0);
  });
});

describe("advanced drawings", () => {
  it("does not commit an unfinished note or interpret markup", () => {
    const m = new DrawingSession();
    m.begin("note");
    expect(m.snapshot().draft).toBeUndefined();
    m.configure(true);
    m.begin("note");
    const id = m.snapshot().draft!.id;
    m.complete(id, [a], false);
    m.saveNote(id, "  ");
    expect(m.snapshot().items).toHaveLength(0);
    const text = "می‌توان <b>\nنوشت";
    m.saveNote(id, text);
    expect(m.snapshot().items[0].text).toBe(text);
    m.travel(false);
    expect(m.snapshot().items).toHaveLength(0);
    expect(validNote("😀".repeat(200))).toBe(true);
    expect(validNote("😀".repeat(201))).toBe(false);
    expect(validNote("a\nb\nc\nd\ne")).toBe(false);
  });
  it("measures directional moves, elapsed days and risk", () => {
    expect(validDrawing("priceRange", [a, { ...a, price: 115 }], index)).toBe(true);
    expect(validDrawing("priceRange", [{ ...a, price: 0 }, b], index)).toBe(false);
    expect(priceMove(115, 100).percent).toBeCloseTo(-13.04);
    expect(daysBetween("2026-01-04", a.date)).toBe(3);
    expect(riskReward(100, 95, 115).ratio).toBe(3);
    expect(riskReward(100, 105, 85).ratio).toBe(3);
    expect(validDrawing("longPosition", [a, b, c], index)).toBe(false);
    expect(
      extensionLevels
        .map((r) => extension(200, 100, r))
        .filter((n) => n > 0)
        .map((x) => x.toFixed(1)),
    ).toEqual(["100.0", "72.8", "38.2"]);
  });
  it("uses inclusive CSS thresholds, visible prices and stable ties", () => {
    const bar = { close: 50, open: 60, high: 70, low: 30 };
    const snap = (p: number, t = false) => snapPrice(p, bar, (x) => x, 65, t);
    expect(snap(55)).toBe(50);
    expect(snap(42)).toBe(50);
    expect(snap(41.99)).toBe(41.99);
    expect(snap(16, true)).toBe(30);
    expect(snap(15.99, true)).toBe(15.99);
    expect(snap(70)).toBe(70);
  });
});
