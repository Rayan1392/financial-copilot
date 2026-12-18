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
  for (const tool of Object.keys(tools) as Tool[])
    it(tool + " requires valid anchors", () => {
      const points = [a, b, c].slice(0, tools[tool][1]);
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
