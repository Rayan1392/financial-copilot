import { normalizeOptionSymbol } from "@/lib/chat/option-underlyings";

/*
 * BUG-145 (FR-6/FR-7): which symbol-menu questions make sense for a symbol, from `GET /api/ai/v1/symbols/answer-scope`.
 * A fund gets its portfolio (and shareholders when traded); the industry comparison is offered only for shares with a
 * current peer comparison (P/E, P/S and equilibrium price). While the scope is loading or failed the menu keeps today's
 * items.
 */

export interface SymbolAnswerScopeResponse {
  funds: { symbol: string; isEtf: boolean }[];
  industryComparable: string[];
  generatedAtUtc?: string;
}

export type SymbolScope =
  | { kind: "fund"; isEtf: boolean }
  | { kind: "share"; industryComparable: boolean };

/** The scope of one symbol, or undefined while the response is missing (loading, failed or an older API). */
export function symbolScopeOf(
  data: SymbolAnswerScopeResponse | null | undefined,
  symbol: string,
): SymbolScope | undefined {
  if (!data || !Array.isArray(data.funds) || !Array.isArray(data.industryComparable))
    return undefined;
  const wanted = normalizeOptionSymbol(symbol);
  if (wanted.length === 0) return undefined;
  const fund = data.funds.find((item) => normalizeOptionSymbol(item.symbol) === wanted);
  if (fund) return { kind: "fund", isEtf: fund.isEtf };
  return {
    kind: "share",
    industryComparable: data.industryComparable.some(
      (item) => normalizeOptionSymbol(item) === wanted,
    ),
  };
}
