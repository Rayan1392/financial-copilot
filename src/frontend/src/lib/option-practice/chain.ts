import type { PracticeOrder, PracticePosition } from "@/lib/option-practice.functions";

// Change 174 broker-style-terminal: what the chain of the practice page decides without rendering.

/** Device-only memory of the page (OQ-270). An unavailable or broken storage is the same as an empty one. */
export const practiceDevice = {
  read(name: string): string | null {
    try {
      return globalThis.localStorage?.getItem(`option-practice:${name}`) ?? null;
    } catch {
      return null;
    }
  },
  write(name: string, value: string) {
    try {
      globalThis.localStorage?.setItem(`option-practice:${name}`, value);
    } catch {
      // Private mode or a full storage: the choice is simply not remembered.
    }
  },
};

/** One spelling of a symbol: stored symbols use Arabic letter forms, people type Persian ones. */
export const symbolKey = (text: string) =>
  text
    .replace(/ي/g, "ی")
    .replace(/ك/g, "ک")
    .replace(/\s|‌|‍|‏/g, "");

export function sameSymbol(left: string, right: string) {
  return symbolKey(left) === symbolKey(right);
}

/** What the chain marks on a contract (requirement 10): the user's position in it, and a pending order of theirs. */
export interface ContractMarks {
  held: ReadonlyMap<string, PracticePosition>;
  pending: ReadonlySet<string>;
}

/** Keyed by `symbolKey`. */
export function contractMarks(
  positions: readonly PracticePosition[],
  pendingOrders: readonly PracticeOrder[],
): ContractMarks {
  return {
    held: new Map(positions.map((position) => [symbolKey(position.contractSymbol), position])),
    pending: new Set(pendingOrders.map((order) => symbolKey(order.contractSymbol))),
  };
}

/** Which sides of the chain are shown. */
export type ChainDisplay = "both" | "calls" | "puts";
const DISPLAYS: readonly ChainDisplay[] = ["both", "calls", "puts"];

/** Columns a user may add to the chain (requirement 9); the rest are always shown. */
export type OptionalColumn = "closing" | "depth" | "openInterest" | "impliedVolatility";
export const OPTIONAL_COLUMNS: readonly OptionalColumn[] = [
  "closing",
  "depth",
  "openInterest",
  "impliedVolatility",
];

/** The device's display; anything unknown is both sides. */
export function readDisplay(): ChainDisplay {
  const stored = practiceDevice.read("display");
  return DISPLAYS.find((display) => display === stored) ?? "both";
}

/** The device's optional columns; a broken or foreign value is none, an unknown name is left out. */
export function readColumns(): OptionalColumn[] {
  const stored = practiceDevice.read("columns");
  if (stored === null) return [];
  try {
    const parsed: unknown = JSON.parse(stored);
    return Array.isArray(parsed)
      ? OPTIONAL_COLUMNS.filter((column) => parsed.includes(column))
      : [];
  } catch {
    return [];
  }
}

export function writeColumns(columns: readonly OptionalColumn[]) {
  practiceDevice.write("columns", JSON.stringify(columns));
}

/** In the money: a call below the underlying price, a put above it; unknown without a price. */
export function inTheMoney(side: "call" | "put", strike: number, underlyingPrice: number | null) {
  if (underlyingPrice === null) return false;
  return side === "call" ? strike < underlyingPrice : strike > underlyingPrice;
}

/** OQ-270: the device's last choice, else an open position's underlying, else the suggested one, else the first. */
export function defaultUnderlying(
  symbols: readonly string[],
  held: readonly string[],
  suggested: string | null,
): string | null {
  const find = (wanted: string | null) =>
    wanted === null ? undefined : symbols.find((symbol) => sameSymbol(symbol, wanted));
  return (
    find(practiceDevice.read("underlying")) ??
    held.map(find).find((symbol) => symbol !== undefined) ??
    find(suggested) ??
    symbols[0] ??
    null
  );
}
