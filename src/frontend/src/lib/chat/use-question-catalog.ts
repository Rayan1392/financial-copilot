import { useQuery } from "@tanstack/react-query";
import { getQuestionCatalog } from "@/lib/chat.functions";

export const QUESTION_CATALOG_QUERY_KEY = ["question-catalog"] as const;

/**
 * Feature 183: the questions the assistant answers now. One cached read for the page; a failure never blocks the
 * composer, so there is no automatic retry and the caller offers `refetch` as «تلاش دوباره».
 */
export function useQuestionCatalog() {
  return useQuery({
    queryKey: QUESTION_CATALOG_QUERY_KEY,
    queryFn: () => getQuestionCatalog(),
    staleTime: 5 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
}
