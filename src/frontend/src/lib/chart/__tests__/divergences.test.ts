import { describe, it, expect } from "vitest";
import { filterEvents, focusWindow, type Divergence } from "../divergences";
const event: Divergence = {
  id: "a",
  indicator: "RSI",
  kind: "RD+",
  first: { date: "2026-01-01", price: 90, value: 22 },
  second: { date: "2026-01-10", price: 80, value: 26 },
  confirmed: "2026-01-13",
  status: "Active",
  ended: null,
};
describe("divergences", () => {
  it("deduplicates confirmed signals and isolates history and preview", () => {
    const rows: Divergence[] = [
      event,
      event,
      { ...event, id: "b", status: "Expired" },
      { ...event, id: "c", confirmed: null, status: "Forming" },
    ];
    expect(filterEvents(rows, ["RSI", "RD"])).toEqual([event]);
    expect(filterEvents(rows, ["RSI", "HD"])).toEqual([]);
    expect(filterEvents(rows, ["RSI", "RD", "preview", "history"])).toHaveLength(3);
  });
  it("aligns both panes to actual session dates", () => {
    expect(focusWindow([event.first.date, event.second.date], event)).toEqual({
      start: 0,
      end: 2,
      first: 0,
      second: 1,
    });
    expect(focusWindow([event.second.date], event)).toBeNull();
  });
});
