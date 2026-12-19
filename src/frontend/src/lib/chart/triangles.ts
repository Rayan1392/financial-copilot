import type { PatternData, Point } from "./patterns";

export const triangleNames = {
  RisingWedge: "کنج صعودی",
  FallingWedge: "کنج نزولی",
  HeadShoulders: "سر و شانه",
  InverseHeadShoulders: "سر و شانه معکوس",
  Rectangle: "مستطیل",
  Flag: "پرچم",
  Pennant: "پرچم سه‌گوش",
  Ascending: "مثلث صعودی",
  Descending: "مثلث نزولی",
  Symmetrical: "مثلث متقارن",
};
export type TriangleKind = keyof typeof triangleNames;
export const phaseNames = {
  Inside: "داخل محدوده",
  NearFloor: "نزدیک حمایت",
  NearCeiling: "نزدیک مقاومت",
  Above: "بالای سقف، تأییدنشده",
  Below: "زیر کف، تأییدنشده",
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
  range?: {
    margin: number;
    lastClose: number;
    age: number;
    laterTouches: (Point & { high: boolean })[];
  } | null;
  midpoint?: boolean;
  relatedRanges?: Triangle[];
  wedge?: { margin: number; contraction: number; evaluatedOffset: number } | null;
  shoulders?: { height: number; margin: number; trigger: number | null } | null;
  id: string;
  kind: TriangleKind;
  pole?: { start: Point; retracement: number; consolidationVolumeRatio: number | null } | null;
  relatedTriangle?: Triangle;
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

export function visibleStructures(flags: boolean, triangles?: TriangleData, poles?: TriangleData) {
  const data = flags ? poles : triangles;
  if (!data || !triangles || !poles) return data;
  const key = (t: Triangle) => t.contacts.map((p) => p.date).join("/");
  const matches = new Map(
    triangles.events.filter((t) => t.kind === "Symmetrical").map((t) => [key(t), t]),
  );
  const pennants = new Set(poles.events.filter((t) => t.kind === "Pennant").map(key));
  const events = flags
    ? data.events.map((t) =>
        t.kind === "Pennant" ? { ...t, relatedTriangle: matches.get(key(t)) } : t,
      )
    : data.events.filter((t) => t.kind !== "Symmetrical" || !pennants.has(key(t)));
  return { ...data, events };
}

export const rangeStates = ["Inside", "NearFloor", "NearCeiling", "Above", "Below"] as const;
export function rangeMetrics(t: Triangle) {
  if (!t.range) return;
  const floor = t.lower.start,
    ceiling = t.upper.start,
    width = ceiling - floor;
  const price = t.range.lastClose;
  const touches = [...t.contacts, ...t.range.laterTouches];
  return {
    floor,
    ceiling,
    width,
    position: (100 * (price - floor)) / width,
    toFloor: floor - price,
    toCeiling: ceiling - price,
    highs: touches.filter((c) => c.high).length,
    lows: touches.filter((c) => !c.high).length,
  };
}
export function rangeHistory(t: Triangle, triangles?: TriangleData, flags?: TriangleData) {
  return [...(triangles?.events ?? []), ...(flags?.events ?? [])].filter(
    (x) =>
      x.contacts.length === t.contacts.length &&
      x.contacts.every((c, i) => c.date === t.contacts[i].date),
  );
}

export const shoulderLabels = ["شانهٔ چپ", "گردن ۱", "سر", "گردن ۲", "شانهٔ راست"];
export function shoulderPath(t: Triangle, dates: string[]) {
  if (!t.shoulders || t.contacts.length !== 5) return [];
  const available = dates.indexOf(t.available);
  const end = dates.indexOf(t.breakout?.date ?? t.end);
  if (available < 0 || end < available) return [];
  let previous = -1;
  for (const point of t.contacts) {
    const index = dates.indexOf(point.date);
    if (index <= previous || index > available) return [];
    previous = index;
  }
  return t.contacts.map((point, i) => ({ ...point, label: shoulderLabels[i] }));
}

export function wedgeLevels(t: Triangle) {
  if (!t.wedge) return;
  const { margin, evaluatedOffset } = t.wedge;
  const upper = t.upper.start + t.upper.slope * evaluatedOffset;
  const lower = t.lower.start + t.lower.slope * evaluatedOffset;
  const active = t.state === "Forming" || t.state === "Near";
  return {
    upper,
    lower,
    above: active ? upper + margin : null,
    below: active ? lower - margin : null,
  };
}
