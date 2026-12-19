export const kinds = { Top: "سقف دوقلو", Bottom: "کف دوقلو" };
export const states = {
  Forming: "در حال تشکیل",
  Near: "نزدیک شکست",
  Confirmed: "تأییدشده",
  Invalidated: "باطل‌شده",
  Expired: "منقضی",
  Interrupted: "وقفه در داده",
};
export type Point = { date: string; price: number };
export type Pattern = {
  id: string;
  kind: keyof typeof kinds;
  first: Point;
  neck: Point;
  second: Point;
  available: string;
  invalidation: number;
  breakout: Point | null;
  state: keyof typeof states;
  changes: { state: keyof typeof states; date: string }[];
};
export type PatternData = {
  dates: string[];
  high: number[];
  low: number[];
  close: number[];
  events: Pattern[];
  asOf: string;
  algorithm: string;
};
export type PatternResponse = { status: string; version?: string; data?: PatternData | null };
export type PatternFocus = { pattern: Pattern; data: PatternData; swap?: never };
export function category(p: Pattern) {
  return p.state === "Confirmed"
    ? "active"
    : p.state === "Forming" || p.state === "Near"
      ? "pending"
      : "history";
}
