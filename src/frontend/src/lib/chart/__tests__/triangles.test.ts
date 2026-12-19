import { describe, it, expect } from "vitest";
import { trianglePoints, triangleTab, type Triangle } from "../triangles";

describe("triangle overlays", () => {
  const dates = ["a", "b", "c", "d", "e"];
  const event = {
    contacts: [{ date: "a" }],
    end: "e",
    apexOffset: 3.5,
    upper: { start: 10, slope: 0 },
    lower: { start: 3, slope: 2 },
  } as Triangle;

  it("uses only observed dates and clips the projected boundaries before crossing", () => {
    expect(trianglePoints(event, dates).map((p) => p.price)).toEqual([10, 10, 3, 9]);
    expect(trianglePoints(event, dates.slice(1))).toEqual([]);
    expect(trianglePoints({ ...event, end: "b" }, dates).map((p) => p.price)).toEqual([10, 10, 3, 5]);
  });

  it("separates active events from previews and history", () => {
    expect(triangleTab("Confirmed")).toBe("active");
    expect(triangleTab("Near")).toBe("pending");
    expect(triangleTab("Forming")).toBe("pending");
    expect(triangleTab("Invalidated")).toBe("history");
    expect(triangleTab("Expired")).toBe("history");
    expect(triangleTab("Target")).toBe("history");
  });
});
