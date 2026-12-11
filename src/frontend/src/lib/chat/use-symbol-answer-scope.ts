import { useQuery } from "@tanstack/react-query";
import { getSymbolAnswerScope } from "@/lib/chat.functions";
import { symbolScopeOf, type SymbolScope } from "@/lib/chat/symbol-answer-scope";

export const SYMBOL_ANSWER_SCOPE_QUERY_KEY = ["symbol-answer-scope"] as const;

/**
 * BUG-145: the answer scope of one symbol for its menu. One request serves every symbol (cached 30 minutes); while it
 * is loading, or when it fails, the result is undefined and the menu shows today's items.
 */
export function useSymbolAnswerScope(symbol: string): SymbolScope | undefined {
  const { data } = useQuery({
    queryKey: SYMBOL_ANSWER_SCOPE_QUERY_KEY,
    queryFn: () => getSymbolAnswerScope(),
    staleTime: 30 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  return symbolScopeOf(data, symbol);
}
