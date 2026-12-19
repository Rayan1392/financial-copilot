import { describe, expect, it } from "vitest";
import { shoulderPath, trianglePoints, type Triangle } from "../triangles";

describe("neckline overlay", () => {
  const dates = ["a", "b", "c", "d", "e", "f", "g", "h"];
  const neck = { start: 90, slope: 0.5 };
  const item = {
    kind: "HeadShoulders",
    contacts: dates.slice(0, 5).map((date) => ({ date })),
    shoulders: { height: 25, margin: 2, trigger: null },
    available: "f",
    breakout: { date: "g", price: 85 },
    end: "h",
    apexOffset: 6,
    upper: neck,
    lower: neck,
  } as unknown as Triangle;
  it("labels five pivots and freezes the sloping line at the break", () => {
    expect(shoulderPath(item, dates).map((p) => p.label)).toEqual([
      "شانهٔ چپ",
      "گردن ۱",
      "سر",
      "گردن ۲",
      "شانهٔ راست",
    ]);
    expect(trianglePoints(item, dates)[1]).toEqual({ date: "g", price: 93 });
  });
  it("does not render a partial, unordered or backdated formation", () => {
    expect(shoulderPath(item, dates.slice(1))).toEqual([]);
    expect(shoulderPath({ ...item, available: "d" }, dates)).toEqual([]);
    expect(shoulderPath({ ...item, contacts: [...item.contacts].reverse() }, dates)).toEqual([]);
  });
});
