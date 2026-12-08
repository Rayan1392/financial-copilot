import { useMemo, useState } from "react";
import { Loading, Message } from "@/components/admin/admin-ui";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import {
  helpReviewApi,
  type HelpReviewGapReason,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { Chip, EmptyState } from "./help-review-badges";
import { formatCount, gapReasonLabels, lastDaysUtc, rangeChoices } from "./help-review-format";
import { useHelpReviewLoad } from "./use-help-review-load";
import { matchesReason, type ReasonFilter } from "./help-review-model";

const reasonClasses: Record<HelpReviewGapReason, string> = {
  notInGuide: "bg-amber-50 text-amber-800 ring-amber-200",
  disliked: "bg-rose-50 text-rose-800 ring-rose-200",
  both: "bg-rose-50 text-rose-800 ring-rose-200",
};

/** Questions the guides could not answer or users disliked, grouped; a row opens its latest exchange. */
export function HelpReviewGaps({ onOpen }: { onOpen: (id: string) => void }) {
  const [days, setDays] = useState<number>(30);
  const [reason, setReason] = useState<ReasonFilter>("all");
  const range = useMemo(() => lastDaysUtc(days), [days]);
  const { data, loading, error } = useHelpReviewLoad(
    (signal) => helpReviewApi.gaps(range.fromUtc, range.toUtc, signal),
    [range.fromUtc, range.toUtc],
  );
  const groups = (data?.groups ?? []).filter((gap) => matchesReason(gap, reason));

  return (
    <section className="min-w-0 overflow-hidden rounded-2xl border border-slate-200 bg-white">
      <div className="flex flex-wrap items-center gap-1.5 border-b border-slate-100 p-3">
        {rangeChoices.slice(1).map((choice) => (
          <Chip
            key={choice.days}
            active={days === choice.days}
            onClick={() => setDays(choice.days)}
          >
            {choice.label}
          </Chip>
        ))}
        <span className="mx-1 h-4 w-px bg-slate-200" aria-hidden="true" />
        <Chip active={reason === "all"} onClick={() => setReason("all")}>
          همه
        </Chip>
        <Chip active={reason === "notInGuide"} onClick={() => setReason("notInGuide")}>
          در راهنما نبود
        </Chip>
        <Chip active={reason === "disliked"} onClick={() => setReason("disliked")}>
          👎 ناراضی
        </Chip>
        <span className="mr-auto text-xs text-slate-500">پرسش‌های یکسان کنار هم شمرده شده‌اند</span>
      </div>
      <div className="p-3 pt-0">
        <Message error={error} />
        <Loading active={loading && !data} />
        {data?.truncated && (
          <p className="mt-3 rounded-lg bg-amber-50 px-3 py-2 text-xs text-amber-800">
            فقط ۵٬۰۰۰ پرسش آخر این بازه شمرده شد؛ بازهٔ کوتاه‌تری انتخاب کنید.
          </p>
        )}
        {data && groups.length === 0 && (
          <div className="pt-3">
            <EmptyState>در این بازه کمبودی پیدا نشد.</EmptyState>
          </div>
        )}
      </div>
      {groups.length > 0 && (
        <>
          <table className="hidden w-full table-fixed text-sm md:table">
            <thead>
              <tr className="border-y border-slate-100 bg-slate-50/70 text-right text-xs text-slate-500">
                <th className="px-3 py-2 font-medium">پرسش</th>
                <th className="px-3 py-2 w-[80px] font-medium">تعداد</th>
                <th className="px-3 py-2 w-[80px] font-medium">کاربران</th>
                <th className="px-3 py-2 w-[130px] font-medium">دلیل</th>
                <th className="px-3 py-2 w-[150px] font-medium">آخرین بار</th>
              </tr>
            </thead>
            <tbody>
              {groups.map((gap) => (
                <tr
                  key={gap.sampleId}
                  onClick={() => onOpen(gap.sampleId)}
                  className="cursor-pointer border-b border-slate-50 hover:bg-emerald-50/40"
                >
                  <td className="px-3 py-2.5">
                    <button
                      type="button"
                      onClick={(event) => {
                        event.stopPropagation();
                        onOpen(gap.sampleId);
                      }}
                      className="block w-full truncate text-right hover:text-emerald-700"
                    >
                      {gap.question}
                    </button>
                  </td>
                  <td className="px-3 py-2.5 font-semibold">{formatCount(gap.count)}</td>
                  <td className="px-3 py-2.5 text-slate-600">{formatCount(gap.users)}</td>
                  <td className="px-3 py-2.5">
                    <ReasonBadge reason={gap.reason} />
                  </td>
                  <td className="whitespace-nowrap px-3 py-2.5 text-xs text-slate-500">
                    {formatTehranDateTime(gap.lastAtUtc)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <ul className="divide-y divide-slate-100 md:hidden">
            {groups.map((gap) => (
              <li key={gap.sampleId}>
                <button
                  type="button"
                  onClick={() => onOpen(gap.sampleId)}
                  className="block w-full px-3 py-3 text-right"
                >
                  <span className="line-clamp-2 block text-sm">{gap.question}</span>
                  <span className="mt-1.5 flex items-center gap-2 text-xs text-slate-500">
                    <ReasonBadge reason={gap.reason} />
                    <span>{formatCount(gap.count)} بار</span>
                    <span>·</span>
                    <span>{formatCount(gap.users)} کاربر</span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  );
}

function ReasonBadge({ reason }: { reason: HelpReviewGapReason }) {
  return (
    <span
      className={`inline-flex rounded-full px-2 py-0.5 text-[11px] font-medium ring-1 ring-inset ${reasonClasses[reason]}`}
    >
      {gapReasonLabels[reason]}
    </span>
  );
}
