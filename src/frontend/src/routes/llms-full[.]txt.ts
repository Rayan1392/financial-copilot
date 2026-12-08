import { createFileRoute } from "@tanstack/react-router";
import { llmsFullTxt } from "@/lib/seo/crawler-files";
import { textResponse } from "@/lib/seo/text-response";
import { readProductGuideWithin } from "@/lib/product-guide/read-within.server";

// Feature 193: the full text of every public guide in one file for AI assistants (OQ-442). The product guide comes
// from the API with the same bounded wait as the /guide page; without it the file still answers, with a link instead.
export const Route = createFileRoute("/llms-full.txt")({
  server: {
    handlers: {
      GET: async () =>
        textResponse(llmsFullTxt(await readProductGuideWithin()), "text/plain; charset=utf-8"),
    },
  },
});
