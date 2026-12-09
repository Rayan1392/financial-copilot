import { useState } from "react";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Loading, Message } from "@/components/admin/admin-ui";
import { helpReviewApi } from "@/integrations/financial-copilot/help-assistant-review-client";
import { toPersianDigits } from "@/lib/format/persian";
import { HelpReviewDrawer, type OpenReviewUser } from "./help-review-drawer";
import { formatCount, lastDaysUtc } from "./help-review-format";
import { HelpReviewGaps } from "./help-review-gaps";
import { HelpReviewOverview } from "./help-review-overview";
import { HelpReviewQuestions } from "./help-review-questions";
import { HelpReviewSettings } from "./help-review-settings";
import { HelpReviewTelegram } from "./help-review-telegram";
import { useHelpReviewLoad } from "./use-help-review-load";
import { toHelpReviewTab, type HelpReviewTab } from "./help-review-model";

// Feature 194 change admin-review: the help assistant's admin page. Each section is a tab (kept in the URL), never one
// long page of stacked sections.

export function HelpReviewPage({
  tab,
  onTabChange,
  onOpenUser,
}: {
  tab?: string;
  onTabChange?: (tab: HelpReviewTab) => void;
  onOpenUser?: OpenReviewUser;
}) {
  const [localTab, setLocalTab] = useState<HelpReviewTab>(() => toHelpReviewTab(tab));
  const active = tab === undefined ? localTab : toHelpReviewTab(tab);
  const [openId, setOpenId] = useState<string | null>(null);
  const status = useHelpReviewLoad((signal) => helpReviewApi.status(signal), []);
  const recentGaps = useHelpReviewLoad((signal) => {
    const range = lastDaysUtc(7);
    return helpReviewApi.gaps(range.fromUtc, range.toUtc, signal);
  }, []);

  function select(next: string) {
    const value = toHelpReviewTab(next);
    setLocalTab(value);
    onTabChange?.(value);
  }

  const needsHuman = useHelpReviewLoad(
    (signal) =>
      helpReviewApi.telegramConversations({ page: 1, pageSize: 20, needsHuman: true }, signal),
    [],
  );

  const gapCount = recentGaps.data?.recentGroups ?? 0;
  const needsHumanCount = needsHuman.data?.needsHumanCount ?? 0;
  const tabClass =
    "rounded-lg px-3.5 py-1.5 text-sm text-slate-600 data-[state=active]:bg-white data-[state=active]:font-semibold data-[state=active]:text-slate-900 data-[state=active]:shadow-sm";

  return (
    <div className="min-w-0 space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        {status.data && (
          <span
            className={`rounded-full px-2.5 py-1 text-xs ring-1 ring-inset ${
              status.data.enabled
                ? "bg-emerald-50 text-emerald-800 ring-emerald-200"
                : "bg-slate-100 text-slate-600 ring-slate-200"
            }`}
          >
            {status.data.enabled ? "روشن" : "خاموش"} ·{" "}
            <span dir="ltr">
              {status.data.provider} · {status.data.model}
            </span>
          </span>
        )}
        {status.data && (
          <span className="text-xs text-slate-500">
            امروز {formatCount(status.data.modelCallsToday)} پرسش از سقف{" "}
            {formatCount(status.data.globalDailyLimit)}
          </span>
        )}
      </div>

      <Tabs value={active} onValueChange={select} dir="rtl" className="min-w-0">
        <div className="-mx-1 overflow-x-auto px-1 pb-1">
          <TabsList
            aria-label="بخش‌های دستیار راهنما"
            className="h-auto w-max gap-1 rounded-xl bg-slate-200/70 p-1"
          >
            <TabsTrigger value="overview" className={tabClass}>
              نمای کلی
            </TabsTrigger>
            <TabsTrigger value="questions" className={tabClass}>
              پرسش‌ها
            </TabsTrigger>
            <TabsTrigger value="gaps" className={tabClass}>
              کمبودهای راهنما
              {gapCount > 0 && (
                <span
                  className="mr-1.5 rounded-full bg-rose-100 px-1.5 text-[11px] font-medium text-rose-700"
                  aria-label={`${toPersianDigits(gapCount)} مورد در ۷ روز گذشته`}
                >
                  {toPersianDigits(gapCount)}
                </span>
              )}
            </TabsTrigger>
            <TabsTrigger value="telegram" className={tabClass}>
              پشتیبانی تلگرام
              {needsHumanCount > 0 && (
                <span
                  className="mr-1.5 rounded-full bg-rose-100 px-1.5 text-[11px] font-medium text-rose-700"
                  aria-label={`${toPersianDigits(needsHumanCount)} گفت‌وگو نیاز به همکار`}
                >
                  {toPersianDigits(needsHumanCount)}
                </span>
              )}
            </TabsTrigger>
            <TabsTrigger value="settings" className={tabClass}>
              وضعیت و تنظیمات
            </TabsTrigger>
          </TabsList>
        </div>
        <TabsContent value="overview" className="mt-3">
          <HelpReviewOverview />
        </TabsContent>
        <TabsContent value="questions" className="mt-3">
          <HelpReviewQuestions onOpen={setOpenId} />
        </TabsContent>
        <TabsContent value="gaps" className="mt-3">
          <HelpReviewGaps onOpen={setOpenId} />
        </TabsContent>
        <TabsContent value="telegram" className="mt-3">
          <HelpReviewTelegram />
        </TabsContent>
        <TabsContent value="settings" className="mt-3">
          <Message error={status.error} />
          <Loading active={status.loading && !status.data} />
          {status.data && <HelpReviewSettings status={status.data} />}
        </TabsContent>
      </Tabs>

      <HelpReviewDrawer
        id={openId}
        onClose={() => setOpenId(null)}
        onOpen={setOpenId}
        onOpenUser={onOpenUser}
      />
    </div>
  );
}
