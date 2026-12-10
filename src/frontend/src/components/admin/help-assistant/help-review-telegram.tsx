import { useState } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { Loading, Message } from "@/components/admin/admin-ui";
import { showError } from "@/components/admin/admin-errors";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import {
  helpReviewApi,
  type SupportConversation,
  type SupportConversationState,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { toPersianDigits } from "@/lib/format/persian";
import { Chip, EmptyState } from "./help-review-badges";
import { formatCount } from "./help-review-format";
import { useHelpReviewLoad } from "./use-help-review-load";
import {
  resumeOutcomeLines,
  toSupportConversationQuery,
  type ResumeOutcomeLine,
  type SupportStateFilter,
} from "./help-review-model";

// Feature 197: the «پشتیبانی تلگرام» tab. One row per @SapioAI_Support chat: AI state, whether a colleague is needed,
// and pause/resume. Message text is never shown here; the conversation itself lives in Telegram.

const stateLabels: Record<SupportConversationState, string> = {
  active: "پاسخ خودکار فعال",
  pausedByHumanReply: "مکث (پاسخ همکار)",
  pausedByAdmin: "مکث (ادمین)",
};

const stateClasses: Record<SupportConversationState, string> = {
  active: "bg-emerald-50 text-emerald-800 ring-emerald-200",
  pausedByHumanReply: "bg-amber-50 text-amber-800 ring-amber-200",
  pausedByAdmin: "bg-slate-100 text-slate-700 ring-slate-200",
};

const pageSizes = [20, 50] as const;
const selectClass =
  "h-8 rounded-lg border border-slate-200 bg-white px-2.5 text-xs text-slate-800 outline-none focus-visible:ring-2 focus-visible:ring-emerald-200";

export function HelpReviewTelegram() {
  const [stateFilter, setStateFilter] = useState<SupportStateFilter>("all");
  const [needsHuman, setNeedsHuman] = useState(false);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<20 | 50>(20);
  const [reload, setReload] = useState(0);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [resumeLine, setResumeLine] = useState<ResumeOutcomeLine | null>(null);
  const { data, loading, error } = useHelpReviewLoad(
    (signal) =>
      helpReviewApi.telegramConversations(
        toSupportConversationQuery(stateFilter, needsHuman, page, pageSize),
        signal,
      ),
    [stateFilter, needsHuman, page, pageSize, reload],
  );

  function filterBy(next: SupportStateFilter) {
    setStateFilter(next);
    setPage(1);
  }

  async function act(item: SupportConversation) {
    setBusyId(item.id);
    setActionError(null);
    setResumeLine(null);
    try {
      if (item.state === "active") await helpReviewApi.pauseTelegramConversation(item.id);
      else {
        const result = await helpReviewApi.resumeTelegramConversation(item.id);
        setResumeLine(resumeOutcomeLines[result?.outcome] ?? resumeOutcomeLines.nothing_waiting);
      }
      setReload((value) => value + 1);
    } catch (reason) {
      setActionError(showError(reason));
    } finally {
      setBusyId(null);
    }
  }

  return (
    <section className="min-w-0 overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-sm shadow-slate-900/[0.02]">
      {data && !data.enabled && (
        <p className="border-b border-amber-100 bg-amber-50 px-3 py-2 text-xs text-amber-800">
          پاسخ خودکار پشتیبانی تلگرام خاموش است. گفت‌وگوهای قبلی برای بررسی نمایش داده می‌شوند.
        </p>
      )}
      <div
        role="group"
        aria-label="فیلتر گفت‌وگوهای پشتیبانی تلگرام"
        className="flex flex-wrap items-center gap-1.5 border-b border-slate-100 p-3"
      >
        <Chip active={stateFilter === "all"} onClick={() => filterBy("all")}>
          همه
        </Chip>
        <Chip active={stateFilter === "active"} onClick={() => filterBy("active")}>
          فعال
        </Chip>
        <Chip active={stateFilter === "paused"} onClick={() => filterBy("paused")}>
          در مکث
        </Chip>
        <span className="mx-1 h-4 w-px bg-slate-200" aria-hidden />
        <Chip
          active={needsHuman}
          onClick={() => {
            setNeedsHuman(!needsHuman);
            setPage(1);
          }}
        >
          نیاز به همکار
          {data && data.needsHumanCount > 0 && (
            <span className="mr-1 opacity-70">({formatCount(data.needsHumanCount)})</span>
          )}
        </Chip>
      </div>
      {resumeLine && (
        <p
          role="status"
          className={`border-b px-3 py-2 text-xs ${
            resumeLine.tone === "ok"
              ? "border-emerald-100 bg-emerald-50 text-emerald-800"
              : resumeLine.tone === "warn"
                ? "border-amber-100 bg-amber-50 text-amber-800"
                : "border-slate-100 bg-slate-50 text-slate-700"
          }`}
        >
          {resumeLine.text}
        </p>
      )}
      {(error || actionError) && (
        <div className="p-3">
          <Message error={error ?? actionError} />
        </div>
      )}
      <Loading active={loading && !data} />
      {data && data.items.length === 0 && (
        <div className="p-3">
          <EmptyState>گفت‌وگویی با این فیلترها پیدا نشد.</EmptyState>
        </div>
      )}
      {data && data.items.length > 0 && (
        <div className={loading ? "opacity-60 transition-opacity" : ""}>
          <ConversationTable items={data.items} busyId={busyId} onAct={act} />
          <ConversationCards items={data.items} busyId={busyId} onAct={act} />
          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 px-3 py-2.5 text-xs text-slate-500">
            <span>
              {formatCount(data.totalCount)} گفت‌وگو · صفحهٔ {toPersianDigits(data.page)} از{" "}
              {toPersianDigits(Math.max(1, data.totalPages))}
            </span>
            <div className="flex items-center gap-2">
              <select
                aria-label="تعداد در صفحه"
                className={selectClass}
                value={pageSize}
                onChange={(event) => {
                  setPageSize(Number(event.target.value) as 20 | 50);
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

function StateBadge({ item }: { item: SupportConversation }) {
  return (
    <span className="inline-flex flex-wrap items-center gap-1">
      <span
        className={`inline-flex shrink-0 items-center rounded-full px-2 py-0.5 text-[11px] font-medium ring-1 ring-inset ${stateClasses[item.state]}`}
      >
        {stateLabels[item.state]}
      </span>
      {item.needsHuman && (
        <span className="inline-flex shrink-0 items-center rounded-full bg-rose-50 px-2 py-0.5 text-[11px] font-medium text-rose-700 ring-1 ring-inset ring-rose-200">
          نیاز به همکار
        </span>
      )}
      {item.hasWaitingQuestion && (
        <span
          title="مشتری در مکث پیامی فرستاده؛ «ادامهٔ پاسخ خودکار» اگر کمتر از ۶۰ دقیقه گذشته باشد به آن پاسخ می‌دهد."
          className="inline-flex shrink-0 items-center rounded-full bg-sky-50 px-2 py-0.5 text-[11px] font-medium text-sky-800 ring-1 ring-inset ring-sky-200"
        >
          پیام منتظر
        </span>
      )}
    </span>
  );
}

function pausedUntil(item: SupportConversation) {
  if (item.state !== "pausedByHumanReply" || !item.pausedUntilUtc) return null;
  return `تا ${formatTehranDateTime(item.pausedUntilUtc)}`;
}

function ActionButton({
  item,
  busy,
  onAct,
}: {
  item: SupportConversation;
  busy: boolean;
  onAct: (item: SupportConversation) => void;
}) {
  const pause = item.state === "active";
  return (
    <button
      type="button"
      disabled={busy}
      onClick={() => onAct(item)}
      aria-label={`${pause ? "توقف" : "ادامهٔ"} پاسخ خودکار برای ${item.displayName ?? "این گفت‌وگو"}`}
      className={`whitespace-nowrap rounded-lg border px-2.5 py-1 text-xs transition disabled:opacity-50 ${
        pause
          ? "border-slate-200 text-slate-700 hover:bg-slate-50"
          : "border-emerald-200 bg-emerald-50 text-emerald-800 hover:bg-emerald-100"
      }`}
    >
      {pause ? "توقف پاسخ خودکار" : "ادامهٔ پاسخ خودکار"}
    </button>
  );
}

function name(item: SupportConversation) {
  return item.displayName || "کاربر تلگرام";
}

function ConversationTable({
  items,
  busyId,
  onAct,
}: {
  items: SupportConversation[];
  busyId: string | null;
  onAct: (item: SupportConversation) => void;
}) {
  return (
    <table className="hidden w-full table-fixed text-sm md:table">
      <thead>
        <tr className="border-y border-slate-100 bg-slate-50/70 text-right text-xs text-slate-500">
          <th className="px-3 py-2 font-medium">مخاطب</th>
          <th className="px-3 py-2 w-[260px] font-medium">وضعیت</th>
          <th className="px-3 py-2 w-[150px] font-medium">آخرین پیام کاربر</th>
          <th className="px-3 py-2 w-[150px] font-medium">آخرین پاسخ همکار</th>
          <th className="px-3 py-2 w-[90px] font-medium">پاسخ امروز</th>
          <th className="px-3 py-2 w-[150px] font-medium">
            <span className="sr-only">اقدام</span>
          </th>
        </tr>
      </thead>
      <tbody>
        {items.map((item) => (
          <tr key={item.id} className="border-b border-slate-50">
            <td className="truncate px-3 py-2.5 text-slate-900">{name(item)}</td>
            <td className="px-3 py-2.5">
              <StateBadge item={item} />
              {pausedUntil(item) && (
                <span className="mt-0.5 block text-[11px] text-slate-400">{pausedUntil(item)}</span>
              )}
            </td>
            <td className="whitespace-nowrap px-3 py-2.5 text-xs text-slate-500">
              {item.lastCustomerMessageAtUtc
                ? formatTehranDateTime(item.lastCustomerMessageAtUtc)
                : "—"}
            </td>
            <td className="whitespace-nowrap px-3 py-2.5 text-xs text-slate-500">
              {item.lastHumanReplyAtUtc ? formatTehranDateTime(item.lastHumanReplyAtUtc) : "—"}
            </td>
            <td className="px-3 py-2.5 text-xs text-slate-600">{formatCount(item.answersToday)}</td>
            <td className="px-3 py-2.5 text-left">
              <ActionButton item={item} busy={busyId === item.id} onAct={onAct} />
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function ConversationCards({
  items,
  busyId,
  onAct,
}: {
  items: SupportConversation[];
  busyId: string | null;
  onAct: (item: SupportConversation) => void;
}) {
  return (
    <ul className="divide-y divide-slate-100 md:hidden">
      {items.map((item) => (
        <li key={item.id} className="space-y-1.5 px-3 py-3">
          <span className="flex items-center justify-between gap-2">
            <span className="truncate text-sm text-slate-900">{name(item)}</span>
            <ActionButton item={item} busy={busyId === item.id} onAct={onAct} />
          </span>
          <StateBadge item={item} />
          <span className="block text-xs text-slate-500">
            {item.lastCustomerMessageAtUtc
              ? `آخرین پیام ${formatTehranDateTime(item.lastCustomerMessageAtUtc)}`
              : "بدون پیام"}{" "}
            · {formatCount(item.answersToday)} پاسخ امروز
            {pausedUntil(item) && ` · مکث ${pausedUntil(item)}`}
          </span>
        </li>
      ))}
    </ul>
  );
}
