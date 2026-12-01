import { createFileRoute } from "@tanstack/react-router";
import { OptionPracticeGuideLink } from "@/components/app/option-practice/option-practice-guide-link";
import { OptionsGuidePage } from "@/components/app/options-guide/options-guide-page";
import { OPTIONS_GUIDE_TITLE, parseOptionsGuideSearch } from "@/lib/options-guide/navigation";

// Feature 173: the public options learning guide. A standalone top-level route (outside `_app`), so guests open it too.
export const Route = createFileRoute("/options-guide")({
  validateSearch: parseOptionsGuideSearch,
  head: () => ({ meta: [{ title: `${OPTIONS_GUIDE_TITLE} — ساپیو` }] }),
  component: OptionsGuideRoute,
});

function OptionsGuideRoute() {
  const { source } = Route.useSearch();
  return <OptionsGuidePage source={source} ending={<OptionPracticeGuideLink source={source} />} />;
}
