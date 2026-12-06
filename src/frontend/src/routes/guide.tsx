import { createFileRoute } from "@tanstack/react-router";
import {
  ProductGuidePage,
  type ProductGuideSource,
} from "@/components/app/product-guide/product-guide-page";
import { PRODUCT_GUIDE_TITLE } from "@/lib/product-guide/guide";

// Feature 186: the public Sapio guide. A standalone top-level route (outside `_app`), so guests open it too.
export const Route = createFileRoute("/guide")({
  validateSearch: (search: Record<string, unknown>): { source?: ProductGuideSource } => ({
    source: search.source === "desktop" || search.source === "mobile" ? search.source : undefined,
  }),
  head: () => ({ meta: [{ title: `${PRODUCT_GUIDE_TITLE} — ساپیو` }] }),
  component: GuideRoute,
});

function GuideRoute() {
  const { source } = Route.useSearch();
  return <ProductGuidePage source={source} />;
}
