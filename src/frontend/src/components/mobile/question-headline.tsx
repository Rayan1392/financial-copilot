import { useId } from "react";
import { OpenSheetIcon } from "@/components/mobile/icons";
import {
  QUESTION_HEADLINE,
  catalogSummary,
  type QuestionCatalog,
} from "@/lib/chat/question-catalog";

/**
 * The headline block of the phone home page (Feature 183): the question Sapio asks about itself, the size of the
 * catalog, and the button that opens the catalog sheet. It sits at the bottom of the screen, near the thumb.
 */
export function QuestionHeadline({
  catalog,
  onOpen,
}: {
  /** Undefined while the catalog is loading or after it failed; the button still opens the sheet. */
  catalog: QuestionCatalog | undefined;
  onOpen: () => void;
}) {
  const titleId = useId();
  const summary = catalog ? catalogSummary(catalog) : null;
  return (
    <section aria-labelledby={titleId} data-testid="question-headline">
      <p className="text-m-cap font-medium text-muted-foreground">دستیار هوشمند بازار سرمایه</p>
      <h1
        id={titleId}
        className="mt-1.5 text-m-display font-extrabold text-foreground text-balance"
      >
        {QUESTION_HEADLINE}
      </h1>
      {summary && (
        <p
          className="mt-2 flex flex-wrap items-center gap-x-2 gap-y-1 text-m-sub text-muted-foreground font-fanum"
          data-testid="question-catalog-summary"
        >
          <span>{summary.size}</span>
          {summary.fresh && (
            <span className="inline-flex items-center gap-1.5 rounded-full bg-emerald-soft px-2.5 py-0.5 text-m-cap font-bold emerald-ink-text">
              <span aria-hidden="true" className="size-1.5 rounded-full bg-emerald" />
              {summary.fresh}
            </span>
          )}
        </p>
      )}
      <button
        type="button"
        onClick={onOpen}
        aria-haspopup="dialog"
        className="mt-4 flex min-h-[52px] w-full items-center justify-between rounded-2xl bg-foreground px-5 text-m-body font-bold text-background transition active:opacity-85 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 focus-visible:ring-offset-2 focus-visible:ring-offset-background"
      >
        دیدن پرسش‌ها
        <OpenSheetIcon weight="bold" className="size-5" aria-hidden="true" />
      </button>
    </section>
  );
}
