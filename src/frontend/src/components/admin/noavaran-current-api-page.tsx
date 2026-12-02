import { useCallback, useEffect, useState } from "react";
import {
  CalendarClock,
  CheckCircle2,
  Database,
  History,
  Play,
  Plug,
  RefreshCw,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import {
  type AdminCurrentApiHealthResponse,
  type AdminNadpcoApiSyncStateItem,
  type AdminNadpcoScheduledSyncStatusResponse,
  type AdminMonthlyActivityBackfillProgressResponse,
  type AdminMonthlyActivityBackfillBatchResponse,
  type AdminFundamentalIndexCatchUpRunResponse,
  getNadpcoHealth,
  getNadpcoSyncState,
  getNadpcoScheduledSyncStatus,
  getMonthlyActivityBackfillProgress,
  getMonthlyActivityBackfillBatches,
  getFundamentalIndexCatchUpRuns,
  runNadpcoScheduledSync,
  runNadpcoIncrementalSync,
  startMonthlyActivityBackfill,
  runFundamentalIndexCatchUp,
} from "@/integrations/financial-copilot/data-admin-client";
import { faDigits, faNumber, opsElapsed, shamsiMonthLabel, triggerLabel } from "./data-ops-labels";
import {
  ActionButton,
  DateTimeText,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  RunStatusBadge,
  SectionCard,
  StatTile,
  opsCell,
  opsNumericCell,
  opsTabsList,
  opsTabsTrigger,
} from "./data-ops-ui";

// Change 055 data-operations-redesign: the Noavaran Amin current API console, in Persian and split into tabs.
// Calls, parameters and the busy/disabled rules are unchanged.

const CATCH_UP_FROM_YEAR = 1403;
const CATCH_UP_TO_YEAR = 1405;

function isActiveBackfillBatch(batch: AdminMonthlyActivityBackfillBatchResponse) {
  return (
    batch.completedAt === null &&
    ["Queued", "Publishing", "InProgress", "PublishFailed"].includes(batch.status)
  );
}

type Detail = {
  title: string;
  rows: Array<readonly [string, React.ReactNode]>;
  error: string | null;
};

function DetailButton({
  label,
  hasError,
  onClick,
}: {
  label: string;
  hasError: boolean;
  onClick: () => void;
}) {
  return (
    <Button
      type="button"
      variant="ghost"
      size="sm"
      aria-label={label}
      className={`h-8 rounded-lg px-2.5 text-xs ${hasError ? "text-rose-700 hover:bg-rose-50 hover:text-rose-800" : "text-slate-600"}`}
      onClick={onClick}
    >
      {hasError ? "خطا" : "جزئیات"}
    </Button>
  );
}

export function NadpcoCurrentApiPage() {
  const [health, setHealth] = useState<AdminCurrentApiHealthResponse | null>(null);
  const [syncState, setSyncState] = useState<AdminNadpcoApiSyncStateItem[]>([]);
  const [scheduledStatus, setScheduledStatus] =
    useState<AdminNadpcoScheduledSyncStatusResponse | null>(null);
  const [backfill, setBackfill] = useState<AdminMonthlyActivityBackfillProgressResponse | null>(
    null,
  );
  const [backfillBatches, setBackfillBatches] = useState<
    AdminMonthlyActivityBackfillBatchResponse[]
  >([]);
  const [catchUpRuns, setCatchUpRuns] = useState<AdminFundamentalIndexCatchUpRunResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [lastMsg, setLastMsg] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [detail, setDetail] = useState<Detail | null>(null);

  const reload = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [h, ss, sched, bf, batches, cu] = await Promise.all([
        getNadpcoHealth(),
        getNadpcoSyncState(),
        getNadpcoScheduledSyncStatus(),
        getMonthlyActivityBackfillProgress(),
        getMonthlyActivityBackfillBatches(20),
        getFundamentalIndexCatchUpRuns(10),
      ]);
      setHealth(h);
      setSyncState(ss);
      setScheduledStatus(sched);
      setBackfill(bf);
      setBackfillBatches(batches);
      setCatchUpRuns(cu);
    } catch (e) {
      setError(e instanceof Error ? e.message : "وضعیت رابط فعلی نواوران خوانده نشد.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    reload();
  }, [reload]);

  async function doAction(key: string, fn: () => Promise<unknown>, msg: string) {
    setBusy(key);
    setActionError(null);
    setLastMsg(null);
    try {
      await fn();
      setLastMsg(msg);
      await reload();
    } catch (e) {
      setActionError(e instanceof Error ? e.message : "عملیات ناموفق بود.");
    } finally {
      setBusy(null);
    }
  }

  if (loading) return <LoadingBlocks count={4} />;

  const backfillRunning = backfillBatches.some(isActiveBackfillBatch);
  const months = backfill?.months ?? [];
  const currentRun = scheduledStatus?.currentRun ?? null;
  const recentRuns = scheduledStatus?.recentRuns ?? [];

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Plug}
        title="رابط فعلی نواوران"
        description="رابط HTTP فعلی نواوران امین؛ همگام‌سازی افزایشی دوره‌ای داده‌ها از سال ۱۴۰۳ به بعد."
        actions={
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-9 rounded-lg border-slate-200 bg-white"
            onClick={reload}
            disabled={loading}
          >
            <RefreshCw aria-hidden="true" className="size-4" />
            بازخوانی
          </Button>
        }
      />

      {error && <Notice tone="error">{error}</Notice>}
      {actionError && <Notice tone="error">{actionError}</Notice>}
      {lastMsg && <Notice tone="success">{lastMsg}</Notice>}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatTile
          label="وضعیت رابط"
          value={health?.isReachable ? "در دسترس" : "در دسترس نیست"}
          tone={health?.isReachable ? "success" : "danger"}
          hint={health?.errorMessage ?? undefined}
        />
        <StatTile
          label="زمان پاسخ"
          value={health?.latencyMs != null ? `${faNumber(health.latencyMs)} میلی‌ثانیه` : "—"}
        />
        <StatTile
          label="آخرین بررسی"
          value={<DateTimeText value={health?.lastCheckedAt ?? null} />}
        />
        <StatTile
          label="اجرای زمان‌بندی‌شدهٔ بعدی"
          value={<DateTimeText value={scheduledStatus?.nextScheduledAt ?? null} />}
        />
      </div>

      <Tabs defaultValue="scheduled" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="scheduled" className={opsTabsTrigger}>
            همگام‌سازی زمان‌بندی‌شده
          </TabsTrigger>
          <TabsTrigger value="datasets" className={opsTabsTrigger}>
            پیشرفت داده‌ها
          </TabsTrigger>
          <TabsTrigger value="backfill" className={opsTabsTrigger}>
            تکمیل فعالیت ماهانه
          </TabsTrigger>
          <TabsTrigger value="catchup" className={opsTabsTrigger}>
            شاخص‌های بنیادی
          </TabsTrigger>
        </TabsList>

        <TabsContent value="scheduled" className="mt-5 space-y-4">
          {currentRun && (
            <Notice tone="running">
              در حال اجرا از <DateTimeText value={currentRun.startedAt} />؛{" "}
              {faNumber(currentRun.processedCompanies)} شرکت پردازش شده است.
            </Notice>
          )}
          <SectionCard
            title="اجراهای همگام‌سازی زمان‌بندی‌شده"
            description="همهٔ داده‌های فعال برای همهٔ شرکت‌ها، به ترتیب زمان‌بندی سرور."
            flush
            actions={
              <ActionButton
                variant="default"
                icon={Play}
                busy={busy === "scheduled"}
                disabled={busy !== null}
                confirm={{
                  title: "همگام‌سازی زمان‌بندی‌شده همین حالا اجرا شود؟",
                  description:
                    "یک اجرای کامل خارج از نوبت شروع می‌شود و همهٔ داده‌های فعال را برای همهٔ شرکت‌ها از رابط نواوران می‌گیرد.",
                  confirmLabel: "بله، اجرا کن",
                }}
                onRun={() =>
                  doAction(
                    "scheduled",
                    () => runNadpcoScheduledSync(),
                    "همگام‌سازی زمان‌بندی‌شده شروع شد.",
                  )
                }
              >
                اجرای اکنون
              </ActionButton>
            }
          >
            {recentRuns.length === 0 ? (
              <EmptyState icon={History} title="هنوز اجرایی ثبت نشده است." />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow className="hover:bg-transparent">
                    <OpsHead>وضعیت</OpsHead>
                    <OpsHead>منشأ</OpsHead>
                    <OpsHead>شروع</OpsHead>
                    <OpsHead>مدت</OpsHead>
                    <OpsHead numeric>شرکت‌ها</OpsHead>
                    <OpsHead numeric>خطا</OpsHead>
                    <OpsHead>
                      <span className="sr-only">جزئیات</span>
                    </OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {recentRuns.map((run) => (
                    <TableRow key={run.runId}>
                      <TableCell className={opsCell}>
                        <RunStatusBadge status={run.status} />
                      </TableCell>
                      <TableCell
                        className={`${opsCell} whitespace-nowrap`}
                        title={run.triggerSource}
                      >
                        {triggerLabel(run.triggerSource)}
                      </TableCell>
                      <TableCell className={opsCell}>
                        <DateTimeText value={run.startedAt} />
                      </TableCell>
                      <TableCell className={`${opsCell} whitespace-nowrap`}>
                        {opsElapsed(run.startedAt, run.completedAt)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(run.processedCompanies)}
                      </TableCell>
                      <TableCell
                        className={`${opsNumericCell} ${run.errorCount > 0 ? "font-semibold text-rose-700" : ""}`}
                      >
                        {faNumber(run.errorCount)}
                      </TableCell>
                      <TableCell className={`${opsCell} text-end`}>
                        <DetailButton
                          label="جزئیات اجرای زمان‌بندی‌شده"
                          hasError={Boolean(run.errorMessage)}
                          onClick={() =>
                            setDetail({
                              title: "اجرای همگام‌سازی زمان‌بندی‌شده",
                              rows: [
                                [
                                  "شناسه",
                                  <span key="i" dir="ltr" className="font-mono text-xs">
                                    {run.runId}
                                  </span>,
                                ],
                                ["وضعیت", <RunStatusBadge key="s" status={run.status} />],
                                ["منشأ", triggerLabel(run.triggerSource)],
                                ["دلیل", run.reason ?? "—"],
                                ["شروع", <DateTimeText key="b" value={run.startedAt} />],
                                ["پایان", <DateTimeText key="e" value={run.completedAt} />],
                                ["شرکت‌های پردازش‌شده", faNumber(run.processedCompanies)],
                                ["تعداد خطا", faNumber(run.errorCount)],
                              ],
                              error: run.errorMessage,
                            })
                          }
                        />
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </SectionCard>
        </TabsContent>

        <TabsContent value="datasets" className="mt-5">
          <SectionCard
            title="پیشرفت هر مجموعه‌داده"
            description="نقطهٔ پیشرفت (Watermark) تاریخ آخرین داده‌ای است که از رابط گرفته شده است."
            flush
            actions={
              <ActionButton
                icon={RefreshCw}
                busy={busy === "incremental"}
                disabled={busy !== null}
                onRun={() =>
                  doAction(
                    "incremental",
                    () => runNadpcoIncrementalSync(),
                    "همگام‌سازی افزایشی شروع شد.",
                  )
                }
              >
                همگام‌سازی افزایشی
              </ActionButton>
            }
          >
            {syncState.length === 0 ? (
              <EmptyState icon={Database} title="هنوز مجموعه‌داده‌ای همگام نشده است." />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow className="hover:bg-transparent">
                    <OpsHead>مجموعه‌داده</OpsHead>
                    <OpsHead>نقطهٔ پیشرفت</OpsHead>
                    <OpsHead>شروع آخرین اجرا</OpsHead>
                    <OpsHead>پایان آخرین اجرا</OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {syncState.map((s) => (
                    <TableRow key={s.dataset}>
                      <TableCell className={opsCell}>
                        <span dir="ltr" className="font-mono text-xs text-slate-800">
                          {s.dataset}
                        </span>
                      </TableCell>
                      <TableCell className={opsCell}>
                        <DateTimeText value={s.watermark} />
                      </TableCell>
                      <TableCell className={opsCell}>
                        <DateTimeText value={s.lastRunStartedAt} />
                      </TableCell>
                      <TableCell className={opsCell}>
                        <DateTimeText value={s.lastRunCompletedAt} />
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </SectionCard>
        </TabsContent>

        <TabsContent value="backfill" className="mt-5 space-y-4">
          <SectionCard
            title="تکمیل فعالیت ماهانه"
            description="ماه‌های شمسی را از جدیدترین به قدیمی‌ترین می‌پیماید و اگر قطع شود از همان‌جا ادامه می‌دهد."
            actions={
              <ActionButton
                icon={CalendarClock}
                busy={busy === "backfill"}
                disabled={busy !== null || backfillRunning}
                onRun={() =>
                  doAction(
                    "backfill",
                    () => startMonthlyActivityBackfill(),
                    "تکمیل ماهانه شروع شد.",
                  )
                }
              >
                {backfillRunning ? "در حال اجرا…" : "شروع تکمیل"}
              </ActionButton>
            }
          >
            {backfill && (
              <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
                <StatTile
                  label="ماه‌های انجام‌شده"
                  tone="success"
                  value={faNumber(months.filter((month) => month.status === "Completed").length)}
                />
                <StatTile
                  label="ماه‌های در انتظار"
                  tone="warning"
                  value={faNumber(months.filter((month) => month.status === "Pending").length)}
                />
                <StatTile
                  label="شرکت‌های ناموفق"
                  tone="danger"
                  value={faNumber(months.reduce((sum, month) => sum + month.companiesFailed, 0))}
                />
                <StatTile
                  label="منتظر انتشار داده"
                  hint="بعداً دوباره تلاش می‌شود"
                  value={faNumber(months.reduce((sum, month) => sum + month.companiesNoDataYet, 0))}
                />
              </div>
            )}
            {backfill?.isCompleted && (
              <p className="mt-3 flex items-center gap-1.5 text-xs font-medium text-emerald-700">
                <CheckCircle2 aria-hidden="true" className="size-4" /> تکمیل ماهانه به پایان رسیده
                است.
              </p>
            )}
          </SectionCard>

          <SectionCard title="دسته‌های ارسال‌شده" flush>
            {backfillBatches.length === 0 ? (
              <EmptyState icon={History} title="هنوز دسته‌ای ساخته نشده است." />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow className="hover:bg-transparent">
                    <OpsHead>دسته</OpsHead>
                    <OpsHead>بازه</OpsHead>
                    <OpsHead>وضعیت</OpsHead>
                    <OpsHead>زمان ساخت</OpsHead>
                    <OpsHead numeric>برنامه</OpsHead>
                    <OpsHead numeric>ارسال‌شده</OpsHead>
                    <OpsHead numeric>پردازش‌شده</OpsHead>
                    <OpsHead numeric>ناموفق</OpsHead>
                    <OpsHead numeric>تکرار بعدی</OpsHead>
                    <OpsHead>
                      <span className="sr-only">جزئیات</span>
                    </OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {backfillBatches.map((batch) => {
                    const scope =
                      batch.targetShamsiYear && batch.targetShamsiMonth
                        ? shamsiMonthLabel(batch.targetShamsiYear, batch.targetShamsiMonth)
                        : "همهٔ ماه‌ها";
                    return (
                      <TableRow key={batch.batchId}>
                        <TableCell className={opsCell} title={batch.batchId}>
                          <span dir="ltr" className="font-mono text-xs">
                            {batch.batchId.slice(0, 8)}
                          </span>
                        </TableCell>
                        <TableCell className={`${opsCell} tabular-nums`}>{scope}</TableCell>
                        <TableCell className={opsCell}>
                          <RunStatusBadge status={batch.status} />
                        </TableCell>
                        <TableCell className={opsCell}>
                          <DateTimeText value={batch.createdAt} />
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faNumber(batch.plannedCount)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faNumber(batch.publishedCount)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faNumber(batch.processedCount)}
                        </TableCell>
                        <TableCell
                          className={`${opsNumericCell} ${batch.failedCount > 0 ? "font-semibold text-rose-700" : ""}`}
                        >
                          {faNumber(batch.failedCount)}
                        </TableCell>
                        <TableCell
                          className={`${opsNumericCell} ${batch.retryableCount > 0 ? "text-amber-700" : ""}`}
                        >
                          {faNumber(batch.retryableCount)}
                        </TableCell>
                        <TableCell className={`${opsCell} text-end`}>
                          <DetailButton
                            label={`جزئیات دستهٔ ${scope}`}
                            hasError={Boolean(batch.lastError)}
                            onClick={() =>
                              setDetail({
                                title: `دستهٔ تکمیل ماهانه (${scope})`,
                                rows: [
                                  [
                                    "شناسه",
                                    <span key="i" dir="ltr" className="font-mono text-xs">
                                      {batch.batchId}
                                    </span>,
                                  ],
                                  ["وضعیت", <RunStatusBadge key="s" status={batch.status} />],
                                  [
                                    "درخواست‌کننده",
                                    <span key="r" dir="ltr">
                                      {batch.requestedBy}
                                    </span>,
                                  ],
                                  ["زمان ساخت", <DateTimeText key="c" value={batch.createdAt} />],
                                  [
                                    "شروع ارسال",
                                    <DateTimeText key="p" value={batch.publishingStartedAt} />,
                                  ],
                                  [
                                    "پایان ارسال",
                                    <DateTimeText key="d" value={batch.publishedAt} />,
                                  ],
                                  ["پایان", <DateTimeText key="e" value={batch.completedAt} />],
                                ],
                                error: batch.lastError,
                              })
                            }
                          />
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            )}
          </SectionCard>
        </TabsContent>

        <TabsContent value="catchup" className="mt-5">
          <SectionCard
            title="جبران شاخص‌های بنیادی"
            description={`همهٔ شاخص‌های ارائه‌دهنده را برای همهٔ شرکت‌ها در سال‌های ${faDigits(CATCH_UP_FROM_YEAR)} تا ${faDigits(CATCH_UP_TO_YEAR)} می‌گیرد.`}
            flush
            actions={
              <ActionButton
                icon={Play}
                busy={busy === "catchup"}
                disabled={busy !== null}
                onRun={() =>
                  doAction(
                    "catchup",
                    () => runFundamentalIndexCatchUp(CATCH_UP_FROM_YEAR, CATCH_UP_TO_YEAR),
                    "جبران شاخص‌های بنیادی شروع شد.",
                  )
                }
              >
                اجرای جبران
              </ActionButton>
            }
          >
            {catchUpRuns.length === 0 ? (
              <EmptyState icon={History} title="هنوز اجرایی ثبت نشده است." />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow className="hover:bg-transparent">
                    <OpsHead>وضعیت</OpsHead>
                    <OpsHead>شروع</OpsHead>
                    <OpsHead>مدت</OpsHead>
                    <OpsHead>سال‌ها</OpsHead>
                    <OpsHead numeric>شرکت‌ها</OpsHead>
                    <OpsHead numeric>خطا</OpsHead>
                    <OpsHead>
                      <span className="sr-only">جزئیات</span>
                    </OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {catchUpRuns.map((run) => (
                    <TableRow key={run.runId}>
                      <TableCell className={opsCell}>
                        <RunStatusBadge status={run.status} />
                      </TableCell>
                      <TableCell className={opsCell}>
                        <DateTimeText value={run.startedAt} />
                      </TableCell>
                      <TableCell className={`${opsCell} whitespace-nowrap`}>
                        {opsElapsed(run.startedAt, run.completedAt)}
                      </TableCell>
                      <TableCell className={`${opsCell} whitespace-nowrap tabular-nums`}>
                        {faDigits(run.fromShamsiYear)}–{faDigits(run.toShamsiYear)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(run.processedCompanies)}
                      </TableCell>
                      <TableCell
                        className={`${opsNumericCell} ${run.errorCount > 0 ? "font-semibold text-rose-700" : ""}`}
                      >
                        {faNumber(run.errorCount)}
                      </TableCell>
                      <TableCell className={`${opsCell} text-end`}>
                        <DetailButton
                          label="جزئیات اجرای جبران"
                          hasError={Boolean(run.errorMessage)}
                          onClick={() =>
                            setDetail({
                              title: "اجرای جبران شاخص‌های بنیادی",
                              rows: [
                                [
                                  "شناسه",
                                  <span key="i" dir="ltr" className="font-mono text-xs">
                                    {run.runId}
                                  </span>,
                                ],
                                ["وضعیت", <RunStatusBadge key="s" status={run.status} />],
                                ["شروع", <DateTimeText key="b" value={run.startedAt} />],
                                ["پایان", <DateTimeText key="e" value={run.completedAt} />],
                                ["شرکت‌های پردازش‌شده", faNumber(run.processedCompanies)],
                                ["تعداد خطا", faNumber(run.errorCount)],
                              ],
                              error: run.errorMessage,
                            })
                          }
                        />
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </SectionCard>
        </TabsContent>
      </Tabs>

      <DetailSheet
        open={detail !== null}
        onOpenChange={(open) => !open && setDetail(null)}
        title={detail?.title ?? "جزئیات"}
      >
        {detail && (
          <>
            <DetailList rows={detail.rows} />
            <div>
              <p className="mb-2 text-xs font-bold text-slate-700">متن خطا</p>
              {detail.error ? (
                <ErrorText>{detail.error}</ErrorText>
              ) : (
                <p className="text-xs text-slate-500">خطایی ثبت نشده است.</p>
              )}
            </div>
          </>
        )}
      </DetailSheet>
    </div>
  );
}
