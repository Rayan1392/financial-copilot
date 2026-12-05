import { Fragment } from "react";
import { questionDisplayParts, type CatalogQuestion } from "@/lib/chat/question-catalog";

/**
 * The text of a catalog question (Feature 183): its slot is drawn as a dashed pill («نماد», «صندوق», «قرارداد»),
 * which tells the user that a value is asked for next. Shared by the web rows and the phone rows.
 */
export function QuestionPhrase({
  question,
  slotToken,
}: {
  question: CatalogQuestion;
  slotToken: string;
}) {
  const parts = questionDisplayParts(question, slotToken);
  if (parts.slotLabel === null) return <>{parts.before}</>;
  return (
    <>
      {parts.before}
      <span
        className="inline-block rounded-md border border-dashed border-muted-foreground/60 px-1.5 text-[0.85em] font-normal leading-[1.5] text-muted-foreground"
        data-testid="question-slot"
      >
        {parts.slotLabel}
      </span>
      {parts.after}
    </>
  );
}

/** Marks a question that names one fixed symbol. */
export function QuestionExampleMark({ className = "" }: { className?: string }) {
  return (
    <span
      className={`shrink-0 rounded-full bg-surface-2 px-2 text-xs leading-5 text-muted-foreground ${className}`}
      data-testid="question-example-mark"
    >
      نمونه
    </span>
  );
}

/** Marks a topic or a question added in the last 30 days. Text, not colour alone. */
export function QuestionNewMark({ className = "" }: { className?: string }) {
  return (
    <span
      className={`shrink-0 rounded-full bg-emerald-soft px-2 text-xs font-bold leading-5 emerald-ink-text ${className}`}
      data-testid="question-new-mark"
    >
      تازه
    </span>
  );
}

/**
 * «آزمایشی» beside a topic whose answers are still partial. Gold, not emerald, so it never reads as a second «تازه»;
 * outlined, so it stays quieter than the filled «تازه» mark beside it.
 */
export function TopicExperimentalMark({ className = "" }: { className?: string }) {
  return (
    <span
      className={`shrink-0 rounded-full border border-gold/45 px-2 text-xs font-bold leading-[18px] gold-ink-text ${className}`}
      data-testid="topic-experimental-mark"
    >
      آزمایشی
    </span>
  );
}

/**
 * «P/E · P/S · قیمت تعادلی» with each item isolated, so the Latin ratio names keep the right-to-left list order
 * instead of joining into one left-to-right run.
 */
export function QuestionDetail({ detail, className = "" }: { detail: string; className?: string }) {
  return (
    <span className={`text-muted-foreground ${className}`} data-testid="question-detail">
      {detail.split(" · ").map((part, index) => (
        <Fragment key={part}>
          {index > 0 && " · "}
          <bdi>{part}</bdi>
        </Fragment>
      ))}
    </span>
  );
}
