import { createFileRoute } from "@tanstack/react-router";
import { sitemapXml } from "@/lib/seo/crawler-files";
import { textResponse } from "@/lib/seo/text-response";

// Feature 193: the public pages for search engines.
export const Route = createFileRoute("/sitemap.xml")({
  server: {
    handlers: {
      GET: () => textResponse(sitemapXml(), "application/xml; charset=utf-8"),
    },
  },
});
