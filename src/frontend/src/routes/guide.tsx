import { createFileRoute } from "@tanstack/react-router";
import {
  ProductGuidePage,
  type ProductGuideSource,
} from "@/components/app/product-guide/product-guide-page";
import { getProductGuideForPage } from "@/lib/product-guide.functions";
import type { ProductGuide } from "@/lib/product-guide/guide";
import { PRODUCT_GUIDE_QUERY_KEY } from "@/lib/product-guide/use-product-guide";
import { publicPageHead } from "@/lib/seo/head";

// Feature 186: the public Sapio guide. A standalone top-level route (outside `_app`), so guests open it too.
// Feature 193: on the server the loader reads the guide (bounded wait), so crawlers get the full text in the HTML.
// In the browser it never waits: the page reads the guide itself, exactly as before.
export const Route = createFileRoute("/guide")({
  validateSearch: (search: Record<string, unknown>): { source?: ProductGuideSource } => ({
    source: search.source === "desktop" || search.source === "mobile" ? search.source : undefined,
  }),
  loader: async ({ context }): Promise<{ guide: ProductGuide | null }> => {
    const cached = context.queryClient.getQueryData<ProductGuide>(PRODUCT_GUIDE_QUERY_KEY);
    if (cached) return { guide: cached };
    if (typeof window !== "undefined") return { guide: null };
    return { guide: await getProductGuideForPage() };
  },
  head: () => publicPageHead("/guide"),
  component: GuideRoute,
});

function GuideRoute() {
  const { source } = Route.useSearch();
  const { guide } = Route.useLoaderData();
  return <ProductGuidePage source={source} initialGuide={guide} />;
}
