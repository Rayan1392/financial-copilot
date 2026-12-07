import { useQuery } from "@tanstack/react-query";
import { getOptionUnderlyingsDetail } from "@/lib/chat.functions";
import {
  NO_LISTED_OPTIONS,
  listedOptionsOf,
  type ListedOptions,
} from "@/lib/chat/option-underlyings";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";

export const OPTION_UNDERLYINGS_QUERY_KEY = ["option-underlyings", "detail"] as const;

/**
 * Feature 168 and Feature 188 part A: whether a symbol has listed options, and listed puts, so its option shortcuts
 * are offered only where they can answer. The rows are asked for only while option answers are available; while they
 * are loading, or when the request fails, the shortcuts stay hidden.
 */
export function useListedOptions(symbol: string): ListedOptions {
  const { optionComparison } = useChatCapabilityAvailability();
  const { data } = useQuery({
    queryKey: OPTION_UNDERLYINGS_QUERY_KEY,
    queryFn: () => getOptionUnderlyingsDetail(),
    enabled: optionComparison,
    staleTime: 30 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  if (!optionComparison) return NO_LISTED_OPTIONS;
  return listedOptionsOf(data, symbol);
}

/** Feature 168: whether a symbol has any listed option (the «اختیار خرید X» shortcut). */
export function useHasListedOptions(symbol: string): boolean {
  return useListedOptions(symbol).any;
}
