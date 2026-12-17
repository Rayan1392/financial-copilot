import { LABEL_FA, type TechnicalLabel } from "@/lib/chat/technical-overview";

/*
 * Feature 199 phase 1 G2: the technical screen list (symbols meeting every condition, with one explain-why line per
 * condition). The server owns matching, order and wording; this module only validates the payload. An unknown shape
 * gives null, and the chat then shows the text answer.
 */

export interface TechnicalScreenRow {
  symbol: string;
  name: string;
  tradingDate: string;
  summaryLabel: TechnicalLabel | null;
  explanations: string[];
}

export interface TechnicalScreenCard {
  titleFa: string;
  asOf: string;
  scope: "Market" | "Watchlist";
  conditions: string[];
  rows: TechnicalScreenRow[];
  total: number;
  ineligible: number;
  disclaimer: string;
  /** A combined screen: the fundamental conditions the general scanner applied first (empty otherwise). */
  fundamentalConditions: string[];
  /** BUG-167: an empty market-wide RSI-below list names the lowest RSI of the day (null otherwise). */
  emptyHint?: string | null;
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isString = (value: unknown): value is string => typeof value === "string";
const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter(isString) : []);

function parseRow(value: unknown): TechnicalScreenRow | null {
  if (!isRecord(value) || !isString(value.symbol)) return null;
  const label =
    isString(value.summaryLabel) && value.summaryLabel in LABEL_FA
      ? (value.summaryLabel as TechnicalLabel)
      : null;
  return {
    symbol: value.symbol,
    name: isString(value.name) ? value.name : value.symbol,
    tradingDate: isString(value.tradingDate) ? value.tradingDate : "",
    summaryLabel: label,
    explanations: strings(value.explanations),
  };
}

export function parseTechnicalScreenCard(value: unknown): TechnicalScreenCard | null {
  if (
    !isRecord(value) ||
    !isString(value.titleFa) ||
    !isString(value.asOf) ||
    !isString(value.disclaimer) ||
    !Array.isArray(value.rows) ||
    typeof value.total !== "number"
  ) {
    return null;
  }
  const rows = value.rows.map(parseRow);
  if (rows.some((row) => row === null)) return null;
  return {
    titleFa: value.titleFa,
    asOf: value.asOf,
    scope: value.scope === "Watchlist" ? "Watchlist" : "Market",
    conditions: strings(value.conditions),
    rows: rows as TechnicalScreenRow[],
    total: value.total,
    ineligible: typeof value.ineligible === "number" ? value.ineligible : 0,
    disclaimer: value.disclaimer,
    fundamentalConditions: strings(value.fundamentalConditions),
    emptyHint: isString(value.emptyHint) && value.emptyHint.trim() !== "" ? value.emptyHint : null,
  };
}
