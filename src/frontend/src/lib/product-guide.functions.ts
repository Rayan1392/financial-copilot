import { createServerFn } from "@tanstack/react-start";
import { financialCopilotPublicServerApi } from "@/integrations/financial-copilot/api-client.server";
import type { ProductGuide } from "@/lib/product-guide/guide";

/** Feature 186: the public Sapio guide (`GET /api/ai/v1/guide`); guests read it too, so no sign-in is required. */
export const getProductGuide = createServerFn({ method: "GET" }).handler(async () =>
  financialCopilotPublicServerApi<ProductGuide>("/api/ai/v1/guide"),
);
