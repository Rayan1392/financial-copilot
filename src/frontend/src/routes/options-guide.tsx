import { createFileRoute } from "@tanstack/react-router";
import { OptionPracticeGuideLink } from "@/components/app/option-practice/option-practice-guide-link";
import { OptionsGuidePage } from "@/components/app/options-guide/options-guide-page";
import { OPTIONS_GUIDE_FAQ } from "@/lib/options-guide/content";
import { parseOptionsGuideSearch } from "@/lib/options-guide/navigation";
import { publicPageHead } from "@/lib/seo/head";

// Feature 173: the public options learning guide. A standalone top-level route (outside `_app`), so guests open it too.
export const Route = createFileRoute("/options-guide")({
  validateSearch: parseOptionsGuideSearch,
  head: () => publicPageHead("/options-guide", { faq: OPTIONS_GUIDE_FAQ }),
  component: OptionsGuideRoute,
});

function OptionsGuideRoute() {
  const { source } = Route.useSearch();
  return <OptionsGuidePage source={source} ending={<OptionPracticeGuideLink source={source} />} />;
}
