import { useEffect, useId, useRef, useState } from "react";
import { BottomSheet } from "@/components/mobile/bottom-sheet";
import { BackIcon, ChevronIcon } from "@/components/mobile/icons";
import {
  QuestionDetail,
  QuestionExampleMark,
  QuestionNewMark,
  TopicExperimentalMark,
  QuestionPhrase,
} from "@/components/app/question-phrase";
import { HedgeQuestionForm } from "@/components/app/hedge-question-form";
import { QuestionSymbolPicker } from "@/components/app/question-symbol-picker";
import {
  QUESTION_CATALOG_TITLE,
  askQuestion,
  catalogSummary,
  questionAction,
  questionTitle,
  type CatalogQuestion,
  type ComposerSeed,
  type QuestionCatalog,
} from "@/lib/chat/question-catalog";
import { cn } from "@/lib/utils";

interface QuestionCatalogSheetProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Undefined while the catalog is loading or after it failed. */
  catalog: QuestionCatalog | undefined;
  failed: boolean;
  onRetry: () => void;
  watchlistSymbols: readonly string[];
  /** Offline, or a question is being sent: rows do nothing. */
  disabled: boolean;
  /** Sends a question. */
  onAsk: (text: string) => void;
  /** Fills the composer with a question whose example the user replaces. */
  onPrefill: (seed: ComposerSeed) => void;
}

/**
 * The askable question catalog on the phone (Feature 183): a full-height bottom sheet with every topic as a section
 * of 56 px rows and a row of topic chips that jump to a section. A symbol question opens the symbol picker inside the
 * same sheet, with a way back to the list.
 */
export function QuestionCatalogSheet({
  open,
  onOpenChange,
  catalog,
  failed,
  onRetry,
  watchlistSymbols,
  disabled,
  onAsk,
  onPrefill,
}: QuestionCatalogSheetProps) {
  const [picking, setPicking] = useState<CatalogQuestion | null>(null);
  const baseId = useId();
  // The control that opened the sheet; the sheet has no trigger element of its own.
  const opener = useRef<HTMLElement | null>(null);
  // After a prefill the composer takes the focus, so the sheet must not hand it back to the opener.
  const keepFocus = useRef(false);
  const slotToken = catalog?.slotToken ?? "";
  const summary = catalog ? catalogSummary(catalog) : null;

  // Every opening starts on the list.
  useEffect(() => {
    if (!open) return;
    setPicking(null);
    keepFocus.current = false;
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
  }, [open]);

  function select(question: CatalogQuestion) {
    const action = questionAction(question, slotToken);
    if (action.kind === "pick-symbol") {
      setPicking(question);
      return;
    }
    if (action.kind === "send") onAsk(action.text);
    else {
      keepFocus.current = true;
      onPrefill(action.seed);
    }
    onOpenChange(false);
  }

  const topicElementId = (topicId: string) => `${baseId}-topic-${topicId}`;

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title={picking ? questionTitle(picking, slotToken) : QUESTION_CATALOG_TITLE}
      // A middle dot next to a Persian digit reads like a zero («· ۴» looks like «۴۰»), so a comma joins the two parts.
      description={
        picking || !summary ? undefined : [summary.size, summary.fresh].filter(Boolean).join("، ")
      }
      fullHeight
      onCloseAutoFocus={(event) => {
        event.preventDefault();
        if (!keepFocus.current && opener.current?.isConnected) opener.current.focus();
      }}
    >
      {picking ? (
        <>
          <button
            type="button"
            onClick={() => setPicking(null)}
            className="mb-1 flex min-h-12 items-center gap-1.5 rounded-xl px-2 text-m-title font-medium text-muted-foreground active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/40"
          >
            <BackIcon weight="bold" className="size-5" aria-hidden="true" />
            بازگشت به فهرست
          </button>
          {picking.slot === "hedge" ? (
            // Change 188 hedge-input-form: the hedge question opens the hedge form in the same sheet.
            <HedgeQuestionForm
              key={picking.id}
              disabled={disabled}
              onAsk={(text) => {
                onAsk(text);
                onOpenChange(false);
              }}
            />
          ) : (
            <QuestionSymbolPicker
              key={picking.id}
              question={picking}
              slotToken={slotToken}
              watchlistSymbols={watchlistSymbols}
              onPick={(symbol) => {
                onAsk(askQuestion(picking, slotToken, symbol));
                onOpenChange(false);
              }}
            />
          )}
        </>
      ) : catalog ? (
        <>
          {/* Sideways scroll belongs to the chips, not to the sheet's drag. */}
          <nav
            aria-label="پرش به موضوع"
            data-vaul-no-drag
            className="sticky top-0 z-10 -mx-2 flex gap-2 overflow-x-auto border-b border-hairline bg-background px-4 py-2.5 scrollbar-hide"
          >
            {catalog.topics.map((topic) => (
              <button
                key={topic.id}
                type="button"
                onClick={() =>
                  document
                    .getElementById(topicElementId(topic.id))
                    ?.scrollIntoView?.({ block: "start" })
                }
                className="flex min-h-11 shrink-0 items-center gap-1.5 rounded-full bg-surface px-4 text-m-sub font-medium text-foreground ring-1 ring-hairline active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
                data-testid="question-topic-chip"
              >
                {topic.title}
                {/* The same marks as the desktop topic chips, so a new or experimental topic is visible before scrolling. */}
                {topic.isNew && <QuestionNewMark />}
                {topic.experimentalNote && <TopicExperimentalMark />}
              </button>
            ))}
          </nav>
          <div className="px-2 pb-4">
            {catalog.topics.map((topic) => {
              const allNew = topic.questions.every((question) => question.isNew);
              return (
                <section
                  key={topic.id}
                  id={topicElementId(topic.id)}
                  aria-labelledby={`${topicElementId(topic.id)}-title`}
                  className="scroll-mt-16 pt-3"
                  data-testid="question-topic"
                >
                  <div className="flex min-h-10 items-center gap-2">
                    <h3
                      id={`${topicElementId(topic.id)}-title`}
                      className="text-m-title font-bold text-muted-foreground"
                    >
                      {topic.title}
                    </h3>
                    {topic.isNew && <QuestionNewMark />}
                    {topic.experimentalNote && <TopicExperimentalMark />}
                  </div>
                  {topic.experimentalNote && (
                    <p className="pb-1.5 text-m-cap text-muted-foreground">
                      {topic.experimentalNote}
                    </p>
                  )}
                  <ul>
                    {topic.questions.map((question) => (
                      <li key={question.id}>
                        <button
                          type="button"
                          onClick={() => select(question)}
                          disabled={disabled}
                          className={cn(
                            "flex min-h-14 w-full items-center gap-3 border-t border-hairline py-1.5 text-right transition-colors active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/40 disabled:opacity-50",
                          )}
                        >
                          <span className="min-w-0 flex-1">
                            <span className="block text-m-body leading-8 text-foreground">
                              <QuestionPhrase question={question} slotToken={slotToken} />
                            </span>
                            {question.detail && (
                              <QuestionDetail
                                detail={question.detail}
                                className="block text-m-cap"
                              />
                            )}
                          </span>
                          {question.isFixedExample && <QuestionExampleMark />}
                          {question.isNew && !allNew && <QuestionNewMark />}
                          <ChevronIcon
                            weight="bold"
                            className="size-5 shrink-0 text-muted-foreground"
                            aria-hidden="true"
                          />
                        </button>
                      </li>
                    ))}
                  </ul>
                </section>
              );
            })}
          </div>
        </>
      ) : failed ? (
        <div role="alert" className="px-4 py-10 text-center text-m-sub text-muted-foreground">
          <p>فهرست پرسش‌ها بارگذاری نشد.</p>
          <button
            type="button"
            onClick={onRetry}
            className="mt-3 min-h-12 rounded-xl bg-surface px-5 text-m-title font-semibold text-foreground ring-1 ring-hairline active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
          >
            تلاش دوباره
          </button>
        </div>
      ) : (
        <p role="status" className="px-4 py-10 text-center text-m-sub text-muted-foreground">
          در حال بارگذاری فهرست پرسش‌ها…
        </p>
      )}
    </BottomSheet>
  );
}
