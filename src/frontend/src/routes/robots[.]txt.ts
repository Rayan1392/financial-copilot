import { createFileRoute } from "@tanstack/react-router";
import { isProductionHost, robotsTxt } from "@/lib/seo/crawler-files";
import { requestHost, textResponse } from "@/lib/seo/text-response";

// Feature 193: crawler rules. Open on sapioai.ir only; develop and local builds answer `Disallow: /`.
export const Route = createFileRoute("/robots.txt")({
  server: {
    handlers: {
      GET: ({ request }) =>
        textResponse(
          robotsTxt(isProductionHost(requestHost(request))),
          "text/plain; charset=utf-8",
        ),
    },
  },
});
