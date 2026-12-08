import { createServerFn } from "@tanstack/react-start";
import { financialCopilotPublicServerApi } from "@/integrations/financial-copilot/api-client.server";
import type { ProductGuide } from "@/lib/product-guide/guide";
import { readProductGuideWithin } from "@/lib/product-guide/read-within.server";

/** Feature 186: the public Sapio guide (`GET /api/ai/v1/guide`); guests read it too, so no sign-in is required. */
export const getProductGuide = createServerFn({ method: "GET" }).handler(async () =>
  financialCopilotPublicServerApi<ProductGuide>("/api/ai/v1/guide"),
);

/**
 * Feature 193: the guide for the /guide route loader, so the server HTML carries it for crawlers. Waits at most
 * `PRODUCT_GUIDE_SSR_TIMEOUT_MS`; null means "not now", and the page reads it in the browser as before.
 */
export const getProductGuideForPage = createServerFn({ method: "GET" }).handler(async () =>
  readProductGuideWithin(),
);
