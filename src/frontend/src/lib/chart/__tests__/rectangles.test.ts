import { describe, expect, it } from "vitest";
import {
  rangeHistory,
  rangeMetrics,
  trianglePoints,
  type Triangle,
  type TriangleData,
} from "../triangles";

describe("range display", () => {
  const item = {
    kind: "Rectangle",
    contacts: [
      { date: "a", high: true },
      { date: "b", high: false },
    ],
    range: { lastClose: 6100, margin: 100, age: 4, laterTouches: [{ date: "c", high: true }] },
    upper: { start: 6000, slope: 0 },
    lower: { start: 5000, slope: 0 },
    apexOffset: 2,
    end: "e",
  } as unknown as Triangle;
  it("preserves outside positions and signed distances", () => {
    expect(rangeMetrics(item)).toMatchObject({
      position: 110,
      toFloor: -1100,
      toCeiling: -100,
      highs: 2,
      lows: 1,
    });
  });
  it("stops the band at breakout and requires the origin", () => {
    expect(trianglePoints(item, ["a", "b", "c", "d", "e"]).map((p) => p.date)).toEqual([
      "a",
      "c",
      "a",
      "c",
    ]);
    expect(trianglePoints(item, ["b", "c", "d", "e"])).toEqual([]);
  });
  it("links only ordered anchor dates", () => {
    const flag = { ...item, kind: "Flag" as const };
    const other = { ...flag, contacts: flag.contacts.slice().reverse() };
    expect(rangeHistory(item, undefined, { events: [flag, other] } as TriangleData)).toEqual([
      flag,
    ]);
  });
});
