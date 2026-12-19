import type { ChartTheme } from "./theme";

const fa = new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 2 });
export const fibLabel = (percent: number, price: number) =>
  "\u2066" + fa.format(percent) + "٪  ·  " + fa.format(price) + "\u2069";

export function labelStyle(theme: Pick<ChartTheme, "dark" | "fontFamily"> | null) {
  return {
    style: "fill" as const,
    size: 13,
    weight: 600,
    family: theme?.fontFamily || "sans-serif",
    color: theme?.dark ? "#f8fafc" : "#101828",
    backgroundColor: theme?.dark ? "#192639" : "#eff4ff",
    borderSize: 0,
    borderRadius: 4,
    paddingLeft: 5,
    paddingRight: 5,
    paddingTop: 3,
    paddingBottom: 3,
  };
}

let measure: CanvasRenderingContext2D | null;
export function labelLayout(bounds: { width: number; height: number }, theme: ChartTheme | null) {
  const styles = labelStyle(theme);
  const taken: { x: number; y: number; width: number }[] = [];
  measure ??= document.createElement("canvas").getContext("2d");
  if (measure) measure.font = "600 13px " + styles.family;
  return (left: number, guide: number, text: string) => {
    const width = Math.ceil(measure?.measureText(text).width ?? text.length * 8) + 12;
    const clampX = (v: number) => Math.max(1, Math.min(v, bounds.width - width - 1));
    const clampY = (v: number) => Math.max(1, Math.min(v, bounds.height - 20));
    const x = clampX(left),
      y = clampY(guide < 24 ? guide + 4 : guide - 23);
    const candidates = [{ x, y }];
    for (const other of taken) {
      candidates.push(
        { x: clampX(other.x + other.width + 3), y },
        { x: clampX(other.x - width - 3), y },
        { x, y: clampY(other.y - 22) },
        { x, y: clampY(other.y + 22) },
      );
    }
    const position = candidates
      .filter((p) =>
        taken.every(
          (r) => Math.abs(p.y - r.y) >= 21 || p.x >= r.x + r.width + 2 || r.x >= p.x + width + 2,
        ),
      )
      .sort((a, b) => Math.abs(a.y - y) - Math.abs(b.y - y))[0] ?? { x, y };
    taken.push({ ...position, width });
    return { type: "text", attrs: { ...position, text, baseline: "top" as const }, styles };
  };
}

// The plot excludes the price axis. Reserve the upper left for the indicator legend.
// If even the compact quote cannot fit, keep the guide and the header price.
export function liveTag(
  width: number,
  y: number,
  price: string,
  measure: (text: string) => number,
) {
  const available = width - 6 - (y < 110 ? 172 : 0);
  for (const text of [price + " آخرین", price]) {
    const size = Math.ceil(measure(text)) + 10;
    if (size <= available) return { text, left: width - size - 6, top: y < 23 ? y + 4 : y - 23 };
  }
  return null;
}
