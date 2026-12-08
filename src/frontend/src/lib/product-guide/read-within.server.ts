import { financialCopilotPublicServerApi } from "@/integrations/financial-copilot/api-client.server";
import type { ProductGuide } from "@/lib/product-guide/guide";

/**
 * Feature 193: how long server rendering waits for the guide API. Past it the page is sent without the guide and the
 * browser reads it as before (Feature 186), so a slow API never holds the page.
 */
export const PRODUCT_GUIDE_SSR_TIMEOUT_MS = 3_000;

/** The product guide, or null when the API fails or is slower than the limit. No retry: the browser retries. */
export async function readProductGuideWithin(
  timeoutMs = PRODUCT_GUIDE_SSR_TIMEOUT_MS,
  read: (signal: AbortSignal) => Promise<ProductGuide> = (signal) =>
    financialCopilotPublicServerApi<ProductGuide>("/api/ai/v1/guide", { signal }),
): Promise<ProductGuide | null> {
  const controller = new AbortController();
  let timer: ReturnType<typeof setTimeout> | undefined;
  const timeout = new Promise<null>((resolve) => {
    timer = setTimeout(() => {
      controller.abort();
      resolve(null);
    }, timeoutMs);
  });
  try {
    return await Promise.race([read(controller.signal), timeout]);
  } catch (error) {
    console.warn(
      `[product-guide] server read failed; the page falls back to the browser read: ${error instanceof Error ? error.name : "unknown"}`,
    );
    return null;
  } finally {
    clearTimeout(timer);
  }
}
