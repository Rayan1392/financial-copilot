import type { ChartTheme } from "./theme";

export type LayerKind = "Zone" | "Line" | "Channel";
export interface StructureLayer {
  geometry: {
    kind: LayerKind;
    resistance: boolean;
    lower: number;
    upper: number;
    slope: number;
    confirmed: string;
    touches: { index: number; date: string; price: number }[];
    events: { date: string; kind: string }[];
  };
  resistance: boolean | null;
  distancePercent: number | null;
  strength: number | null;
  rejections: number | null;
}

export interface StructureResult {
  status: "MissingLast" | "Ready" | "Processing" | "Empty" | "Unavailable" | "Stale";
  data: { revision: { tradingDate: string }; trend: string; layers: StructureLayer[] } | null;
}

export function drawStructure(
  ctx: CanvasRenderingContext2D,
  bars: readonly { date: string }[],
  layers: StructureLayer[],
  x: (index: number) => number,
  y: (value: number) => number,
  theme: ChartTheme,
) {
  if (!layers.length || !bars.length) return;
  const indices = new Map(bars.map((bar, i) => [bar.date, i]));
  ctx.save();
  for (const layer of layers) {
    const g = layer.geometry;
    const first = g.touches[0];
    if (!first) continue;
    const visible = g.touches.find((t) => indices.has(t.date));
    const anchor = visible ? indices.get(visible.date)! - (visible.index - first.index) : undefined;
    // Slopes use trading sessions. Only draw sloping lines with a known session offset.
    const last = bars.length - 1;
    const start = indices.get(g.confirmed) ?? (g.confirmed < bars[0].date ? 0 : -1);
    if (start < 0 || (anchor === undefined && g.slope !== 0)) continue;
    const boundary = (price: number, i: number) => y(price + (i - (anchor ?? 0)) * g.slope);
    ctx.strokeStyle = ctx.fillStyle = (layer.resistance ?? g.resistance) ? theme.down : theme.up;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.moveTo(x(start), boundary(g.lower, start));
    ctx.lineTo(x(last), boundary(g.lower, last));
    if (g.kind !== "Line") {
      ctx.lineTo(x(last), boundary(g.upper, last));
      ctx.lineTo(x(start), boundary(g.upper, start));
      ctx.closePath();
      ctx.globalAlpha = 0.1;
      ctx.fill();
    }
    ctx.globalAlpha = 0.8;
    ctx.stroke();
    for (const point of g.touches) {
      const i = indices.get(point.date);
      if (i === undefined) continue;
      ctx.beginPath();
      ctx.arc(x(i), y(point.price), 2.5, 0, Math.PI * 2);
      ctx.fill();
    }
  }
  ctx.restore();
}
