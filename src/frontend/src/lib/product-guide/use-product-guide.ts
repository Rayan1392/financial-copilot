import { useQuery } from "@tanstack/react-query";
import { getProductGuide } from "@/lib/product-guide.functions";

export const PRODUCT_GUIDE_QUERY_KEY = ["product-guide"] as const;

/** Feature 186: one cached read of the guide; no automatic retry, the page offers «تلاش دوباره». */
export function useProductGuide() {
  return useQuery({
    queryKey: PRODUCT_GUIDE_QUERY_KEY,
    queryFn: () => getProductGuide(),
    staleTime: 5 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
}
