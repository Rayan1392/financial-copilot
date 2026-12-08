import { useRouter } from "@tanstack/react-router";
import { BookOpenText } from "lucide-react";
import type { MouseEvent } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  HEDGE_GUIDE_PATH,
  HEDGE_GUIDE_TITLE,
  type HedgeGuideAnchor,
} from "@/lib/hedge-guide/content";
import { cn } from "@/lib/utils";

/**
 * Feature 188 change hedge-guide: «راهنمای پوشش ریسک», opening the hedge guide at a section (`#answer` from the answer
 * card, OQ-441; `#ask` from the form). It navigates in the same tab (the installed app has no tabs). A plain link where
 * no router is mounted (tests, fixtures); left out of answer pictures.
 */
export function HedgeGuideLink({
  anchor,
  className,
}: {
  anchor: HedgeGuideAnchor;
  className?: string;
}) {
  const compact = useAnswerDensity() === "compact";
  const picture = useIsAnswerPicture();
  const router = useRouter({ warn: false });
  if (picture) return null;

  function navigate(event: MouseEvent<HTMLAnchorElement>) {
    if (!router) return;
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)
      return;
    event.preventDefault();
    void router.navigate({ to: HEDGE_GUIDE_PATH, hash: anchor });
  }

  return (
    <p className={className}>
      <a
        href={`${HEDGE_GUIDE_PATH}#${anchor}`}
        onClick={navigate}
        data-testid="hedge-guide-link"
        className={cn(
          "inline-flex items-center gap-1.5 rounded-md text-sm font-semibold emerald-ink-text underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
          // 44 px on phones: always in the phone workspace, and below `sm` in the desktop chat opened on a phone.
          compact ? "min-h-11" : "min-h-11 sm:min-h-8",
        )}
      >
        <BookOpenText className="size-4 shrink-0" aria-hidden="true" />
        {HEDGE_GUIDE_TITLE}
      </a>
    </p>
  );
}
