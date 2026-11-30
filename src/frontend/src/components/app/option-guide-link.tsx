import { useRouter } from "@tanstack/react-router";
import { BookOpenText } from "lucide-react";
import type { MouseEvent } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  OPTIONS_GUIDE_CARD_ANCHOR,
  OPTIONS_GUIDE_PATH,
  OPTIONS_GUIDE_TITLE,
  optionsGuideHref,
  type OptionsGuideCardKind,
} from "@/lib/options-guide/navigation";
import { cn } from "@/lib/utils";

/**
 * Feature 173: the last footer line of every option card, «راهنما و آموزش اختیار معامله», opening the guide at the
 * section that explains the card. It navigates in the same tab (the installed app has no tabs) with the workspace the
 * reader is in, so «بازگشت به ساپیو» returns to this answer. A plain link where no router is mounted (tests,
 * fixtures); left out of answer pictures.
 */
export function OptionGuideLink({ kind }: { kind: OptionsGuideCardKind }) {
  const compact = useAnswerDensity() === "compact";
  const picture = useIsAnswerPicture();
  const router = useRouter({ warn: false });
  if (picture) return null;

  const source = compact ? "mobile" : "desktop";
  const anchor = OPTIONS_GUIDE_CARD_ANCHOR[kind];

  function navigate(event: MouseEvent<HTMLAnchorElement>) {
    if (!router) return;
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)
      return;
    event.preventDefault();
    void router.navigate({ to: OPTIONS_GUIDE_PATH, search: { source }, hash: anchor });
  }

  return (
    <p>
      <a
        href={optionsGuideHref(source, anchor)}
        onClick={navigate}
        data-testid="option-guide-link"
        className={cn(
          "inline-flex items-center gap-1.5 rounded-md text-sm font-semibold emerald-ink-text underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
          // 44 px on phones: always in the phone workspace, and below `sm` in the desktop chat opened on a phone.
          compact ? "min-h-11" : "min-h-11 sm:min-h-8",
        )}
      >
        <BookOpenText className="size-4 shrink-0" aria-hidden="true" />
        {OPTIONS_GUIDE_TITLE}
      </a>
    </p>
  );
}
