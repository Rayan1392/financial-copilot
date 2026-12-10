import type { HelpReviewResult } from "@/integrations/financial-copilot/help-assistant-review-client";
import { resultBadgeClasses, resultLabels } from "./help-review-format";

/** `fixed`: a starter question answered with its fixed text, without the model. */
export function ResultBadge({ result, fixed }: { result: HelpReviewResult; fixed?: boolean }) {
  return (
    <span
      className={`inline-flex shrink-0 items-center rounded-full px-2 py-0.5 text-[11px] font-medium ring-1 ring-inset ${resultBadgeClasses[result]}`}
    >
      {resultLabels[result]}
      {fixed && <span className="ms-1 opacity-75">· پاسخ ثابت</span>}
    </span>
  );
}

export function FeedbackMark({ helpful }: { helpful: boolean | null }) {
  if (helpful === null) return <span className="text-slate-300">—</span>;
  return (
    <span role="img" aria-label={helpful ? "راضی" : "ناراضی"}>
      {helpful ? "👍" : "👎"}
    </span>
  );
}

/** A small rounded toggle used for range and quick-filter chips. */
export function Chip({
  active,
  onClick,
  children,
}: {
  active: boolean;
  onClick: () => void;
  children: React.ReactNode;
}) {
  return (
    <button
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={`whitespace-nowrap rounded-full border px-3 py-1 text-xs transition ${
        active
          ? "border-slate-900 bg-slate-900 text-white"
          : "border-slate-200 bg-slate-50 text-slate-600 hover:border-slate-300 hover:bg-white"
      }`}
    >
      {children}
    </button>
  );
}

export function EmptyState({ children }: { children: React.ReactNode }) {
  return (
    <p className="rounded-xl border border-dashed border-slate-200 px-4 py-8 text-center text-sm text-slate-500">
      {children}
    </p>
  );
}
