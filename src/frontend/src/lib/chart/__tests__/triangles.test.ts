import { describe, it, expect } from "vitest";
import {
  trianglePoints,
  triangleTab,
  visibleStructures,
  type TriangleData,
  type Triangle,
} from "../triangles";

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
    expect(trianglePoints({ ...event, end: "b" }, dates).map((p) => p.price)).toEqual([
      10, 10, 3, 5,
    ]);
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

describe("flag overlap", () => {
  const shape = (kind: Triangle["kind"], dates: string[]) =>
    ({ kind, contacts: dates.map((date) => ({ date })) }) as Triangle;
  const data = (...events: Triangle[]) => ({ events }) as TriangleData;
  const triangle = shape("Symmetrical", ["a", "b", "c", "d", "e"]);
  const pennant = { ...triangle, kind: "Pennant" as const };
  it("keeps a single pennant with the triangle history when both scans exist", () => {
    expect(visibleStructures(false, data(triangle), data(pennant))?.events).toEqual([]);
    expect(visibleStructures(true, data(triangle), data(pennant))?.events[0].relatedTriangle).toBe(
      triangle,
    );
    expect(visibleStructures(false, data(triangle))?.events).toEqual([triangle]);
  });
  it("preserves unrelated contacts and parallel flags", () => {
    const poles = data(shape("Pennant", ["a", "b", "c", "d", "f"]), { ...pennant, kind: "Flag" });
    expect(visibleStructures(false, data(triangle), poles)?.events).toEqual([triangle]);
  });
});
