import { expect, it, vi } from "vitest";
import { drawStructure, type StructureLayer } from "../structure";
import type { ChartTheme } from "../theme";

it("keeps the trading-session slope when older bars are added", () => {
  const ctx = {
    save: vi.fn(),
    restore: vi.fn(),
    beginPath: vi.fn(),
    moveTo: vi.fn(),
    lineTo: vi.fn(),
    stroke: vi.fn(),
    arc: vi.fn(),
    fill: vi.fn(),
  };
  const layer: StructureLayer = {
    geometry: {
      kind: "Line",
      resistance: true,
      lower: 100,
      upper: 100,
      slope: 2,
      confirmed: "04",
      events: [],
      touches: [
        { index: 10, date: "01", price: 100 },
        { index: 12, date: "03", price: 104 },
      ],
    },
    resistance: null,
    strength: null,
    distancePercent: null,
    rejections: null,
  };
  const bars = ["01", "02", "03", "04", "05"].map((date) => ({ date }));
  const render = (offset: number) =>
    drawStructure(
      ctx as unknown as CanvasRenderingContext2D,
      bars.slice(offset),
      [layer],
      (i) => i,
      (price) => price,
      { down: "red" } as ChartTheme,
    );
  render(2);
  expect(ctx.lineTo).toHaveBeenLastCalledWith(2, 108);
  render(0);
  expect(ctx.lineTo).toHaveBeenLastCalledWith(4, 108);
  expect(ctx.moveTo).toHaveBeenLastCalledWith(3, 106);
});
