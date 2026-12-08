import { useQuery } from "@tanstack/react-query";
import { getProductGuide } from "@/lib/product-guide.functions";
import type { ProductGuide } from "@/lib/product-guide/guide";

export const PRODUCT_GUIDE_QUERY_KEY = ["product-guide"] as const;

/**
 * Feature 186: one cached read of the guide; no automatic retry, the page offers «تلاش دوباره».
 * Feature 193: `initialGuide` is the guide the route loader already read on the server; with it no second read runs.
 */
export function useProductGuide(initialGuide?: ProductGuide | null) {
  return useQuery({
    queryKey: PRODUCT_GUIDE_QUERY_KEY,
    queryFn: () => getProductGuide(),
    initialData: initialGuide ?? undefined,
    staleTime: 5 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
}
