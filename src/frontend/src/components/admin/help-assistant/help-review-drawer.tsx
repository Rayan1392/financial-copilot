import { ExternalLink } from "lucide-react";
import { Sheet, SheetContent, SheetDescription, SheetTitle } from "@/components/ui/sheet";
import { Loading, Message } from "@/components/admin/admin-ui";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import { useIsMobile } from "@/hooks/use-mobile";
import type { AdminConversationLogUser } from "@/integrations/financial-copilot/admin-client";
import { helpReviewApi } from "@/integrations/financial-copilot/help-assistant-review-client";
import { formatNumber, toPersianDigits } from "@/lib/format/persian";
import { FeedbackMark, ResultBadge } from "./help-review-badges";
import { channelLabels, formatSeconds } from "./help-review-format";
import { userLabel } from "./help-review-model";
import { useHelpReviewLoad } from "./use-help-review-load";

export type OpenReviewUser = (user: AdminConversationLogUser, trigger: HTMLButtonElement) => void;

/** One stored exchange: a side sheet on desktop, a bottom sheet on phones. */
export function HelpReviewDrawer({
  id,
  onClose,
  onOpen,
  onOpenUser,
}: {
  id: string | null;
  onClose: () => void;
  onOpen: (id: string) => void;
  onOpenUser?: OpenReviewUser;
}) {
  const mobile = useIsMobile();
  return (
    <Sheet open={id !== null} onOpenChange={(open) => !open && onClose()}>
      <SheetContent
        side={mobile ? "bottom" : "left"}
        dir="rtl"
        className={`light scheme-light overflow-y-auto bg-white p-5 text-slate-900 ${
          mobile ? "max-h-[85dvh] rounded-t-2xl" : "w-full sm:max-w-[460px]"
        }`}
      >
        <SheetTitle className="pr-8 text-base">جزئیات پرسش</SheetTitle>
        <SheetDescription className="sr-only">
          پرسش، پاسخ و اطلاعات فنی یک پرسش از دستیار راهنما
        </SheetDescription>
        {id && <DrawerBody key={id} id={id} onOpen={onOpen} onOpenUser={onOpenUser} />}
      </SheetContent>
    </Sheet>
  );
}

function DrawerBody({
  id,
  onOpen,
  onOpenUser,
}: {
  id: string;
  onOpen: (id: string) => void;
  onOpenUser?: OpenReviewUser;
}) {
  const { data, loading, error } = useHelpReviewLoad(
    (signal) => helpReviewApi.interaction(id, signal),
    [id],
  );
  if (loading && !data) return <Loading active />;
  if (error || !data) return <Message error={error ?? "این پرسش پیدا نشد."} />;

  const dash = (value: string | number | null | undefined) =>
    value === null || value === undefined || value === "" ? "—" : value;
  const rows: [string, React.ReactNode][] = [
    [
      "نتیجه",
      <span className="flex flex-wrap items-center gap-2">
        <ResultBadge result={data.result} fixed={data.outcome === "fixed_answer"} />{" "}
        <span className="text-slate-500">بازخورد</span> <FeedbackMark helpful={data.helpful} />
      </span>,
    ],
    [
      "دلیل خطا",
      <span dir="ltr" className="font-mono text-xs">
        {dash(data.failureReason)}
      </span>,
    ],
    [
      "مدل",
      data.model
        ? `${data.provider ?? ""} · ${data.model}${data.usedFallback ? " (جایگزین)" : ""}`
        : "—",
    ],
    ["تعداد تماس", data.attempts > 0 ? toPersianDigits(data.attempts) : "—"],
    [
      "توکن",
      data.inputTokens + data.outputTokens > 0
        ? `ورودی ${formatNumber(data.inputTokens)} (کش ${formatNumber(data.cachedInputTokens)}) · خروجی ${formatNumber(data.outputTokens)}`
        : "—",
    ],
    ["زمان پاسخ", formatSeconds(data.latencyMilliseconds)],
    [
      "پیام‌های قبلی",
      data.historyCount > 0 ? `${toPersianDigits(data.historyCount)} پیام در همین گفتگو` : "ندارد",
    ],
    [
      "نسخهٔ راهنما",
      <span dir="ltr" className="font-mono text-xs">
        {data.corpusHash}
      </span>,
    ],
  ];

  return (
    <div className="space-y-4 text-sm">
      <p className="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-slate-500">
        <span>{formatTehranDateTime(data.createdAtUtc)}</span>
        <span>·</span>
        <span>{channelLabels[data.channel] ?? data.channel}</span>
        <span>·</span>
        <span>{userLabel(data)}</span>
        {data.user && onOpenUser && data.user.actorKind === "User" && (
          <button
            type="button"
            onClick={(event) => onOpenUser(data.user!, event.currentTarget)}
            className="inline-flex items-center gap-1 text-emerald-700 underline-offset-2 hover:underline"
          >
            نمای مشتری
            <ExternalLink className="size-3" />
          </button>
        )}
      </p>
      <div className="rounded-xl bg-slate-100 px-3.5 py-3 leading-7">
        <span className="font-semibold">پرسش: </span>
        {data.question}
      </div>
      <div className="rounded-xl border border-emerald-100 bg-emerald-50/70 px-3.5 py-3 leading-7">
        <span className="font-semibold">پاسخ: </span>
        <span className="whitespace-pre-line">{data.answer}</span>
        {data.pages.length > 0 && (
          <span className="mt-2 flex flex-wrap gap-1.5">
            {data.pages.map((page) => (
              <a
                key={page.path}
                href={page.path}
                target="_blank"
                rel="noreferrer"
                className="rounded-md bg-white px-2 py-0.5 text-xs text-emerald-800 ring-1 ring-emerald-200"
              >
                {page.label ?? page.path}
              </a>
            ))}
          </span>
        )}
      </div>
      <dl className="grid grid-cols-[110px_minmax(0,1fr)] gap-x-3 gap-y-2 text-xs">
        {rows.map(([label, value]) => (
          <div key={label} className="contents">
            <dt className="text-slate-500">{label}</dt>
            <dd className="min-w-0 break-words text-slate-800">{value}</dd>
          </div>
        ))}
      </dl>
      <div>
        <h3 className="mb-1 text-xs font-semibold text-slate-500">
          پرسش‌های دیگر همین کاربر (۷ روز)
        </h3>
        {data.otherQuestions.length === 0 ? (
          <p className="text-xs text-slate-400">پرسش دیگری نیست.</p>
        ) : (
          <ul className="divide-y divide-slate-100">
            {data.otherQuestions.map((other) => (
              <li key={other.id}>
                <button
                  type="button"
                  onClick={() => onOpen(other.id)}
                  className="flex w-full items-center justify-between gap-2 py-2 text-right hover:text-emerald-700"
                >
                  <span className="min-w-0 truncate">{other.question}</span>
                  <ResultBadge result={other.result} />
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
