import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { useEffect, useMemo, useRef, useState } from "react";
import {
  Plus,
  Trash2,
  RefreshCw,
  MessageSquare,
  Wallet,
  ChevronLeft,
  ChevronRight,
  Search,
  X,
} from "lucide-react";
import { conversationKindIcon } from "@/lib/chat/conversation-kind-icons";
import { matchesPersianSearch } from "@/lib/format/persian-search";
import { groupConversationsByRecency } from "@/lib/workspace/conversation-groups";
import { SapioMark } from "@/components/app/sapio-mark";
import { RailHoverCard } from "@/components/app/rail-hover-card";
import { AccountMenu } from "@/components/app/account-menu";
import { createThread, type ChatThread } from "@/lib/chat.functions";
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";
import { useConversations, useDeleteConversation, useUsage } from "@/lib/workspace/queries";
import {
  getStoredAuthenticatedUser,
  logout,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import { canAccessAdmin } from "@/integrations/financial-copilot/admin-permissions";
import { formatNumber, formatPersianDate, relativeTime } from "@/lib/format/persian";
import { computeCreditProgress, creditQuotaLabel, type CreditTone } from "@/lib/credit-progress";
import { TahlilAppTopUpButton } from "@/components/app/tahlilapp-plans-link";

/** Recent conversations shown in the collapsed rail's history card. */
const RAIL_RECENT_THREADS = 5;
/** Conversations loaded for the desktop list (Feature 213); search filters these. */
const SIDEBAR_THREADS = 50;

const CREDIT_TONE_CLASS: Record<CreditTone, string> = {
  healthy: "bg-emerald",
  warning: "bg-gold",
  danger: "bg-rose",
};

export function ConversationSidebar({
  collapsed,
  onToggle,
}: {
  collapsed: boolean;
  onToggle: () => void;
}) {
  const navigate = useNavigate();
  const qc = useQueryClient();
  const params = useParams({ strict: false });
  const activeId = (params as { threadId?: string }).threadId;
  const create = useServerFn(createThread);
  // Greeting-only conversations are hidden by the API, except the one that is open (Feature 213).
  const { data: threads = [] } = useConversations({ limit: SIDEBAR_THREADS, includeId: activeId });
  const [query, setQuery] = useState("");
  const searchRef = useRef<HTMLInputElement>(null);
  const groups = useMemo(
    () =>
      groupConversationsByRecency(
        threads.filter((thread) => matchesPersianSearch(thread.title, query)),
        new Date(),
      ),
    [threads, query],
  );
  // Ctrl K / ⌘K focuses the conversation search while the list is open.
  useEffect(() => {
    if (collapsed) return;
    function onKey(event: KeyboardEvent) {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        searchRef.current?.focus();
      }
    }
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [collapsed]);
  const {
    data: usage,
    isLoading: usageLoading,
    isError: usageError,
    isFetching: usageFetching,
    refetch: refetchUsage,
  } = useUsage();
  const [usageRefreshing, setUsageRefreshing] = useState(false);
  async function refreshUsage() {
    if (usageRefreshing) return;
    setUsageRefreshing(true);
    // Keep the spin visible for a minimum time so fast responses still feel like a click.
    await Promise.allSettled([refetchUsage(), new Promise((resolve) => setTimeout(resolve, 700))]);
    setUsageRefreshing(false);
  }
  const newChat = useMutation({
    mutationFn: () => create(),
    onSuccess: (thread) => {
      qc.invalidateQueries({ queryKey: ["threads"] });
      navigate({ to: "/c/$threadId", params: { threadId: thread.id } });
    },
  });
  // Deleting is permanent, so desktop asks first, the same as the mobile history (ConfirmSheet).
  const [confirmDelete, setConfirmDelete] = useState<ChatThread | null>(null);
  const removeChat = useDeleteConversation({
    onDeleted: (id) => {
      setConfirmDelete(null);
      if (activeId === id) navigate({ to: "/chat" });
    },
  });
  const credit =
    usage && usage.creditQuotaMode !== "Unlimited"
      ? computeCreditProgress(usage.availableSpendingCapacity, usage.planIncludedCredits)
      : null;
  const creditSummary = usage
    ? creditQuotaLabel(
        usage.creditQuotaMode,
        credit?.limit != null
          ? `${formatNumber(credit.remaining)} از ${formatNumber(credit.limit)}`
          : formatNumber(credit?.remaining ?? 0),
      )
    : null;
  const { optionPractice } = useChatCapabilityAvailability();
  const [showAdmin, setShowAdmin] = useState(false);
  useEffect(() => {
    const updateAccess = () => {
      const user = getStoredAuthenticatedUser();
      setShowAdmin(canAccessAdmin(user));
    };
    updateAccess();
    return subscribeToAuthChanges(updateAccess);
  }, []);

  async function signOut() {
    await logout();
    navigate({ to: "/auth" });
  }

  if (collapsed) {
    const recentThreads = [...threads]
      .sort((a, b) => Date.parse(b.updated_at) - Date.parse(a.updated_at))
      .slice(0, RAIL_RECENT_THREADS);
    const todayKey = new Date().toDateString();
    const todayCount = threads.filter(
      (thread) => new Date(thread.updated_at).toDateString() === todayKey,
    ).length;
    return (
      <aside
        className="hidden h-screen w-[4.5rem] shrink-0 flex-col items-center border-l border-hairline bg-surface/70 py-4 md:flex"
        aria-label="نوار گفتگو"
      >
        <Link
          to="/chat"
          className="mb-3 rounded-xl p-2 transition hover:bg-white/5"
          aria-label="ساپیو"
        >
          <SapioMark className="size-8" />
        </Link>
        <button
          type="button"
          onClick={onToggle}
          className="mb-5 flex size-10 items-center justify-center rounded-xl text-muted-foreground transition hover:bg-white/5 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50"
          aria-label="باز کردن پنل گفتگوها"
          title="باز کردن پنل گفتگوها"
        >
          <ChevronLeft className="size-5" />
        </button>
        <button
          type="button"
          onClick={() => newChat.mutate()}
          disabled={newChat.isPending}
          className="mb-2 flex size-11 items-center justify-center rounded-xl bg-emerald text-primary-foreground shadow-sm transition hover:brightness-110 disabled:opacity-50"
          aria-label="گفتگوی جدید"
          title="گفتگوی جدید"
        >
          <Plus className="size-5" />
        </button>
        <RailHoverCard
          id="compact-history-card"
          opensTo="left"
          align="start"
          interactive
          size="lg"
          icon={<MessageSquare className="size-4" />}
          title="گفتگوهای اخیر"
          subtitle={
            threads.length > 0
              ? `${formatNumber(threads.length)} گفتگو در تاریخچه`
              : "تاریخچه گفتگوی شما"
          }
          badge={
            todayCount > 0 && (
              <span className="shrink-0 rounded-full bg-emerald-soft/70 px-2 py-0.5 text-[11px] font-semibold text-emerald">
                امروز {formatNumber(todayCount)}
              </span>
            )
          }
          trigger={
            <button
              type="button"
              onClick={onToggle}
              className={`mb-2 flex size-11 items-center justify-center rounded-xl transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 ${activeId ? "bg-emerald-soft/60 text-emerald" : "text-muted-foreground hover:bg-white/5 hover:text-foreground"}`}
              aria-label={`گفتگوهای اخیر، ${formatNumber(threads.length)} گفتگو. باز کردن پنل`}
              aria-describedby="compact-history-card"
            >
              <MessageSquare className="size-5" />
            </button>
          }
          footer={threads.length > 0 ? "برای دیدن همه گفتگوها روی آیکون کلیک کنید" : undefined}
        >
          {threads.length === 0 ? (
            <p className="rounded-lg bg-background/70 px-3 py-2.5 text-xs leading-6 text-muted-foreground">
              هنوز گفتگویی شروع نکرده‌اید. با دکمه + اولین سؤالتان درباره بازار را بپرسید.
            </p>
          ) : (
            <nav aria-label="گفتگوهای اخیر" className="-mx-1 space-y-0.5">
              {recentThreads.map((thread) => {
                const isActive = thread.id === activeId;
                return (
                  <Link
                    key={thread.id}
                    to="/c/$threadId"
                    params={{ threadId: thread.id }}
                    aria-current={isActive ? "page" : undefined}
                    className={`flex items-center gap-2.5 rounded-lg px-2 py-2 transition focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 ${isActive ? "bg-emerald-soft/50 text-foreground" : "text-muted-foreground hover:bg-background/80 hover:text-foreground"}`}
                  >
                    <span
                      className={`size-1.5 shrink-0 rounded-full ${isActive ? "bg-emerald" : "bg-muted-foreground/40"}`}
                    />
                    <span className="min-w-0 flex-1 truncate text-[13px] font-medium">
                      {thread.title}
                    </span>
                    <span className="shrink-0 text-[10px] text-muted-foreground tabular-nums font-fanum">
                      {relativeTime(thread.updated_at)}
                    </span>
                  </Link>
                );
              })}
              {threads.length > recentThreads.length && (
                <p className="px-2 pt-1 text-[11px] text-muted-foreground">
                  و {formatNumber(threads.length - recentThreads.length)} گفتگوی دیگر
                </p>
              )}
            </nav>
          )}
        </RailHoverCard>
        <div className="my-3 h-px w-8 bg-hairline" />
        <RailHoverCard
          id="compact-credit-tooltip"
          opensTo="left"
          icon={<Wallet className="size-4" />}
          title="اعتبار هوش مصنوعی"
          subtitle="مانده سهمیه حساب شما"
          trigger={
            <button
              type="button"
              onClick={() => void refreshUsage()}
              disabled={usageRefreshing || usageFetching}
              className="flex size-11 flex-col items-center justify-center gap-1 rounded-xl text-muted-foreground transition hover:bg-white/5 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 disabled:opacity-60"
              aria-label="اعتبار هوش مصنوعی؛ برای به‌روزرسانی کلیک کنید"
              aria-describedby="compact-credit-tooltip"
            >
              <Wallet
                className={`size-5 ${usageRefreshing || usageFetching ? "animate-pulse" : ""}`}
              />
              {credit?.percentage != null && (
                <span className="h-1 w-6 overflow-hidden rounded-full bg-muted">
                  <span
                    className={`block h-full ${credit.tone ? CREDIT_TONE_CLASS[credit.tone] : "bg-muted"}`}
                    style={{ width: `${credit.percentage}%` }}
                  />
                </span>
              )}
            </button>
          }
        >
          {usageLoading && (
            <p className="rounded-lg bg-background/70 px-3 py-2.5 text-xs leading-6 text-muted-foreground">
              در حال دریافت اطلاعات اعتبار…
            </p>
          )}
          {usageError && (
            <p className="rounded-lg bg-rose/10 px-3 py-2.5 text-xs leading-6 text-rose">
              اطلاعات اعتبار در دسترس نیست. برای تلاش دوباره روی آیکون کلیک کنید.
            </p>
          )}
          {usage && usage.creditQuotaMode === "Unlimited" && (
            <div className="rounded-xl bg-emerald-soft/50 px-3 py-3">
              <p className="text-base font-bold text-emerald">اعتبار نامحدود</p>
              {usage.subscriptionExpiresAtUtc && (
                <p className="mt-1 text-xs text-muted-foreground">
                  اعتبار تا {new Date(usage.subscriptionExpiresAtUtc).toLocaleDateString("fa-IR")}{" "}
                  فعال است
                </p>
              )}
            </div>
          )}
          {usage && usage.creditQuotaMode !== "Unlimited" && credit && (
            <div className="rounded-xl bg-background/70 px-3 py-3">
              <div className="flex items-end justify-between gap-2">
                <div>
                  <p className="text-[11px] text-muted-foreground">اعتبار باقی‌مانده</p>
                  <p className="mt-1 text-2xl font-bold leading-none tabular-nums font-fanum">
                    {formatNumber(credit.remaining)}
                  </p>
                </div>
                {credit.percentage != null && (
                  <span className="rounded-full bg-surface px-2 py-1 text-[11px] font-semibold text-muted-foreground ring-1 ring-hairline">
                    {formatNumber(credit.percentage, { maximumFractionDigits: 0 })}٪
                  </span>
                )}
              </div>
              {credit.limit != null ? (
                <>
                  <p className="mt-2 text-xs text-muted-foreground">
                    از {formatNumber(credit.limit)} اعتبار دوره
                  </p>
                  <div
                    className="mt-3 h-1.5 w-full overflow-hidden rounded-full bg-muted"
                    role="progressbar"
                    aria-label="درصد اعتبار باقی‌مانده"
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={
                      credit.percentage != null ? Math.round(credit.percentage) : undefined
                    }
                  >
                    <div
                      className={`h-full rounded-full transition-all ${credit.tone ? CREDIT_TONE_CLASS[credit.tone] : "bg-muted"}`}
                      style={{ width: `${credit.percentage ?? 0}%` }}
                    />
                  </div>
                </>
              ) : (
                <p className="mt-2 text-xs text-muted-foreground">
                  سقف دوره برای این حساب مشخص نشده است.
                </p>
              )}
            </div>
          )}
        </RailHoverCard>
        <div className="mt-auto flex flex-col items-center gap-2">
          <AccountMenu
            variant="rail"
            creditSummary={creditSummary}
            showAdmin={showAdmin}
            showPractice={optionPractice}
            onSignOut={() => void signOut()}
          />
        </div>
      </aside>
    );
  }

  return (
    <aside className="hidden h-screen w-72 flex-shrink-0 flex-col overflow-hidden border-l border-hairline bg-surface/50 transition-[width] duration-200 md:flex">
      <div className="flex min-h-0 flex-1 flex-col p-5">
        <div className="mb-7 flex items-center gap-2">
          {/* The only brand mark while the sidebar is open; the header and the new-chat page don't repeat it. */}
          <Link
            to="/chat"
            className="flex min-w-0 flex-1 items-center gap-3 rounded-xl focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50"
            aria-label="ساپیو"
          >
            <SapioMark className="size-9 shrink-0 object-contain" />
            <span className="text-[17px] font-bold text-foreground leading-tight">ساپیو</span>
          </Link>
          <button
            type="button"
            onClick={onToggle}
            className="flex size-9 shrink-0 items-center justify-center rounded-lg text-muted-foreground transition hover:bg-white/5 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50"
            aria-label="جمع کردن پنل گفتگوها"
            title="جمع کردن پنل گفتگوها"
          >
            <ChevronRight className="size-5" />
          </button>
        </div>
        <button
          onClick={() => newChat.mutate()}
          disabled={newChat.isPending}
          className="w-full flex items-center justify-between py-2.5 px-3 rounded-lg bg-emerald text-primary-foreground text-sm font-medium hover:brightness-110 transition disabled:opacity-50 mb-6"
        >
          <span>گفتگوی جدید</span>
          <Plus className="size-4" />
        </button>
        <div className="flex min-h-0 flex-1 flex-col">
          <div className="mb-3 flex items-center gap-2 rounded-lg bg-background/60 px-2.5 ring-1 ring-hairline focus-within:ring-2 focus-within:ring-emerald/40">
            <Search className="size-3.5 shrink-0 text-muted-foreground" aria-hidden="true" />
            <input
              ref={searchRef}
              type="search"
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === "Escape") setQuery("");
              }}
              placeholder="جست‌وجو در گفتگوها"
              aria-label="جست‌وجو در گفتگوها"
              aria-keyshortcuts="Control+K"
              className="h-8 min-w-0 flex-1 bg-transparent text-xs placeholder:text-muted-foreground focus:outline-none [&::-webkit-search-cancel-button]:hidden"
            />
            {query ? (
              <button
                type="button"
                onClick={() => setQuery("")}
                className="flex size-6 shrink-0 items-center justify-center rounded text-muted-foreground hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
                aria-label="پاک کردن جست‌وجو"
              >
                <X className="size-3.5" />
              </button>
            ) : (
              <kbd
                aria-hidden="true"
                className="shrink-0 rounded border border-hairline px-1 text-[10px] leading-4 text-muted-foreground"
                dir="ltr"
              >
                Ctrl K
              </kbd>
            )}
          </div>
          <nav
            aria-label="گفتگوهای اخیر"
            className="min-h-0 flex-1 space-y-3 overflow-y-auto pr-1 scrollbar-thin"
          >
            {threads.length === 0 && (
              <p className="text-xs text-muted-foreground px-3 py-2">گفتگویی نیست.</p>
            )}
            {threads.length > 0 && groups.length === 0 && (
              <p role="status" className="text-xs text-muted-foreground px-3 py-2">
                گفتگویی با این عنوان پیدا نشد.
              </p>
            )}
            {groups.map(({ group, label, threads: items }) => (
              <section key={group} aria-labelledby={`sidebar-group-${group}`}>
                <h3
                  id={`sidebar-group-${group}`}
                  className="mb-1 px-2 text-[10px] font-semibold text-muted-foreground"
                >
                  {label}
                </h3>
                <div className="space-y-0.5">
                  {items.map((thread) => {
                    const KindIcon = conversationKindIcon(thread.kind);
                    const active = activeId === thread.id;
                    return (
                      <div key={thread.id} className="group relative">
                        <Link
                          to="/c/$threadId"
                          params={{ threadId: thread.id }}
                          aria-current={active ? "page" : undefined}
                          className={`flex items-center gap-2.5 rounded-md px-2.5 py-2 transition ${
                            active
                              ? "bg-white/5 text-foreground"
                              : "text-muted-foreground hover:bg-white/5 hover:text-foreground"
                          }`}
                        >
                          <KindIcon
                            data-testid="conversation-kind-icon"
                            aria-hidden="true"
                            className={`size-3.5 shrink-0 ${active ? "text-emerald" : "text-muted-foreground/70"}`}
                          />
                          <span className="flex-1 truncate text-sm">{thread.title}</span>
                        </Link>
                        <button
                          type="button"
                          onClick={(event) => {
                            event.preventDefault();
                            removeChat.reset();
                            setConfirmDelete(thread);
                          }}
                          className="absolute left-1.5 top-1/2 -translate-y-1/2 p-1 text-muted-foreground opacity-0 transition group-hover:opacity-100 focus-visible:opacity-100 hover:text-destructive"
                          aria-label={`حذف گفتگو: ${thread.title}`}
                          title="حذف گفتگو"
                        >
                          <Trash2 className="size-3.5" />
                        </button>
                      </div>
                    );
                  })}
                </div>
              </section>
            ))}
          </nav>
        </div>
        <AlertDialog
          open={confirmDelete !== null}
          onOpenChange={(open) => {
            if (!open && !removeChat.isPending) {
              setConfirmDelete(null);
              removeChat.reset();
            }
          }}
        >
          <AlertDialogContent dir="rtl" className="max-w-sm rounded-2xl border-hairline bg-surface">
            <AlertDialogHeader className="text-right sm:text-right">
              <AlertDialogTitle className="text-base">حذف گفتگو</AlertDialogTitle>
              <AlertDialogDescription className="leading-7">
                گفتگوی «{confirmDelete?.title}» برای همیشه حذف می‌شود و قابل بازگشت نیست.
              </AlertDialogDescription>
            </AlertDialogHeader>
            {removeChat.isError && (
              <p
                role="alert"
                className="rounded-lg bg-rose/10 px-3 py-2 text-xs leading-6 text-rose"
              >
                حذف گفتگو انجام نشد. دوباره تلاش کنید.
              </p>
            )}
            <AlertDialogFooter className="gap-2 sm:justify-start sm:space-x-0">
              <button
                type="button"
                onClick={() => confirmDelete && removeChat.mutate(confirmDelete.id)}
                disabled={removeChat.isPending}
                className="inline-flex min-h-10 items-center justify-center rounded-lg bg-destructive px-4 text-sm font-semibold text-destructive-foreground transition hover:brightness-110 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-destructive/50 disabled:opacity-60"
              >
                {removeChat.isPending ? "در حال حذف…" : "حذف"}
              </button>
              <AlertDialogCancel disabled={removeChat.isPending} className="mt-0 min-h-10">
                انصراف
              </AlertDialogCancel>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </div>
      <div className="mt-auto shrink-0 border-t border-hairline p-5 space-y-4">
        {usageLoading && <p className="text-xs text-muted-foreground">در حال بارگذاری اعتبار...</p>}
        {usageError && <p className="text-xs text-rose">اعتبار در دسترس نیست.</p>}
        {usage && (
          // Feature 213: the remaining credit leads; the plan allowance is context, and the bar only warns when low.
          <div className="rounded-xl bg-background/50 p-3 ring-1 ring-hairline">
            <div className="flex items-center justify-between gap-2">
              <span className="flex items-center gap-1 text-[11px] text-muted-foreground">
                اعتبار هوش مصنوعی
                <button
                  type="button"
                  onClick={() => void refreshUsage()}
                  disabled={usageRefreshing || usageFetching}
                  className="p-0.5 text-muted-foreground hover:text-foreground transition disabled:opacity-60"
                  aria-label="به‌روزرسانی اعتبار"
                  title="به‌روزرسانی اعتبار"
                >
                  <RefreshCw
                    className={`size-3 ${usageRefreshing || usageFetching ? "animate-spin" : ""}`}
                  />
                </button>
              </span>
              <TahlilAppTopUpButton className="shrink-0 rounded-lg border border-emerald/40 px-2.5 py-0.5 text-xs font-semibold text-emerald transition hover:bg-emerald-soft/60 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40" />
            </div>
            {usage.creditQuotaMode === "Unlimited" ? (
              <div className="mt-1 flex items-baseline justify-between gap-2">
                <span className="text-base font-bold">نامحدود</span>
                {usage.subscriptionExpiresAtUtc && (
                  <span className="text-[11px] text-muted-foreground">
                    تا {formatPersianDate(usage.subscriptionExpiresAtUtc)}
                  </span>
                )}
              </div>
            ) : (
              <>
                <div className="mt-1 flex items-baseline justify-between gap-2">
                  <span className="whitespace-nowrap">
                    <span className="text-lg font-bold tabular-nums font-fanum">
                      {formatNumber(credit?.remaining ?? 0)}
                    </span>{" "}
                    <span className="text-[11px]">اعتبار مانده</span>
                  </span>
                  {(credit?.limit != null || usage.subscriptionExpiresAtUtc) && (
                    <span className="truncate text-[11px] text-muted-foreground tabular-nums font-fanum">
                      {[
                        credit?.limit != null ? `از ${formatNumber(credit.limit)}` : null,
                        usage.subscriptionExpiresAtUtc
                          ? `تا ${formatPersianDate(usage.subscriptionExpiresAtUtc)}`
                          : null,
                      ]
                        .filter(Boolean)
                        .join("، ")}
                    </span>
                  )}
                </div>
                {credit?.percentage != null && (
                  <div
                    className="mt-2 h-1 w-full overflow-hidden rounded-full bg-muted"
                    role="progressbar"
                    aria-label="اعتبار باقی‌مانده هوش مصنوعی"
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={Math.round(credit.percentage)}
                  >
                    <div
                      className={`h-full transition-all ${credit.tone ? CREDIT_TONE_CLASS[credit.tone] : "bg-muted"}`}
                      style={{ width: `${credit.percentage}%` }}
                    />
                  </div>
                )}
              </>
            )}
          </div>
        )}
        <AccountMenu
          variant="full"
          creditSummary={creditSummary}
          showAdmin={showAdmin}
          showPractice={optionPractice}
          onSignOut={() => void signOut()}
        />
      </div>
    </aside>
  );
}
