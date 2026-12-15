import { useCallback, useEffect, useState } from "react";
import {
  BookOpen,
  Gauge,
  History,
  ListTree,
  RefreshCw,
  Scale,
  Search,
  Sigma,
  TriangleAlert,
  Waves,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  type CyclicalWavesV2AnalysisMode,
  type CyclicalWavesV2InlineRunResponse,
  type CyclicalWavesV2QueuedRunResponse,
  type CyclicalWavesV2Run,
  type CyclicalWavesV2RunCounts,
  type CyclicalWavesV2StatusResponse,
  getCyclicalWavesV2Status,
  queueCyclicalWavesV2AnalysisSync,
  queueCyclicalWavesV2FullSync,
  queueCyclicalWavesV2GaugeCatalogSync,
  queueCyclicalWavesV2GaugeDetailsSync,
  queueCyclicalWavesV2IncomeStatementsSync,
  queueCyclicalWavesV2EquilibriumCatalogSync,
  queueCyclicalWavesV2EquilibriumRangesSync,
  queueCyclicalWavesV2ScreenerSync,
  runCyclicalWavesV2CatalogSync,
  runCyclicalWavesV2TickerSync,
  runCyclicalWavesV2TickerGaugeEquilibriumSync,
} from "@/integrations/financial-copilot/data-admin-client";
import {
  cyclicalWavesScopeLabel,
  faNumber,
  opsElapsed,
  runStatusLabel,
  triggerLabel,
} from "./data-ops-labels";
import {
  ActionButton,
  DateTimeText,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  FlagValue,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  RunStatusBadge,
  SectionCard,
  opsCell,
  opsNumericCell,
} from "./data-ops-ui";

const POLL_INTERVAL_MS = 5_000;
const RECENT_RUN_LIMIT = 10;

type ActionKey =
  | "catalog"
  | "ticker"
  | "screener"
  | "income-statements"
  | "analysis"
  | "full"
  | "gauge-catalog"
  | "gauges"
  | "equilibrium-catalog"
  | "equilibrium-ranges"
  | "ticker-gauge";

function formatCounts(counts: CyclicalWavesV2RunCounts) {
  return `کل ${faNumber(counts.total)} · پردازش ${faNumber(counts.processed)} · به‌روز ${faNumber(counts.updated)} · بدون تغییر ${faNumber(counts.unchanged)} · خطا ${faNumber(counts.failed)}`;
}

/**
 * Maps API failures to an operator-facing message. The shared API helper keeps only problem
 * `detail`/`title`/`type`, so a 409 without a problem `type` is the backend's
 * `{ code: "SyncAlreadyRunning" | "SyncAlreadyActive", existingRunId }` conflict body.
 */
export function describeCyclicalWavesV2Error(error: unknown): string {
  if (error instanceof FinancialCopilotApiError) {
    if (error.status === 409 && error.type === "IngestionDisabled")
      return `دریافت داده CyclicalWaves v2 غیرفعال است. (${error.message})`;
    if (error.status === 409)
      return "یک همگام‌سازی CyclicalWaves v2 هم‌اکنون فعال است؛ تا پایان آن صبر کنید.";
    return `${error.message} (HTTP ${error.status})`;
  }
  return error instanceof Error ? error.message : "درخواست ناموفق بود.";
}

/** One label/value row of the status card. */
function Setting({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-3 py-2 text-sm">
      <dt className="text-slate-500">{label}</dt>
      <dd className="min-w-0 text-end font-medium text-slate-800">{children}</dd>
    </div>
  );
}

function SettingGroup({
  icon: Icon,
  title,
  children,
}: {
  icon: typeof Waves;
  title: string;
  children: React.ReactNode;
}) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-200/80 bg-slate-50/60 px-4 py-3">
      <p className="mb-1 flex items-center gap-2 text-xs font-bold text-slate-700">
        <Icon aria-hidden="true" className="size-4 text-slate-400" />
        {title}
      </p>
      <dl className="divide-y divide-slate-200/70">{children}</dl>
    </div>
  );
}

function ActionGroup({
  title,
  hint,
  children,
}: {
  title: string;
  hint?: string;
  children: React.ReactNode;
}) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-200/80 p-4">
      <p className="text-xs font-bold text-slate-700">{title}</p>
      {hint && <p className="mt-0.5 text-[11px] leading-5 text-slate-500">{hint}</p>}
      <div className="mt-3 flex flex-wrap items-center gap-2">{children}</div>
    </div>
  );
}

const fieldClass =
  "h-9 rounded-lg border border-slate-200 bg-white px-3 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20";

export function CyclicalWavesV2Page() {
  const [status, setStatus] = useState<CyclicalWavesV2StatusResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<ActionKey | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [lastMsg, setLastMsg] = useState<string | null>(null);
  const [ticker, setTicker] = useState("");
  const [analysisMode, setAnalysisMode] = useState<CyclicalWavesV2AnalysisMode>("incremental");
  const [selectedRun, setSelectedRun] = useState<CyclicalWavesV2Run | null>(null);

  const reload = useCallback(async () => {
    setError(null);
    try {
      setStatus(await getCyclicalWavesV2Status(RECENT_RUN_LIMIT));
    } catch (e) {
      setError(describeCyclicalWavesV2Error(e));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void reload();
  }, [reload]);

  const hasActiveRun = status?.activeRun != null;

  useEffect(() => {
    if (!hasActiveRun) return;
    const timer = window.setInterval(() => void reload(), POLL_INTERVAL_MS);
    return () => window.clearInterval(timer);
  }, [hasActiveRun, reload]);

  async function runAction(
    key: ActionKey,
    label: string,
    call: () => Promise<CyclicalWavesV2InlineRunResponse | CyclicalWavesV2QueuedRunResponse>,
  ) {
    setBusy(key);
    setActionError(null);
    setLastMsg(null);
    try {
      const result = await call();
      if ("counts" in result) {
        setLastMsg(
          `${label}: ${runStatusLabel(result.status).label} — ${formatCounts(result.counts)}${result.errorSummary ? ` — ${result.errorSummary}` : ""}`,
        );
      } else {
        setLastMsg(`${label}: در صف پردازش پس‌زمینه قرار گرفت (اجرای ${result.runId}).`);
      }
    } catch (e) {
      setActionError(`${label}: ${describeCyclicalWavesV2Error(e)}`);
    } finally {
      setBusy(null);
      await reload();
    }
  }

  const actionsDisabled = busy !== null || hasActiveRun;
  const trimmedTicker = ticker.trim();

  if (loading) return <LoadingBlocks />;

  const recentRuns = status?.recentRuns ?? [];

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Waves}
        title="CyclicalWaves v2"
        description="ارائه‌دهندهٔ مستقل داده‌های مالی. کاتالوگ نمادها و همگام‌سازی یک نماد همین‌جا اجرا می‌شوند؛ بقیهٔ همگام‌سازی‌ها در صف پردازش پس‌زمینه قرار می‌گیرند."
        actions={
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-9 rounded-lg border-slate-200 bg-white"
            onClick={() => void reload()}
          >
            <RefreshCw aria-hidden="true" className="size-4" />
            بازخوانی وضعیت
          </Button>
        }
      />

      {error && <Notice tone="error">{error}</Notice>}

      {status?.activeRun && (
        <Notice tone="running">
          <span className="font-semibold">
            در حال اجرا:{" "}
            {cyclicalWavesScopeLabel(status.activeRun.scope, status.activeRun.analysisMode)}
            {status.activeRun.ticker ? ` (${status.activeRun.ticker})` : ""}
          </span>{" "}
          <RunStatusBadge status={status.activeRun.status} />
          <span className="mt-1 block text-xs tabular-nums">
            {formatCounts(status.activeRun.counts)}
          </span>
          <span className="mt-0.5 block text-xs">
            تا پایان این اجرا دکمه‌های همگام‌سازی غیرفعال‌اند؛ وضعیت هر ۵ ثانیه به‌روز می‌شود.
          </span>
        </Notice>
      )}

      {actionError && <Notice tone="error">{actionError}</Notice>}
      {lastMsg && <Notice tone="success">{lastMsg}</Notice>}

      {status && (
        <SectionCard
          title="وضعیت و زمان‌بندی"
          description="تنظیمات فعلی سرور. زمان‌ها به وقت تهران است؛ زمان UTC با نگه‌داشتن نشانگر روی هر زمان دیده می‌شود."
        >
          <div className="grid gap-3 md:grid-cols-2 2xl:grid-cols-4">
            <SettingGroup icon={BookOpen} title="دریافت داده">
              <Setting label="دریافت داده">
                <FlagValue value={status.ingestionEnabled} />
              </Setting>
              <Setting label="اعتبارنامه پیکربندی شده">
                <FlagValue value={status.credentialsConfigured} on="بله" off="خیر" />
              </Setting>
              <Setting label="ارائه‌دهندهٔ گفتگو">
                <span dir="ltr" className="font-mono text-xs">
                  {status.chatProvider}
                </span>
              </Setting>
            </SettingGroup>

            <SettingGroup icon={History} title="همگام‌سازی روزانه">
              <Setting label="وضعیت">
                <FlagValue value={status.dailySyncEnabled} />
              </Setting>
              <Setting label="زمان‌بندی (Cron، UTC)">
                <span dir="ltr" className="font-mono text-xs">
                  {status.dailySyncCronUtc}
                </span>
              </Setting>
              <Setting label="اجرای بعدی">
                <DateTimeText value={status.nextScheduledRunUtc} />
              </Setting>
            </SettingGroup>

            <SettingGroup icon={Gauge} title="همگام‌سازی حین بازار">
              <Setting label="همگام‌سازی حین بازار فعال">
                <FlagValue value={status.intradaySyncEnabled} on="بله" off="خیر" />
              </Setting>
              <Setting label="بازه (به وقت تهران)">
                <span className="whitespace-nowrap">
                  {status.intradayWindowEndTehran ? (
                    <span dir="ltr" className="tabular-nums">
                      {status.intradayWindowStartTehran}–{status.intradayWindowEndTehran}
                    </span>
                  ) : (
                    <>
                      از{" "}
                      <span dir="ltr" className="tabular-nums">
                        {status.intradayWindowStartTehran}
                      </span>{" "}
                      تا پایان بازار
                    </>
                  )}
                  {" · "}هر {faNumber(status.intradayIntervalMinutes)} دقیقه
                </span>
              </Setting>
              <Setting label="نوبت بعدی">
                <DateTimeText value={status.nextIntradayRunUtc} />
              </Setting>
            </SettingGroup>

            <SettingGroup icon={Scale} title="اطلاعیه‌های کدال">
              <Setting label="به‌روزرسانی با اطلاعیهٔ کدال فعال">
                <FlagValue value={status.codalGaugeRefreshEnabled} on="بله" off="خیر" />
              </Setting>
              <Setting label="دریافت دوباره پس از اطلاعیه">
                {status.codalGaugeRecheckMinutes > 0
                  ? `${faNumber(status.codalGaugeRecheckMinutes)} دقیقه بعد`
                  : "غیرفعال"}
              </Setting>
            </SettingGroup>
          </div>

          {status.lastSuccessByScope.length > 0 && (
            <div className="mt-4">
              <p className="mb-2 text-xs font-bold text-slate-700">آخرین اجرای موفق هر بخش</p>
              <ul className="flex flex-wrap gap-2">
                {status.lastSuccessByScope.map((item) => (
                  <li
                    key={item.scope}
                    title={item.scope}
                    className="inline-flex items-center gap-2 rounded-lg border border-slate-200 bg-white px-2.5 py-1 text-xs"
                  >
                    <span className="font-medium text-slate-700">
                      {cyclicalWavesScopeLabel(item.scope)}
                    </span>
                    <span className="text-slate-500">
                      <DateTimeText value={item.completedAt} />
                    </span>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </SectionCard>
      )}

      <SectionCard
        title="عملیات همگام‌سازی"
        description="در هر لحظه فقط یک همگام‌سازی اجرا می‌شود."
      >
        <div className="grid gap-3 lg:grid-cols-2">
          <ActionGroup
            title="داده‌های پایه"
            hint="کاتالوگ همین‌جا اجرا می‌شود؛ بقیه در صف می‌روند."
          >
            <ActionButton
              icon={ListTree}
              busy={busy === "catalog"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction("catalog", "کاتالوگ نمادها", runCyclicalWavesV2CatalogSync)
              }
            >
              کاتالوگ نمادها
            </ActionButton>
            <ActionButton
              busy={busy === "screener"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction("screener", "اسکرینر مالی", queueCyclicalWavesV2ScreenerSync)
              }
            >
              اسکرینر مالی
            </ActionButton>
            <ActionButton
              busy={busy === "income-statements"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction(
                  "income-statements",
                  "صورت‌های سود و زیان",
                  queueCyclicalWavesV2IncomeStatementsSync,
                )
              }
            >
              صورت‌های سود و زیان
            </ActionButton>
          </ActionGroup>

          <ActionGroup title="گیج و قیمت تعادلی" hint="همهٔ نمادها؛ در صف پردازش پس‌زمینه.">
            <ActionButton
              icon={Gauge}
              busy={busy === "gauge-catalog"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction(
                  "gauge-catalog",
                  "کاتالوگ گیج‌ها",
                  queueCyclicalWavesV2GaugeCatalogSync,
                )
              }
            >
              کاتالوگ گیج‌ها
            </ActionButton>
            <ActionButton
              busy={busy === "gauges"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction("gauges", "جزئیات گیج‌ها", queueCyclicalWavesV2GaugeDetailsSync)
              }
            >
              جزئیات گیج‌ها
            </ActionButton>
            <ActionButton
              busy={busy === "equilibrium-catalog"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction(
                  "equilibrium-catalog",
                  "کاتالوگ قیمت تعادلی",
                  queueCyclicalWavesV2EquilibriumCatalogSync,
                )
              }
            >
              کاتالوگ قیمت تعادلی
            </ActionButton>
            <ActionButton
              busy={busy === "equilibrium-ranges"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction(
                  "equilibrium-ranges",
                  "بازه‌های قیمت تعادلی",
                  queueCyclicalWavesV2EquilibriumRangesSync,
                )
              }
            >
              بازه‌های قیمت تعادلی
            </ActionButton>
          </ActionGroup>

          <ActionGroup title="یک نماد" hint="نماد را بنویسید، بعد یکی از دو عمل را بزنید.">
            <div className="relative">
              <Search
                aria-hidden="true"
                className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-slate-400"
              />
              <input
                value={ticker}
                onChange={(event) => setTicker(event.target.value)}
                placeholder="مثلاً فولاد"
                aria-label="نماد"
                className={`${fieldClass} w-40 ps-9`}
              />
            </div>
            <ActionButton
              busy={busy === "ticker"}
              disabled={actionsDisabled || trimmedTicker === ""}
              onRun={() =>
                void runAction("ticker", `همگام‌سازی ${trimmedTicker}`, () =>
                  runCyclicalWavesV2TickerSync(trimmedTicker),
                )
              }
            >
              همگام‌سازی یک نماد
            </ActionButton>
            <ActionButton
              busy={busy === "ticker-gauge"}
              disabled={actionsDisabled || trimmedTicker === ""}
              onRun={() =>
                void runAction("ticker-gauge", `گیج و قیمت تعادلی ${trimmedTicker}`, () =>
                  runCyclicalWavesV2TickerGaugeEquilibriumSync(trimmedTicker),
                )
              }
            >
              گیج و قیمت تعادلی یک نماد
            </ActionButton>
          </ActionGroup>

          <ActionGroup title="تحلیل جامع و همگام‌سازی کامل">
            <select
              value={analysisMode}
              onChange={(event) =>
                setAnalysisMode(event.target.value as CyclicalWavesV2AnalysisMode)
              }
              aria-label="حالت تحلیل جامع"
              className={fieldClass}
            >
              <option value="incremental">افزایشی (فقط تغییرها)</option>
              <option value="full">کامل (همهٔ نمادها)</option>
            </select>
            <ActionButton
              icon={Sigma}
              busy={busy === "analysis"}
              disabled={actionsDisabled}
              onRun={() =>
                void runAction("analysis", cyclicalWavesScopeLabel("Analysis", analysisMode), () =>
                  queueCyclicalWavesV2AnalysisSync(analysisMode),
                )
              }
            >
              تحلیل جامع
            </ActionButton>
            <ActionButton
              icon={TriangleAlert}
              tone="danger"
              busy={busy === "full"}
              disabled={actionsDisabled}
              confirm={{
                title: "همگام‌سازی کامل در صف قرار گیرد؟",
                description:
                  "همهٔ بخش‌های CyclicalWaves v2 برای همهٔ نمادها دوباره دریافت می‌شوند. این کار طولانی است و تا پایان آن همگام‌سازی دیگری اجرا نمی‌شود.",
                confirmLabel: "بله، در صف بگذار",
              }}
              onRun={() => void runAction("full", "همگام‌سازی کامل", queueCyclicalWavesV2FullSync)}
            >
              همگام‌سازی کامل
            </ActionButton>
          </ActionGroup>
        </div>
      </SectionCard>

      <SectionCard
        title="اجراهای اخیر"
        description={`${faNumber(RECENT_RUN_LIMIT)} اجرای آخر. برای دیدن جزئیات و متن خطا، «جزئیات» هر ردیف را بزنید.`}
        flush
      >
        {recentRuns.length === 0 ? (
          <EmptyState icon={History} title="اجرایی ثبت نشده است." />
        ) : (
          <Table>
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                <OpsHead>بخش / نماد</OpsHead>
                <OpsHead>منشأ</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead>زمان درخواست</OpsHead>
                <OpsHead>مدت</OpsHead>
                <OpsHead numeric>کل</OpsHead>
                <OpsHead numeric>به‌روز</OpsHead>
                <OpsHead numeric>بدون تغییر</OpsHead>
                <OpsHead numeric>خطا</OpsHead>
                <OpsHead>
                  <span className="sr-only">جزئیات</span>
                </OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {recentRuns.map((run) => {
                const scope = cyclicalWavesScopeLabel(run.scope, run.analysisMode);
                return (
                  <TableRow key={run.runId}>
                    <TableCell className={opsCell} title={run.scope}>
                      <span className="block whitespace-nowrap font-medium text-slate-900">
                        {scope}
                      </span>
                      {run.ticker && (
                        <span className="block text-xs text-slate-500">{run.ticker}</span>
                      )}
                    </TableCell>
                    <TableCell className={`${opsCell} whitespace-nowrap`} title={run.trigger}>
                      {triggerLabel(run.trigger)}
                    </TableCell>
                    <TableCell className={opsCell}>
                      <RunStatusBadge status={run.status} />
                    </TableCell>
                    <TableCell className={opsCell}>
                      <DateTimeText value={run.requestedAt} />
                    </TableCell>
                    <TableCell className={`${opsCell} whitespace-nowrap`}>
                      {run.startedAt && run.completedAt
                        ? opsElapsed(run.startedAt, run.completedAt)
                        : "—"}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(run.counts.total)}</TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(run.counts.updated)}</TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(run.counts.unchanged)}
                    </TableCell>
                    <TableCell
                      className={`${opsNumericCell} ${run.counts.failed > 0 ? "font-semibold text-rose-700" : ""}`}
                    >
                      {faNumber(run.counts.failed)}
                    </TableCell>
                    <TableCell className={`${opsCell} text-end`}>
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        aria-label={`جزئیات اجرای ${scope}${run.ticker ? ` ${run.ticker}` : ""}`}
                        className={`h-8 rounded-lg px-2.5 text-xs ${run.errorSummary ? "text-rose-700 hover:bg-rose-50 hover:text-rose-800" : "text-slate-600"}`}
                        onClick={() => setSelectedRun(run)}
                      >
                        {run.errorSummary && (
                          <TriangleAlert aria-hidden="true" className="size-3.5" />
                        )}
                        {run.errorSummary ? "خطا" : "جزئیات"}
                      </Button>
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <DetailSheet
        open={selectedRun !== null}
        onOpenChange={(open) => !open && setSelectedRun(null)}
        title={
          selectedRun
            ? `اجرای ${cyclicalWavesScopeLabel(selectedRun.scope, selectedRun.analysisMode)}`
            : "جزئیات اجرا"
        }
        description={selectedRun ? `شناسهٔ اجرا: ${selectedRun.runId}` : undefined}
      >
        {selectedRun && (
          <>
            <DetailList
              rows={[
                ["وضعیت", <RunStatusBadge key="s" status={selectedRun.status} />],
                ["نماد", selectedRun.ticker ?? "—"],
                ["منشأ", triggerLabel(selectedRun.trigger)],
                [
                  "درخواست‌کننده",
                  <span key="r" dir="ltr">
                    {selectedRun.requestedBy ?? "—"}
                  </span>,
                ],
                ["زمان درخواست", <DateTimeText key="q" value={selectedRun.requestedAt} />],
                ...(selectedRun.notBeforeUtc
                  ? ([
                      ["زودترین شروع", <DateTimeText key="n" value={selectedRun.notBeforeUtc} />],
                    ] as const)
                  : []),
                ["شروع", <DateTimeText key="b" value={selectedRun.startedAt} />],
                ["پایان", <DateTimeText key="e" value={selectedRun.completedAt} />],
                ["شمارش‌ها", formatCounts(selectedRun.counts)],
              ]}
            />
            <div>
              <p className="mb-2 text-xs font-bold text-slate-700">متن خطا</p>
              {selectedRun.errorSummary ? (
                <ErrorText>{selectedRun.errorSummary}</ErrorText>
              ) : (
                <p className="text-xs text-slate-500">این اجرا خطایی ثبت نکرده است.</p>
              )}
            </div>
          </>
        )}
      </DetailSheet>
    </div>
  );
}
