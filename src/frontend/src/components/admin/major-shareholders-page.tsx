import { useCallback, useEffect, useState } from "react";
import {
  CalendarClock,
  Download,
  Eye,
  History,
  RefreshCw,
  Search,
  TriangleAlert,
  Users,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type HolderChangeKind,
  type InstrumentShareholders,
  type ShareholderInstrument,
  type ShareholderReadOutcome,
  type ShareholderRun,
  type ShareholderStatus,
  getInstrumentShareholders,
  getShareholderStatus,
  queueShareholdersForAllSymbols,
  searchShareholderInstruments,
  syncShareholdersForSymbol,
} from "@/integrations/financial-copilot/shareholders-admin-client";
import { formatDisclosurePublicationDate } from "@/lib/format/disclosure";
import { type OpsTone, faNumber, opsElapsed, triggerLabel } from "./data-ops-labels";
import { ShareholderBackfillSection } from "./major-shareholders-backfill";
import {
  SHAREHOLDERS_SWITCH_KEY,
  describeShareholdersError,
  isBackfillActive,
  scheduleRetryLabel,
  scheduleSlotLabel,
} from "./major-shareholders-format";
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
  ToneBadge,
  opsCell,
  opsNumericCell,
} from "./data-ops-ui";

// Feature 181 — major shareholders (≥1%) from TSETMC: status, manual runs and one symbol's stored list.

const POLL_INTERVAL_MS = 5_000;
const SEARCH_DELAY_MS = 300;

const changeLabels: Record<HolderChangeKind, { label: string; tone: OpsTone } | null> = {
  Entered: { label: "ورود", tone: "success" },
  Left: { label: "خروج", tone: "danger" },
  Increased: { label: "افزایش", tone: "info" },
  Decreased: { label: "کاهش", tone: "warning" },
  Unchanged: null,
};

const readOutcomes: Record<Exclude<ShareholderReadOutcome, "Failed">, string> = {
  Changed: "فهرست تازه ذخیره شد.",
  Unchanged: "فهرست نسبت به آخرین فهرست ذخیره‌شده تغییری نکرده است.",
  Empty: "TSETMC برای این نماد فهرستی برنگرداند.",
  Refused: "فهرست TSETMC نامعتبر بود و ذخیره نشد.",
};

/** A Gregorian date-only value («2026-12-05») as a Jalali date. */
function jalaliDay(value: string | null | undefined) {
  return value ? formatDisclosurePublicationDate(value) : "—";
}

function percentText(value: number | null | undefined) {
  return value == null ? "—" : `${value.toLocaleString("fa-IR", { maximumFractionDigits: 3 })}٪`;
}

function runCounts(run: ShareholderRun) {
  return [
    `برنامه ${faNumber(run.planned)}`,
    `خوانده ${faNumber(run.processed)}`,
    `تغییر ${faNumber(run.changed)}`,
    `بدون تغییر ${faNumber(run.unchanged)}`,
    `خالی ${faNumber(run.empty)}`,
    `نامعتبر ${faNumber(run.refused)}`,
    `خطا ${faNumber(run.failed)}`,
  ].join(" · ");
}

function runScope(run: ShareholderRun) {
  if (run.scope === "Backfill")
    return run.instrumentCode ? "فهرست‌های گذشتهٔ یک نماد" : "فهرست‌های گذشته";
  return run.scope === "AllSymbols" ? "همهٔ نمادها" : "یک نماد";
}

function Setting({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-3 py-2 text-sm">
      <dt className="text-slate-500">{label}</dt>
      <dd className="min-w-0 text-end font-medium text-slate-800">{children}</dd>
    </div>
  );
}

const fieldClass =
  "h-9 rounded-lg border border-slate-200 bg-white px-3 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20";

type Busy = "all" | "one" | "view" | null;

export function MajorShareholdersPage() {
  const [status, setStatus] = useState<ShareholderStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<Busy>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [query, setQuery] = useState("");
  const [matches, setMatches] = useState<ShareholderInstrument[]>([]);
  const [selected, setSelected] = useState<ShareholderInstrument | null>(null);
  const [view, setView] = useState<InstrumentShareholders | null>(null);
  const [selectedRun, setSelectedRun] = useState<ShareholderRun | null>(null);

  const reload = useCallback(async () => {
    setError(null);
    try {
      setStatus(await getShareholderStatus());
    } catch (e) {
      setError(describeShareholdersError(e));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void reload();
  }, [reload]);

  const hasActiveRun = status?.activeRun != null;
  // A backfill runs for hours in the background; its progress is followed the same way.
  const polls = hasActiveRun || isBackfillActive(status?.backfill);

  useEffect(() => {
    if (!polls) return;
    const timer = window.setInterval(() => void reload(), POLL_INTERVAL_MS);
    return () => window.clearInterval(timer);
  }, [polls, reload]);

  useEffect(() => {
    const text = query.trim();
    if (text.length < 2 || text === selected?.symbol) {
      setMatches([]);
      return;
    }
    let current = true;
    const timer = window.setTimeout(() => {
      searchShareholderInstruments(text)
        .then((found) => current && setMatches(found))
        .catch(() => current && setMatches([]));
    }, SEARCH_DELAY_MS);
    return () => {
      current = false;
      window.clearTimeout(timer);
    };
  }, [query, selected]);

  function choose(instrument: ShareholderInstrument) {
    setSelected(instrument);
    setQuery(instrument.symbol);
    setMatches([]);
    setView(null);
  }

  async function act(key: Exclude<Busy, null>, work: () => Promise<void>) {
    setBusy(key);
    setActionError(null);
    setMessage(null);
    try {
      await work();
    } catch (e) {
      setActionError(describeShareholdersError(e));
    } finally {
      setBusy(null);
      if (key !== "view") await reload();
    }
  }

  const queueAll = () =>
    act("all", async () => {
      const run = await queueShareholdersForAllSymbols();
      setMessage(
        run.status === "Queued"
          ? "دریافت همهٔ نمادها در صف پردازش پس‌زمینه قرار گرفت."
          : "یک دریافت همهٔ نمادها از قبل فعال است؛ وضعیت آن در بالا دیده می‌شود.",
      );
    });

  const syncOne = (instrument: ShareholderInstrument) =>
    act("one", async () => {
      const result = await syncShareholdersForSymbol(instrument.instrumentCode);
      setView(result.instrument);
      const text = result.outcome === "Failed" ? result.error : readOutcomes[result.outcome];
      setMessage(
        `${instrument.symbol}: ${text ?? ""}${result.error && result.outcome !== "Failed" ? ` (${result.error})` : ""}`,
      );
    });

  const showOne = (instrument: ShareholderInstrument) =>
    act("view", async () => setView(await getInstrumentShareholders(instrument.instrumentCode)));

  if (loading) return <LoadingBlocks />;

  const enabled = status?.enabled ?? false;
  const recentRuns = status?.recentRuns ?? [];

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Users}
        title="سهامداران عمده"
        description="سهامداران بالای یک درصد هر سهم از TSETMC. فهرست هر روز با تاریخ همان روز دریافت ذخیره می‌شود، فقط وقتی با فهرست قبلی فرق داشته باشد."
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

      {status && !enabled && (
        <Notice tone="warning">
          دریافت سهامداران عمده خاموش است. برای روشن کردن،{" "}
          <span dir="ltr" className="font-mono text-xs">
            {SHAREHOLDERS_SWITCH_KEY}=true
          </span>{" "}
          را در تنظیمات سرور بگذارید. داده‌های ذخیره‌شده همچنان دیده می‌شوند.
        </Notice>
      )}

      {status?.activeRun && (
        <Notice tone="running">
          <span className="font-semibold">در حال دریافت همهٔ نمادها</span>{" "}
          <RunStatusBadge status={status.activeRun.status} />
          <span className="mt-1 block text-xs tabular-nums">{runCounts(status.activeRun)}</span>
          <span className="mt-0.5 block text-xs">وضعیت هر ۵ ثانیه به‌روز می‌شود.</span>
        </Notice>
      )}

      {actionError && <Notice tone="error">{actionError}</Notice>}
      {message && <Notice tone="success">{message}</Notice>}

      {status && (
        <SectionCard
          title="وضعیت و زمان‌بندی"
          description="زمان‌ها به وقت تهران است. اگر در نوبت چهارشنبه دادهٔ تازه نباشد، نوبت‌های بعدی دوباره تلاش می‌کنند."
        >
          <div className="grid gap-3 md:grid-cols-2">
            <dl className="divide-y divide-slate-200/70 rounded-xl border border-slate-200/80 bg-slate-50/60 px-4 py-1">
              <Setting label="دریافت">
                <FlagValue value={status.enabled} />
              </Setting>
              <Setting label="اجرای زمان‌بندی‌شده">
                <FlagValue value={status.scheduleEnabled} />
              </Setting>
              <Setting label="نوبت بعدی">
                <DateTimeText value={status.nextAttempt} />
              </Setting>
              <Setting label="آخرین داده">
                {status.lastAfterSession ? (
                  <span title={`تاریخ انتشار در TSETMC: ${jalaliDay(status.lastPublishedFor)}`}>
                    پس از معاملات {jalaliDay(status.lastAfterSession)}
                  </span>
                ) : (
                  "هنوز دریافت کاملی انجام نشده"
                )}
              </Setting>
            </dl>
            <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 px-4 py-3">
              <p className="mb-2 flex items-center gap-2 text-xs font-bold text-slate-700">
                <CalendarClock aria-hidden="true" className="size-4 text-slate-400" />
                نوبت‌های دریافت
              </p>
              <ul className="flex flex-wrap gap-2">
                {status.scheduleTehran.map((slot) => (
                  <li
                    key={slot}
                    title={slot}
                    className="rounded-lg border border-slate-200 bg-white px-2.5 py-1 text-xs text-slate-700"
                  >
                    {scheduleSlotLabel(slot)}
                  </li>
                ))}
              </ul>
              {scheduleRetryLabel(status.scheduleRetryMinutes) && (
                <p className="mt-2 text-[11px] leading-5 text-slate-500">
                  {scheduleRetryLabel(status.scheduleRetryMinutes)}
                </p>
              )}
            </div>
          </div>
        </SectionCard>
      )}

      <SectionCard
        title="دریافت دستی"
        description="همهٔ نمادها در صف پس‌زمینه دریافت می‌شوند؛ یک نماد همین‌جا."
      >
        <div className="grid gap-3 lg:grid-cols-2">
          <div className="min-w-0 rounded-xl border border-slate-200/80 p-4">
            <p className="text-xs font-bold text-slate-700">همهٔ نمادها</p>
            <p className="mt-0.5 text-[11px] leading-5 text-slate-500">
              حدود هزار سهم، با مکث بین درخواست‌ها؛ چند دقیقه طول می‌کشد.
            </p>
            <div className="mt-3">
              <ActionButton
                icon={Download}
                busy={busy === "all"}
                disabled={!enabled || hasActiveRun || busy !== null}
                confirm={{
                  title: "دریافت سهامداران عمدهٔ همهٔ نمادها؟",
                  description:
                    "فهرست سهامداران عمدهٔ همهٔ سهم‌ها از TSETMC خوانده می‌شود و هر فهرستی که تغییر کرده باشد با تاریخ امروز ذخیره می‌شود.",
                  confirmLabel: "بله، دریافت کن",
                }}
                onRun={() => void queueAll()}
              >
                دریافت برای همه نمادها
              </ActionButton>
            </div>
          </div>

          <div className="min-w-0 rounded-xl border border-slate-200/80 p-4">
            <p className="text-xs font-bold text-slate-700">یک نماد</p>
            <div className="relative mt-3 w-full max-w-xs">
              <Search
                aria-hidden="true"
                className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-slate-400"
              />
              <input
                value={query}
                onChange={(event) => {
                  setQuery(event.target.value);
                  if (selected && event.target.value.trim() !== selected.symbol) setSelected(null);
                }}
                placeholder="نماد یا نام شرکت"
                aria-label="جست‌وجوی نماد"
                className={`${fieldClass} w-full ps-9`}
              />
              {matches.length > 0 && (
                <ul
                  aria-label="نمادهای پیدا شده"
                  className="absolute inset-x-0 top-full z-10 mt-1 max-h-64 overflow-auto rounded-lg border border-slate-200 bg-white py-1 shadow-lg"
                >
                  {matches.map((item) => (
                    <li key={item.instrumentCode}>
                      <button
                        type="button"
                        onClick={() => choose(item)}
                        className="flex w-full items-baseline gap-2 px-3 py-1.5 text-start text-sm hover:bg-slate-50"
                      >
                        <span className="font-semibold text-slate-900">{item.symbol}</span>
                        <span className="truncate text-xs text-slate-500">{item.name}</span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
            <div className="mt-3 flex flex-wrap items-center gap-2">
              <ActionButton
                icon={Download}
                busy={busy === "one"}
                disabled={!enabled || selected === null || busy !== null}
                onRun={() => selected && void syncOne(selected)}
              >
                دریافت این نماد
              </ActionButton>
              <ActionButton
                icon={Eye}
                busy={busy === "view"}
                disabled={selected === null || busy !== null}
                onRun={() => selected && void showOne(selected)}
              >
                مشاهده
              </ActionButton>
            </div>
          </div>
        </div>
      </SectionCard>

      {status && (
        <ShareholderBackfillSection status={status} selected={selected} onChanged={reload} />
      )}

      {view && <InstrumentCard view={view} />}

      <SectionCard
        title="اجراهای اخیر"
        description="برای دیدن شمارش‌ها و متن خطا، «جزئیات» هر ردیف را بزنید."
        flush
      >
        {recentRuns.length === 0 ? (
          <EmptyState icon={History} title="اجرایی ثبت نشده است." />
        ) : (
          <Table>
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                <OpsHead>دامنه</OpsHead>
                <OpsHead>منشأ</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead>زمان درخواست</OpsHead>
                <OpsHead>مدت</OpsHead>
                <OpsHead>داده</OpsHead>
                <OpsHead numeric>خوانده</OpsHead>
                <OpsHead numeric>تغییر</OpsHead>
                <OpsHead numeric>خطا</OpsHead>
                <OpsHead>
                  <span className="sr-only">جزئیات</span>
                </OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {recentRuns.map((run) => (
                <TableRow key={run.id}>
                  <TableCell className={opsCell} title={run.scope}>
                    <span className="block whitespace-nowrap font-medium text-slate-900">
                      {runScope(run)}
                    </span>
                    {run.instrumentCode && (
                      <span dir="ltr" className="block font-mono text-[11px] text-slate-500">
                        {run.instrumentCode}
                      </span>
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
                    {opsElapsed(run.startedAt, run.completedAt)}
                  </TableCell>
                  <TableCell className={`${opsCell} whitespace-nowrap`}>
                    {run.afterSession ? `پس از معاملات ${jalaliDay(run.afterSession)}` : "—"}
                  </TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(run.processed)}
                    {run.planned > 0 && (
                      <span className="text-slate-400"> / {faNumber(run.planned)}</span>
                    )}
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.changed)}</TableCell>
                  <TableCell
                    className={`${opsNumericCell} ${run.failed > 0 ? "font-semibold text-rose-700" : ""}`}
                  >
                    {faNumber(run.failed)}
                  </TableCell>
                  <TableCell className={`${opsCell} text-end`}>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`جزئیات اجرای ${runScope(run)}`}
                      className={`h-8 rounded-lg px-2.5 text-xs ${run.lastError ? "text-rose-700 hover:bg-rose-50 hover:text-rose-800" : "text-slate-600"}`}
                      onClick={() => setSelectedRun(run)}
                    >
                      {run.lastError && <TriangleAlert aria-hidden="true" className="size-3.5" />}
                      {run.lastError ? "خطا" : "جزئیات"}
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <DetailSheet
        open={selectedRun !== null}
        onOpenChange={(open) => !open && setSelectedRun(null)}
        title={selectedRun ? `اجرای ${runScope(selectedRun)}` : "جزئیات اجرا"}
        description={selectedRun ? `شناسهٔ اجرا: ${selectedRun.id}` : undefined}
      >
        {selectedRun && (
          <>
            <DetailList
              rows={[
                ["وضعیت", <RunStatusBadge key="s" status={selectedRun.status} />],
                ["منشأ", triggerLabel(selectedRun.trigger)],
                [
                  "درخواست‌کننده",
                  <span key="r" dir="ltr">
                    {selectedRun.requestedBy}
                  </span>,
                ],
                ...(selectedRun.slot
                  ? ([["نوبت", <DateTimeText key="n" value={selectedRun.slot} />]] as const)
                  : []),
                ["زمان درخواست", <DateTimeText key="q" value={selectedRun.requestedAt} />],
                ["شروع", <DateTimeText key="b" value={selectedRun.startedAt} />],
                ["پایان", <DateTimeText key="e" value={selectedRun.completedAt} />],
                ["تاریخ انتشار در TSETMC", jalaliDay(selectedRun.publishedFor)],
                ["پس از معاملات", jalaliDay(selectedRun.afterSession)],
                ["شمارش‌ها", runCounts(selectedRun)],
                ["ردیف‌های کنارگذاشته", faNumber(selectedRun.rowsDropped)],
              ]}
            />
            <div>
              <p className="mb-2 text-xs font-bold text-slate-700">متن خطا</p>
              {selectedRun.lastError ? (
                <ErrorText>{selectedRun.lastError}</ErrorText>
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

/**
 * Change 181 «latest-session-date» (BUG-102): the list is dated by the latest session it is known to hold through.
 * When that session brought no change, the columns show none and one line names the last change (OQ-355).
 */
function instrumentDescription(view: InstrumentShareholders): string | undefined {
  if (!view.observedOn) return undefined;
  const asOf = view.asOf ?? view.observedOn;
  const list = view.asOfAfterSession
    ? `فهرست پس از معاملات ${jalaliDay(asOf)}`
    : `فهرست ${jalaliDay(asOf)}`;
  const stored = `${faNumber(view.snapshotDates.length)} فهرست ذخیره‌شده`;
  if (!view.changedOnLatestSession)
    return `${list} · بدون تغییر از ${jalaliDay(view.listSince ?? view.observedOn)} · ${stored}`;
  return view.previousObservedOn != null
    ? `${list} در مقایسه با فهرست ${jalaliDay(view.previousObservedOn)} · ${stored}`
    : `${list}؛ نخستین فهرست ذخیره‌شده · ${stored}`;
}

function InstrumentCard({ view }: { view: InstrumentShareholders }) {
  const compared = view.previousObservedOn != null;
  const lastChange =
    !view.changedOnLatestSession && compared
      ? `آخرین تغییر فهرست: ${jalaliDay(view.listSince ?? view.observedOn)}، نسبت به ${jalaliDay(view.previousObservedOn)}`
      : null;
  return (
    <SectionCard
      title={`سهامداران عمدهٔ ${view.symbol}`}
      description={instrumentDescription(view)}
      flush
    >
      {view.observedOn == null ? (
        <EmptyState icon={Users} title="برای این نماد هنوز فهرستی ذخیره نشده است." />
      ) : (
        <>
          {lastChange && (
            <p
              className="border-b border-slate-100 px-4 py-2 text-xs text-slate-600"
              data-testid="shareholders-last-change"
            >
              {lastChange}
            </p>
          )}
          <Table>
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                <OpsHead>سهامدار</OpsHead>
                <OpsHead numeric>تعداد سهم</OpsHead>
                <OpsHead numeric>درصد</OpsHead>
                {compared && <OpsHead numeric>درصد قبلی</OpsHead>}
                {compared && <OpsHead>تغییر</OpsHead>}
              </TableRow>
            </TableHeader>
            <TableBody>
              {view.changes.map((change) => {
                const badge = changeLabels[change.kind];
                return (
                  <TableRow key={`${change.kind}-${change.name}`}>
                    <TableCell className={`${opsCell} font-medium text-slate-900`}>
                      {change.name}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(change.currentShares)}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {percentText(change.currentPercent)}
                    </TableCell>
                    {compared && (
                      <TableCell className={opsNumericCell}>
                        {percentText(change.previousPercent)}
                      </TableCell>
                    )}
                    {compared && (
                      <TableCell className={opsCell}>
                        {badge ? (
                          <ToneBadge tone={badge.tone} title={change.kind}>
                            {badge.label}
                          </ToneBadge>
                        ) : (
                          <span className="text-slate-400">—</span>
                        )}
                      </TableCell>
                    )}
                  </TableRow>
                );
              })}
              <TableRow className="bg-slate-50/60 hover:bg-slate-50/60">
                <TableCell className={`${opsCell} font-semibold`}>جمع</TableCell>
                <TableCell className={opsNumericCell} />
                <TableCell className={`${opsNumericCell} font-semibold`}>
                  {percentText(view.totalPercent)}
                </TableCell>
                {compared && <TableCell className={opsNumericCell} />}
                {compared && <TableCell className={opsCell} />}
              </TableRow>
            </TableBody>
          </Table>
        </>
      )}
    </SectionCard>
  );
}
