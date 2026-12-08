import { createFileRoute } from "@tanstack/react-router";
import { SupportPage } from "@/components/app/support/support-page";
import { publicPageHead } from "@/lib/seo/head";
import { parseSupportSource, type SupportSource } from "@/lib/support/channels";

// Feature 192: the public support page. A standalone top-level route (outside `_app`), so guests open it too.
export const Route = createFileRoute("/support")({
  validateSearch: (search: Record<string, unknown>): { source?: SupportSource } => ({
    source: parseSupportSource(search.source),
  }),
  head: () => publicPageHead("/support"),
  component: SupportRoute,
});

function SupportRoute() {
  const { source } = Route.useSearch();
  return <SupportPage source={source} />;
}
