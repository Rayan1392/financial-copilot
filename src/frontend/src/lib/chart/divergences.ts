export const parameters = {
  RSI: "RSI (14)",
  MACD: "MACD (12,26,9)",
  Histogram: "Histogram (12,26,9)",
  MFI: "MFI (14)",
};
export type Detector = keyof typeof parameters;
export const statuses = {
  Active: "تأییدشده",
  Forming: "در حال شکل‌گیری",
  Expired: "منقضی",
  Invalidated: "باطل‌شده",
};
type Point = { date: string; price: number; value: number };
export type Divergence = {
  id: string;
  indicator: Detector;
  kind: string;
  first: Point;
  second: Point;
  confirmed: string | null;
  status: keyof typeof statuses;
  ended: string | null;
};
export type Evidence = {
  asOf: string;
  algorithm: string;
  dates: string[];
  available: Detector[];
  events: Divergence[];
  values: Partial<Record<Detector, (number | null)[]>>;
};
export type ScanResult = {
  status: string;
  version?: string;
  data?: Evidence | null;
  open: number[];
  high: number[];
  low: number[];
  close: number[];
};
export function filterEvents(events: Divergence[], filters: string[]) {
  const rows = events.filter(
    (e) =>
      filters.includes(e.indicator) &&
      filters.includes(e.kind.slice(0, 2)) &&
      (e.status === "Active" || filters.includes(e.status === "Forming" ? "preview" : "history")),
  );
  return [...new Map(rows.map((e) => [e.id, e])).values()].sort((a, b) =>
    (b.confirmed ?? b.second.date).localeCompare(a.confirmed ?? a.second.date),
  );
}
export function focusWindow(dates: string[], event: Divergence) {
  const first = dates.indexOf(event.first.date),
    second = dates.indexOf(event.second.date);
  if (first < 0 || second <= first) return null;
  return { first, second, start: Math.max(0, first - 5), end: Math.min(dates.length, second + 9) };
}

export type ChartFocus = { event: Divergence; result: ScanResult; swap?: string };
