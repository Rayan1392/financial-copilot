import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { ArrowUp } from "lucide-react";
import { AssistedQueryDialog } from "@/components/app/assisted-query-dialog";
import { DEFAULT_COMPOSER_EXAMPLE } from "@/lib/chat/composer-examples";
import { useRotatingIndex } from "@/lib/chat/use-rotating-index";
import { cn } from "@/lib/utils";

interface Props {
  onSubmit: (text: string) => void;
  loading?: boolean;
  showAssistedQuery?: boolean;
  assistedQueryDisabled?: boolean;
  /** Starting text, focused with the caret at its end. Remount (change `key`) to apply a new one. */
  initialValue?: string;
  /** Selects this part of the starting text instead of placing the caret at its end, so typing replaces it. */
  initialSelection?: { start: number; end: number };
  /**
   * `docked` (default) is the composer at the bottom of a conversation, with its own padding and the fine print.
   * `inline` is the composer inside the empty new-chat page (Feature 183): no outer padding and no fine print; the
   * page shows `ComposerFinePrint` itself.
   */
  variant?: "docked" | "inline";
  /** Shown inside the composer above the text, e.g. the analysis settings bar (change «sol-deep-analysis-web-search»). */
  accessory?: ReactNode;
  /**
   * Feature 213: example questions shown in turn as the placeholder (without «مثلاً:»), every 8 s while the composer is
   * empty and not focused. One example, or none, gives a fixed placeholder.
   */
  examples?: readonly string[];
  /**
   * Feature 213: the hint line under the composer (desktop new-chat page): keys on one side and, when set, this note
   * about the examples on the other («نمونه از دیده‌بان شما»).
   */
  hint?: { examplesNote?: string | null };
}

/** The example rotates this often (Feature 213). */
export const EXAMPLE_ROTATION_MS = 8000;
/** The composer grows with its text up to this many lines, then scrolls. */
const MAX_LINES = 6;

export function PromptInput({
  onSubmit,
  loading,
  showAssistedQuery = true,
  assistedQueryDisabled = true,
  initialValue = "",
  initialSelection,
  variant = "docked",
  accessory,
  examples,
  hint,
}: Props) {
  const [value, setValue] = useState(initialValue);
  const [focused, setFocused] = useState(false);
  const ref = useRef<HTMLTextAreaElement>(null);
  const exampleList = examples && examples.length > 0 ? examples : [DEFAULT_COMPOSER_EXAMPLE];
  const exampleIndex = useRotatingIndex(
    exampleList.length,
    EXAMPLE_ROTATION_MS,
    focused || value.length > 0,
  );
  const placeholder = `مثلاً: ${exampleList[exampleIndex]}`;

  // One line when empty, growing with the text up to MAX_LINES (Feature 213: the old two-line box looked empty).
  useLayoutEffect(() => {
    const field = ref.current;
    if (!field) return;
    field.style.height = "auto";
    const lineHeight = Number.parseFloat(getComputedStyle(field).lineHeight) || 28;
    const padding =
      Number.parseFloat(getComputedStyle(field).paddingTop || "0") +
      Number.parseFloat(getComputedStyle(field).paddingBottom || "0");
    const max = lineHeight * MAX_LINES + padding;
    field.style.height = `${Math.min(field.scrollHeight, max)}px`;
    field.style.overflowY = field.scrollHeight > max ? "auto" : "hidden";
  }, [value]);

  // A seeded composer is an invitation to keep typing: focus it with the caret after the seed.
  useEffect(() => {
    const field = ref.current;
    if (!initialValue || !field) return;
    field.focus();
    field.setSelectionRange(
      initialSelection?.start ?? initialValue.length,
      initialSelection?.end ?? initialValue.length,
    );
    // The selection belongs to the seed; a new seed remounts the composer.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [initialValue]);

  function submit() {
    const text = value.trim();
    if (!text || loading) return;
    onSubmit(text);
    setValue("");
    ref.current?.focus();
  }

  const inline = variant === "inline";
  const hasText = value.trim().length > 0;
  return (
    <div className={inline ? "w-full" : "p-6 flex-shrink-0"}>
      <div className="relative max-w-3xl mx-auto">
        <div
          className={cn(
            "rounded-2xl bg-surface ring-1 ring-hairline focus-within:ring-emerald/40 transition-shadow",
            inline && "shadow-[0_8px_24px_-18px_oklch(0_0_0/0.45)]",
          )}
        >
          {accessory}
          <div className="flex items-end gap-2 p-2">
            <textarea
              ref={ref}
              value={value}
              onChange={(event) => setValue(event.target.value)}
              onFocus={() => setFocused(true)}
              onBlur={() => setFocused(false)}
              onKeyDown={(event) => {
                if (event.key === "Enter" && !event.shiftKey) {
                  event.preventDefault();
                  submit();
                }
              }}
              placeholder={placeholder}
              aria-label="پرسش خود را بنویسید"
              rows={1}
              className={`min-w-0 flex-1 self-center bg-transparent border-none resize-none px-3 py-2 text-right focus:outline-none placeholder:text-muted-foreground/70 ${inline ? "text-base leading-7" : "text-sm leading-6"}`}
            />
            {/* A permanently disabled control invites an action that cannot happen, so the assisted
                query stays hidden until a caller enables it (assistedQueryDisabled={false}). */}
            {showAssistedQuery && !assistedQueryDisabled && (
              <AssistedQueryDialog onCompose={setValue} />
            )}
            {/* Feature 213: always visible. Outlined while there is nothing to send, filled once there is. */}
            <button
              type="button"
              onClick={submit}
              disabled={!hasText || loading}
              data-state={hasText ? "ready" : "empty"}
              className={cn(
                "flex size-10 shrink-0 items-center justify-center rounded-xl border-[1.5px] border-emerald transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 disabled:cursor-not-allowed",
                hasText
                  ? "bg-emerald text-primary-foreground hover:brightness-110 disabled:opacity-60"
                  : "bg-transparent text-emerald",
              )}
              aria-label="ارسال"
            >
              <ArrowUp className="size-[18px]" />
            </button>
          </div>
        </div>
        {hint && (
          <div className="mt-2 hidden items-center justify-between gap-3 px-3 text-[11.5px] leading-5 text-muted-foreground md:flex">
            <span>{hint.examplesNote}</span>
            <span>
              <kbd className="rounded border border-hairline px-1 font-sans">Enter</kbd> ارسال ·{" "}
              <kbd className="rounded border border-hairline px-1 font-sans">Shift+Enter</kbd> خط
              جدید
            </span>
          </div>
        )}
        {!inline && <ComposerFinePrint className="mt-3" />}
      </div>
    </div>
  );
}

/**
 * The fine print under the composer. Legal notice: full muted color (no opacity) and 12px keep it at WCAG AA
 * contrast in both themes. The release version lives in the account menu (Feature 213).
 */
export function ComposerFinePrint({ className = "" }: { className?: string }) {
  return (
    <p className={`text-center text-xs leading-5 text-muted-foreground ${className}`}>
      داده‌ها و تحلیل‌ها صرفاً جنبه آموزشی دارند و توصیه سرمایه‌گذاری نیستند.
    </p>
  );
}
