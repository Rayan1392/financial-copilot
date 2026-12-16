import type { SymbolSnapshotResult } from "@/lib/chat.functions";
import { parseSymbolSnapshotResult } from "@/lib/chat/symbol-snapshot";

/** Feature 212: the P/E of one column (today's ratio and its distance to the company's own average). */
export interface SymbolComparisonPe {
  status: SymbolSnapshotResult["price"]["status"];
  current?: string | null;
  distanceToAveragePercent?: string | null;
  position?: string | null;
}

export interface SymbolComparisonColumn {
  snapshot: SymbolSnapshotResult;
  pe: SymbolComparisonPe;
}

/** Feature 212: two or three symbols side by side; with more, `columns` is empty and only the text and chips show. */
export interface SymbolComparisonCard {
  version: number;
  introFa: string;
  symbols: string[];
  columns: SymbolComparisonColumn[];
}

/** Net profit and EPS statement items (the same ids as the backend's quarterly summary rows). */
export const NET_PROFIT_ITEM = 143;
export const EPS_ITEM = 160;

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);

function parsePe(value: unknown): SymbolComparisonPe {
  if (!isObject(value) || typeof value.status !== "string") return { status: "Unavailable" };
  return {
    status: value.status as SymbolComparisonPe["status"],
    current: typeof value.current === "string" ? value.current : null,
    distanceToAveragePercent:
      typeof value.distanceToAveragePercent === "string" ? value.distanceToAveragePercent : null,
    position: typeof value.position === "string" ? value.position : null,
  };
}

/** Only the shape the card reads is checked; a column without a readable snapshot is dropped. */
export function parseSymbolComparisonCard(value: unknown): SymbolComparisonCard | null {
  if (!isObject(value) || !Array.isArray(value.symbols) || !Array.isArray(value.columns)) return null;
  const columns = value.columns.flatMap((column) => {
    if (!isObject(column)) return [];
    const snapshot = parseSymbolSnapshotResult(column.snapshot);
    return snapshot ? [{ snapshot, pe: parsePe(column.pe) }] : [];
  });
  return {
    version: typeof value.version === "number" ? value.version : 1,
    introFa: typeof value.introFa === "string" ? value.introFa : "",
    symbols: value.symbols.filter((symbol): symbol is string => typeof symbol === "string"),
    columns: columns.slice(0, 3),
  };
}
