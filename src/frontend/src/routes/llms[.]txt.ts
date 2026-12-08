import { createFileRoute } from "@tanstack/react-router";
import { llmsTxt } from "@/lib/seo/crawler-files";
import { textResponse } from "@/lib/seo/text-response";

// Feature 193: llmstxt.org index of the public guides for AI assistants.
export const Route = createFileRoute("/llms.txt")({
  server: {
    handlers: {
      GET: () => textResponse(llmsTxt(), "text/plain; charset=utf-8"),
    },
  },
});
