import { useState, type FormEvent } from "react";
import { ChevronLeft, ChevronRight, Search } from "lucide-react";
import { Input } from "@/components/ui/input";
import { JalaliDateFilter } from "@/components/app/jalali-date-filter";
import { Loading, Message } from "@/components/admin/admin-ui";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import {
  helpReviewApi,
  helpReviewResults,
  type HelpReviewItem,
  type HelpReviewPageSize,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { toPersianDigits } from "@/lib/format/persian";
import { Chip, EmptyState, FeedbackMark, ResultBadge } from "./help-review-badges";
import { channelLabels, formatCount, formatSeconds, resultLabels } from "./help-review-format";
import { useHelpReviewLoad } from "./use-help-review-load";
import {
  defaultQuestionFilters,
  toQuestionQuery,
  userLabel,
  type QuestionFilters,
  type QuickFilter,
} from "./help-review-model";

const pageSizes: HelpReviewPageSize[] = [20, 50, 100];
const selectClass =
  "h-9 rounded-lg border border-slate-200 bg-white px-2.5 text-sm text-slate-800 outline-none focus-visible:ring-2 focus-visible:ring-emerald-200";

export function HelpReviewQuestions({
  onOpen,
  initialUser,
}: {
  onOpen: (id: string) => void;
  initialUser?: string;
}) {
  const [draft, setDraft] = useState<QuestionFilters>(() => defaultQuestionFilters(initialUser));
  const [applied, setApplied] = useState<QuestionFilters>(draft);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<HelpReviewPageSize>(20);
  const { data, loading, error } = useHelpReviewLoad(
    (signal) => helpReviewApi.interactions(toQuestionQuery(applied, page, pageSize), signal),
    [applied, page, pageSize],
  );

  function apply(next: QuestionFilters) {
    setDraft(next);
    setApplied(next);
    setPage(1);
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    apply(draft);
  }

  const chips = data?.chips;
  const invalidRange = Boolean(draft.fromDay && draft.toDay && draft.fromDay > draft.toDay);
  const quick = (value: QuickFilter, label: string, count?: number) => (
    <Chip active={applied.quick === value} onClick={() => apply({ ...draft, quick: value })}>
      {label}
      {count !== undefined && <span className="mr-1 opacity-70">({formatCount(count)})</span>}
    </Chip>
  );

  return (
    <section className="min-w-0 overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-sm shadow-slate-900/[0.02]">
      <form
        onSubmit={submit}
        aria-label="فیلتر پرسش‌های دستیار راهنما"
        className="flex flex-wrap items-end gap-2 border-b border-slate-100 p-3"
      >
        <label className="relative min-w-[200px] flex-[2_1_220px]">
          <span className="sr-only">جست‌وجو</span>
          <Search className="pointer-events-none absolute right-2.5 top-1/2 size-4 -translate-y-1/2 text-slate-400" />
          <Input
            value={draft.text}
            maxLength={200}
            placeholder="جست‌وجو در پرسش و پاسخ…"
            className="h-9 pr-8"
            onChange={(event) => setDraft({ ...draft, text: event.target.value })}
          />
        </label>
        <div className="w-[132px]">
          <JalaliDateFilter
            label="از"
            ariaLabel="از تاریخ"
            value={draft.fromDay}
            onChange={(fromDay) => setDraft({ ...draft, fromDay })}
          />
        </div>
        <div className="w-[132px]">
          <JalaliDateFilter
            label="تا"
            ariaLabel="تا تاریخ"
            value={draft.toDay}
            onChange={(toDay) => setDraft({ ...draft, toDay })}
          />
        </div>
        <select
          aria-label="نتیجه"
          className={selectClass}
          value={draft.result}
          onChange={(event) =>
            setDraft({ ...draft, result: event.target.value as QuestionFilters["result"] })
          }
        >
          <option value="">نتیجه: همه</option>
          {helpReviewResults.map((result) => (
            <option key={result} value={result}>
              {resultLabels[result]}
            </option>
          ))}
        </select>
        <select
          aria-label="بازخورد"
          className={selectClass}
          value={draft.feedback}
          onChange={(event) =>
            setDraft({ ...draft, feedback: event.target.value as QuestionFilters["feedback"] })
          }
        >
          <option value="">بازخورد: همه</option>
          <option value="up">👍 راضی</option>
          <option value="down">👎 ناراضی</option>
          <option value="none">بدون بازخورد</option>
        </select>
        <select
          aria-label="کانال"
          className={selectClass}
          value={draft.channel}
          onChange={(event) =>
            setDraft({ ...draft, channel: event.target.value as QuestionFilters["channel"] })
          }
        >
          <option value="">کانال: همه</option>
          <option value="web">وب</option>
          <option value="mobile">موبایل</option>
          <option value="telegram-support">پشتیبانی تلگرام</option>
        </select>
        <Input
          aria-label="کاربر"
          value={draft.user}
          maxLength={200}
          placeholder="کاربر: نام، ایمیل یا شماره"
          className="h-9 min-w-[160px] flex-[1_1_170px]"
          onChange={(event) => setDraft({ ...draft, user: event.target.value })}
        />
        <button
          type="submit"
          disabled={invalidRange}
          className="h-9 rounded-lg bg-slate-900 px-4 text-sm font-medium text-white disabled:opacity-50"
        >
          اعمال
        </button>
        <button
          type="button"
          onClick={() => apply(defaultQuestionFilters())}
          className="h-9 rounded-lg px-3 text-sm text-slate-600 hover:bg-slate-100"
        >
          پاک کردن
        </button>
      </form>

      <div className="flex flex-wrap items-center gap-1.5 px-3 py-2.5">
        {quick("all", "همه")}
        {quick("down", "👎 ناراضی", chips?.down)}
        {quick("notInGuide", "در راهنما نبود", chips?.notInGuide)}
        {quick("failures", "خطا و محدودیت", chips?.failures)}
        {quick("slow", "کند (بیش از ۱۰ ث)", chips?.slow)}
        <span className="mr-auto text-xs text-slate-500">
          {data ? `${formatCount(data.totalCount)} پرسش` : ""}
        </span>
      </div>

      {invalidRange && <Message error="تاریخ شروع باید پیش از تاریخ پایان باشد." />}
      {error && (
        <div className="px-3">
          <Message error={error} />
        </div>
      )}
      <Loading active={loading && !data} />
      {data && data.items.length === 0 && (
        <div className="p-3">
          <EmptyState>پرسشی با این فیلترها پیدا نشد.</EmptyState>
        </div>
      )}
      {data && data.items.length > 0 && (
        <div className={loading ? "opacity-60 transition-opacity" : ""}>
          <QuestionTable items={data.items} onOpen={onOpen} />
          <QuestionCards items={data.items} onOpen={onOpen} />
          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 px-3 py-2.5 text-xs text-slate-500">
            <span>
              صفحهٔ {toPersianDigits(data.page)} از {toPersianDigits(Math.max(1, data.totalPages))}
            </span>
            <div className="flex items-center gap-2">
              <select
                aria-label="تعداد در صفحه"
                className={`${selectClass} h-8 text-xs`}
                value={pageSize}
                onChange={(event) => {
                  setPageSize(Number(event.target.value) as HelpReviewPageSize);
                  setPage(1);
                }}
              >
                {pageSizes.map((size) => (
                  <option key={size} value={size}>
                    {toPersianDigits(size)} در صفحه
                  </option>
                ))}
              </select>
              <button
                type="button"
                aria-label="صفحهٔ قبل"
                disabled={page <= 1}
                onClick={() => setPage(page - 1)}
                className="rounded-lg border border-slate-200 p-1.5 disabled:opacity-40"
              >
                <ChevronRight className="size-4" />
              </button>
              <button
                type="button"
                aria-label="صفحهٔ بعد"
                disabled={page >= data.totalPages}
                onClick={() => setPage(page + 1)}
                className="rounded-lg border border-slate-200 p-1.5 disabled:opacity-40"
              >
                <ChevronLeft className="size-4" />
              </button>
            </div>
          </div>
        </div>
      )}
    </section>
  );
}

function QuestionTable({
  items,
  onOpen,
}: {
  items: HelpReviewItem[];
  onOpen: (id: string) => void;
}) {
  return (
    <table className="hidden w-full table-fixed text-sm md:table">
      <thead>
        <tr className="border-y border-slate-100 bg-slate-50/70 text-right text-xs text-slate-500">
          <th className="px-3 py-2 w-[150px] font-medium">زمان</th>
          <th className="px-3 py-2 w-[150px] font-medium">کاربر</th>
          <th className="px-3 py-2 font-medium">پرسش</th>
          <th className="px-3 py-2 w-[140px] font-medium">نتیجه</th>
          <th className="px-3 py-2 w-[80px] font-medium">بازخورد</th>
          <th className="px-3 py-2 w-[110px] font-medium">زمان پاسخ</th>
        </tr>
      </thead>
      <tbody>
        {items.map((item) => (
          <tr
            key={item.id}
            onClick={() => onOpen(item.id)}
            className="cursor-pointer border-b border-slate-50 hover:bg-emerald-50/40"
          >
            <td className="whitespace-nowrap px-3 py-2.5 text-xs text-slate-500">
              {formatTehranDateTime(item.createdAtUtc)}
            </td>
            <td className="truncate px-3 py-2.5 text-slate-700">{userLabel(item)}</td>
            <td className="px-3 py-2.5">
              <button
                type="button"
                onClick={(event) => {
                  event.stopPropagation();
                  onOpen(item.id);
                }}
                className="block w-full truncate text-right text-slate-900 hover:text-emerald-700"
              >
                {item.question}
              </button>
            </td>
            <td className="px-3 py-2.5">
              <ResultBadge result={item.result} fixed={item.fixedAnswer} />
            </td>
            <td className="px-3 py-2.5">
              <FeedbackMark helpful={item.helpful} />
            </td>
            <td className="whitespace-nowrap px-3 py-2.5 text-xs text-slate-500">
              {formatSeconds(item.latencyMilliseconds)}
              {item.channel !== "web" && (
                <span className="mr-1.5 text-slate-400">
                  · {channelLabels[item.channel] ?? item.channel}
                </span>
              )}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function QuestionCards({
  items,
  onOpen,
}: {
  items: HelpReviewItem[];
  onOpen: (id: string) => void;
}) {
  return (
    <ul className="divide-y divide-slate-100 md:hidden">
      {items.map((item) => (
        <li key={item.id}>
          <button
            type="button"
            onClick={() => onOpen(item.id)}
            className="block w-full px-3 py-3 text-right"
          >
            <span className="flex items-center justify-between gap-2 text-xs text-slate-500">
              <span>{formatTehranDateTime(item.createdAtUtc)}</span>
              <ResultBadge result={item.result} fixed={item.fixedAnswer} />
            </span>
            <span className="mt-1.5 line-clamp-2 block text-sm text-slate-900">
              {item.question}
            </span>
            <span className="mt-1.5 flex items-center gap-2 text-xs text-slate-500">
              <span className="truncate">{userLabel(item)}</span>
              <span>·</span>
              <span>{formatSeconds(item.latencyMilliseconds)}</span>
              <FeedbackMark helpful={item.helpful} />
            </span>
          </button>
        </li>
      ))}
    </ul>
  );
}
