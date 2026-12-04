import { useEffect, useId, useRef, type ReactNode } from "react";
import { AskHelpIcon, SendIcon } from "@/components/mobile/icons";
import { useMediaQuery } from "@/hooks/use-media-query";
import { cn } from "@/lib/utils";

interface MobileComposerProps {
  value: string;
  onChange: (value: string) => void;
  /** Called with the trimmed text. The parent clears or keeps the value; a failed send restores it. */
  onSubmit: (text: string) => void;
  pending: boolean;
  online: boolean;
  /** Shown above the field, e.g. the analysis settings bar (change «sol-deep-analysis-web-search»). */
  accessory?: ReactNode;
  /** Feature 183: shows the «چه بپرسم؟» button, which opens the askable question catalog. */
  onOpenQuestions?: () => void;
  /**
   * Feature 183: focuses the field and selects this part of the value, so typing replaces it. Applied once per
   * `version`; set it together with the value.
   */
  selection?: { start: number; end: number; version: number };
}

/** An example question, so the empty composer also shows how to ask. */
export const COMPOSER_PLACEHOLDER = "عملکرد مالی فصلی فملی را بررسی کن";

/**
 * Feature 183: beside the «چه بپرسم؟» button the field is narrower and the catalog already shows how to ask, so the
 * placeholder is one short line.
 */
export const COMPOSER_SHORT_PLACEHOLDER = "پرسش خود را بنویسید…";

const MAX_ROWS = 6;
const LINE_HEIGHT_PX = 28;

/**
 * Docked mobile composer (Feature 153 T08). Controlled, so a failed send can put the text back.
 * On touch screens Enter inserts a newline and only the button sends; hardware keyboards send on Enter.
 */
export function MobileComposer({
  value,
  onChange,
  onSubmit,
  pending,
  online,
  accessory,
  onOpenQuestions,
  selection,
}: MobileComposerProps) {
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const hintId = useId();
  const coarsePointer = useMediaQuery("(pointer: coarse)");
  const text = value.trim();
  const disabled = !text || pending || !online;

  useEffect(() => {
    const textarea = textareaRef.current;
    if (!textarea) return;
    textarea.style.height = "auto";
    textarea.style.height = `${Math.min(textarea.scrollHeight, LINE_HEIGHT_PX * MAX_ROWS + 20)}px`;
  }, [value]);

  const selectionVersion = selection?.version;
  useEffect(() => {
    const textarea = textareaRef.current;
    if (!textarea || !selection) return;
    textarea.focus();
    textarea.setSelectionRange(selection.start, selection.end);
    // Applied once per version; the range belongs to the value set with it.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selectionVersion]);

  function submit() {
    if (disabled) return;
    onSubmit(text);
  }

  return (
    <div className="shrink-0 border-t border-hairline bg-background px-3 pt-2 pb-[max(8px,env(safe-area-inset-bottom))]">
      {accessory && <div className="mx-auto max-w-2xl">{accessory}</div>}
      <form
        className="mx-auto flex max-w-2xl items-end gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          submit();
        }}
      >
        {onOpenQuestions && (
          <button
            type="button"
            onClick={onOpenQuestions}
            aria-label="چه بپرسم؟"
            aria-haspopup="dialog"
            className="flex size-12 shrink-0 items-center justify-center rounded-full bg-emerald-soft emerald-ink-text transition active:opacity-80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40 focus-visible:ring-offset-2 focus-visible:ring-offset-background"
          >
            <AskHelpIcon weight="bold" className="size-6" aria-hidden="true" />
          </button>
        )}
        <label htmlFor={`${hintId}-input`} className="sr-only">
          پرسش خود را بنویسید
        </label>
        <textarea
          id={`${hintId}-input`}
          ref={textareaRef}
          rows={1}
          value={value}
          // While empty, "auto" resolves to left-to-right and puts the Persian placeholder on the left edge.
          dir={value ? "auto" : "rtl"}
          onChange={(event) => onChange(event.target.value)}
          onKeyDown={(event) => {
            if (event.key !== "Enter" || event.shiftKey || coarsePointer) return;
            event.preventDefault();
            submit();
          }}
          enterKeyHint={coarsePointer ? "enter" : "send"}
          placeholder={onOpenQuestions ? COMPOSER_SHORT_PLACEHOLDER : COMPOSER_PLACEHOLDER}
          className="min-h-12 flex-1 resize-none rounded-3xl bg-surface px-4 py-2.5 text-m-body leading-7 text-foreground ring-1 ring-hairline placeholder:text-muted-foreground/70 focus:outline-none focus:ring-2 focus:ring-emerald/40"
        />
        <button
          type="submit"
          disabled={disabled}
          aria-label="ارسال"
          aria-describedby={!online ? `${hintId}-offline` : undefined}
          className={cn(
            "flex size-12 shrink-0 items-center justify-center rounded-full bg-emerald text-primary-foreground transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40 focus-visible:ring-offset-2 focus-visible:ring-offset-background",
            "disabled:cursor-not-allowed disabled:opacity-40",
          )}
        >
          <SendIcon weight="bold" className="size-6" aria-hidden="true" />
        </button>
      </form>
      {!online ? (
        <p id={`${hintId}-offline`} className="mt-1.5 text-center text-m-cap text-gold">
          برای ارسال پرسش به اینترنت نیاز است
        </p>
      ) : (
        <p className="mt-1.5 text-center text-m-cap text-muted-foreground">
          صرفاً جنبه آموزشی؛ توصیه سرمایه‌گذاری نیست
        </p>
      )}
    </div>
  );
}
