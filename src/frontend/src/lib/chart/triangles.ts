import type { PatternData, Point } from "./patterns";

export const triangleNames = {
  Ascending: "مثلث صعودی",
  Descending: "مثلث نزولی",
  Symmetrical: "مثلث متقارن",
};
export type TriangleKind = keyof typeof triangleNames;
export const phaseNames = {
  Forming: "در حال تشکیل",
  Near: "نزدیک شکست",
  Confirmed: "شکست تأییدشده",
  Retest: "پولبک",
  Target: "تحقق هدف",
  Expired: "منقضی",
  Interrupted: "وقفه در داده",
  Invalidated: "باطل‌شده",
};
export type Triangle = {
  id: string;
  kind: TriangleKind;
  contacts: (Point & { high: boolean; confirmed: string; index: number })[];
  upper: { start: number; slope: number };
  lower: { start: number; slope: number };
  apexOffset: number;
  available: string;
  end: string;
  state: keyof typeof phaseNames;
  breakout: Point | null;
  direction: "Up" | "Down" | null;
  boundary: number | null;
  target: number | null;
  invalidation: number | null;
  volumeRatio: number | null;
  retest: string | null;
  changes: { state: keyof typeof phaseNames; date: string }[];
};
export type TriangleData = Omit<PatternData, "events"> & { events: Triangle[] };
export type TriangleFocus = { triangle: Triangle; data: TriangleData; swap?: never };
export type TriangleResponse = {
  status: string;
  version?: string;
  priceSource?: string;
  timeframe?: string;
  data?: TriangleData | null;
};
export const triangleTab = (s: Triangle["state"]) =>
  s === "Confirmed" ? "active" : s === "Forming" || s === "Near" ? "pending" : "history";
export function trianglePoints(t: Triangle, dates: string[]) {
  const first = t.contacts[0]?.date;
  if (!first || !dates.includes(first) || !(t.apexOffset >= 1)) return [];
  const span = dates.indexOf(t.end) - dates.indexOf(first);
  if (span <= 0) return [];
  const end = dates[dates.indexOf(first) + Math.min(span, Math.floor(t.apexOffset))];
  const n = dates.indexOf(end) - dates.indexOf(first);
  return [t.upper, t.lower].flatMap((line) => [
    { date: first, price: line.start },
    { date: end, price: line.start + n * line.slope },
  ]);
}
