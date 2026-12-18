import type { Anchor, Tool } from "./drawings";

export const advancedTools = {
  rectangle: ["مستطیل", 2],
  note: ["یادداشت", 1],
  priceRange: ["دامنهٔ قیمت", 2],
  dateRange: ["فاصلهٔ زمانی", 2],
  longPosition: ["موقعیت خرید", 3],
  shortPosition: ["موقعیت فروش فرضی", 3],
  fibExtension: ["فیبوناچی امتدادی", 2],
} as const;
export const isAdvanced = (tool: Tool) => Object.hasOwn(advancedTools, tool);
export const validNote = (text: string) =>
  text.trim() === text &&
  text.length > 0 &&
  Array.from(text).length <= 200 &&
  text.split("\n").length <= 4 &&
  !Array.from(text).some(
    (ch) => (/\p{Cc}/u.test(ch) && ch !== "\n") || ch === "\u2028" || ch === "\u2029",
  );
export function validAdvanced(tool: Tool, [a, b, c]: Anchor[]) {
  switch (tool) {
    case "rectangle":
    case "fibExtension":
      return a.date !== b.date && a.price !== b.price;
    case "priceRange":
      return a.price > 0 && (a.date !== b.date || a.price !== b.price);
    case "dateRange":
      return a.date !== b.date;
    case "longPosition":
    case "shortPosition":
      return (
        (b.date > a.date || c.date > a.date) &&
        (tool === "longPosition"
          ? b.price > 0 && b.price < a.price && a.price < c.price
          : c.price > 0 && c.price < a.price && a.price < b.price)
      );
    default:
      return tool === "note";
  }
}
export function riskReward(entry: number, stop: number, target: number) {
  const risk = Math.abs(entry - stop),
    reward = Math.abs(target - entry);
  return {
    risk,
    reward,
    riskPercent: (100 * risk) / entry,
    rewardPercent: (100 * reward) / entry,
    ratio: reward / risk,
  };
}
export const extensionLevels = [1, 1.272, 1.618, 2, 2.618];
export const extension = (a: number, b: number, r: number) => a + r * (b - a);
export const priceMove = (a: number, b: number) => ({ delta: b - a, percent: (100 * (b - a)) / a });
export const daysBetween = (a: string, b: string) =>
  Math.abs(Date.parse(b) - Date.parse(a)) / 86400000;
export const magnetKey = "sapio.chart.magnet.v1";
let last = false;
export function readMagnet() {
  try {
    return localStorage.getItem(magnetKey) === "1";
  } catch {
    return last;
  }
}
export function storeMagnet(on: boolean) {
  last = on;
  try {
    localStorage.setItem(magnetKey, on ? "1" : "0");
  } catch {
    /* session fallback */
  }
}
export function snapPrice(
  value: number,
  bar: { open: number; high: number; low: number; close: number },
  toY: (p: number) => number,
  height: number,
  touch: boolean,
) {
  const y = toY(value);
  let best = Infinity,
    price = value;
  for (const candidate of [bar.close, bar.open, bar.high, bar.low]) {
    const py = toY(candidate),
      distance = Math.abs(py - y);
    if (py >= 0 && py <= height && distance < best && distance <= (touch ? 14 : 8)) {
      price = candidate;
      best = distance;
    }
  }
  return price;
}
