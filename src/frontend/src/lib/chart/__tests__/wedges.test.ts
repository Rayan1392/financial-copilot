import { describe, expect, it } from "vitest";
import { trianglePoints, wedgeLevels, type Triangle } from "../triangles";

describe("wedge display", () => {
  const item = {
    kind: "RisingWedge",
    state: "Near",
    contacts: [{ date: "0" }],
    upper: { start: 110, slope: 0.25 },
    lower: { start: 90, slope: 0.75 },
    wedge: { margin: 2, contraction: 0.4, evaluatedOffset: 20 },
    end: "45",
    apexOffset: 40,
  } as unknown as Triangle;

  it("uses the frozen margin on moving edges and hides triggers after a break", () => {
    expect(wedgeLevels(item)).toEqual({ upper: 115, lower: 105, above: 117, below: 103 });
    expect(wedgeLevels({ ...item, state: "Confirmed" })).toEqual({
      upper: 115,
      lower: 105,
      above: null,
      below: null,
    });
  });

  it("does not extend the guides past their intersection", () => {
    const dates = Array.from({ length: 46 }, (_, i) => String(i));
    expect(trianglePoints(item, dates).map((p) => p.price)).toEqual([110, 120, 90, 120]);
    expect(trianglePoints(item, dates.slice(1))).toEqual([]);
  });
});
