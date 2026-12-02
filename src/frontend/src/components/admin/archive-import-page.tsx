import { useCallback, useEffect, useState } from "react";
import {
  Archive,
  CheckCheck,
  Download,
  FlaskConical,
  History,
  Lock,
  RefreshCw,
  RotateCcw,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type AdminArchiveFreezeStateResponse,
  type AdminArchiveImportRunResponse,
  type AdminArchiveImportValidationResponse,
  getArchiveFreezeState,
  getArchiveRuns,
  getArchiveCoverage,
  runArchiveDryRun,
  runArchiveImport,
  runArchiveReImport,
  runArchiveValidate,
  runArchiveFreeze,
} from "@/integrations/financial-copilot/data-admin-client";
import {
  archiveActionLabel,
  archiveDatasetLabel,
  faNumber,
  opsElapsed,
  runStatusLabel,
} from "./data-ops-labels";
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
} from "./data-ops-ui";

// Change 055 data-operations-redesign: the one-time Noavaran archive import, in Persian, with the four steps in
// order and confirmation dialogs for Import, Freeze and Re-import. Calls are unchanged.

type ActionKey = "dry-run" | "import" | "validate" | "freeze" | "re-import";
type ActionState = "idle" | "busy" | "done" | "error";

function Step({ number, children }: { number: number; children: React.ReactNode }) {
  return (
    <li className="flex items-center gap-2">
      <span
        aria-hidden="true"
        className="flex size-6 shrink-0 items-center justify-center rounded-full bg-slate-100 text-xs font-bold text-slate-600"
      >
        {faNumber(number)}
      </span>
      {children}
    </li>
  );
}

export function ArchiveImportPage() {
  const [freezeState, setFreezeState] = useState<AdminArchiveFreezeStateResponse | null>(null);
  const [runs, setRuns] = useState<AdminArchiveImportRunResponse[]>([]);
  const [coverage, setCoverage] = useState<AdminArchiveImportValidationResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionState, setActionState] = useState<ActionState>("idle");
  const [busyKey, setBusyKey] = useState<ActionKey | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [lastResult, setLastResult] = useState<AdminArchiveImportRunResponse | null>(null);
  const [selected, setSelected] = useState<AdminArchiveImportRunResponse | null>(null);

  const reload = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [freeze, runsData, cov] = await Promise.all([
        getArchiveFreezeState(),
        getArchiveRuns(20),
        getArchiveCoverage(),
      ]);
      setFreezeState(freeze);
      setRuns(runsData);
      setCoverage(cov);
    } catch (e) {
      setError(e instanceof Error ? e.message : "وضعیت آرشیو خوانده نشد.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    reload();
  }, [reload]);

  const doAction = async (key: ActionKey, fn: () => Promise<AdminArchiveImportRunResponse>) => {
    setActionState("busy");
    setBusyKey(key);
    setActionError(null);
    try {
      const result = await fn();
      setLastResult(result);
      setActionState("done");
      await reload();
    } catch (e) {
      setActionError(e instanceof Error ? e.message : "عملیات ناموفق بود.");
      setActionState("error");
    } finally {
      setBusyKey(null);
    }
  };

  const busy = actionState === "busy";

  if (loading) return <LoadingBlocks />;

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Archive}
        title="ورود آرشیو نواوران"
        description="آرشیو ثابت نواوران امین (پایگاه SQL کدال). این ورود یک‌باره است، نه همگام‌سازی دوره‌ای."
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

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <StatTile
          label="وضعیت آرشیو"
          tone={freezeState?.isFrozen ? "info" : "neutral"}
          value={freezeState?.isFrozen ? "قفل شده" : "باز"}
          hint={
            freezeState?.isFrozen && freezeState.frozenAt ? (
              <DateTimeText value={freezeState.frozenAt} />
            ) : undefined
          }
        />
        <StatTile label="نمادها" value={faNumber(coverage?.symbolCount)} />
        <StatTile label="صورت‌های مالی" value={faNumber(coverage?.statementCount)} />
        <StatTile
          label="نمادهای جاافتاده"
          tone={coverage && coverage.missingSymbols.length > 0 ? "warning" : "neutral"}
          value={faNumber(coverage?.missingSymbols.length)}
        />
        <StatTile
          label="مشکل‌های اعتبارسنجی"
          tone={coverage && coverage.issues.length > 0 ? "danger" : "neutral"}
          value={faNumber(coverage?.issues.length)}
        />
      </div>

      {freezeState?.isFrozen ? (
        <Notice tone="info">
          آرشیو قفل است{freezeState.reason ? ` — ${freezeState.reason}` : ""}. ورود معمولی رد
          می‌شود؛ فقط «ورود دوباره» آن را از نو می‌سازد.
        </Notice>
      ) : (
        <Notice tone="warning">آرشیو هنوز قفل نشده است؛ ورود مجاز است.</Notice>
      )}

      <SectionCard
        title="مراحل ورود"
        description="به همین ترتیب اجرا کنید. «ورود دوباره» همهٔ دادهٔ آرشیو را پاک می‌کند و از ابتدا وارد می‌کند."
      >
        <ol className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-center">
          <Step number={1}>
            <ActionButton
              icon={FlaskConical}
              busy={busyKey === "dry-run"}
              disabled={busy}
              onRun={() => doAction("dry-run", () => runArchiveDryRun())}
            >
              اجرای آزمایشی
            </ActionButton>
          </Step>
          <Step number={2}>
            <ActionButton
              icon={Download}
              variant="default"
              busy={busyKey === "import"}
              disabled={busy}
              confirm={{
                title: "ورود کامل آرشیو شروع شود؟",
                description:
                  "همهٔ داده‌های آرشیو وارد می‌شوند. این کار ممکن است چند دقیقه طول بکشد.",
                confirmLabel: "بله، شروع کن",
              }}
              onRun={() => doAction("import", () => runArchiveImport())}
            >
              ورود
            </ActionButton>
          </Step>
          <Step number={3}>
            <ActionButton
              icon={CheckCheck}
              busy={busyKey === "validate"}
              disabled={busy}
              onRun={() => doAction("validate", () => runArchiveValidate())}
            >
              اعتبارسنجی
            </ActionButton>
          </Step>
          <Step number={4}>
            <ActionButton
              icon={Lock}
              busy={busyKey === "freeze"}
              disabled={busy}
              confirm={{
                title: "آرشیو قفل شود؟",
                description: "آرشیو فقط‌خواندنی می‌شود و ورود معمولی دیگر انجام نمی‌شود.",
                confirmLabel: "بله، قفل کن",
              }}
              onRun={() => doAction("freeze", () => runArchiveFreeze())}
            >
              قفل کردن
            </ActionButton>
          </Step>
          <li className="sm:ms-auto">
            <ActionButton
              icon={RotateCcw}
              tone="danger"
              busy={busyKey === "re-import"}
              disabled={busy}
              confirm={{
                title: "ورود دوباره انجام شود؟",
                description:
                  "همهٔ دادهٔ آرشیو پاک می‌شود و از ابتدا وارد می‌شود. این کار برگشت‌پذیر نیست.",
                confirmLabel: "بله، از نو وارد کن",
              }}
              onRun={() => doAction("re-import", () => runArchiveReImport())}
            >
              ورود دوباره
            </ActionButton>
          </li>
        </ol>

        <div className="mt-4 space-y-3 empty:hidden">
          {actionState === "error" && actionError && <Notice tone="error">{actionError}</Notice>}
          {actionState === "done" && lastResult && (
            <Notice tone="success">
              {archiveActionLabel(lastResult.action)} ثبت شد — اجرای{" "}
              <span dir="ltr" className="font-mono text-xs">
                {lastResult.runId.slice(0, 8)}
              </span>
              ، وضعیت: {runStatusLabel(lastResult.status).label}
            </Notice>
          )}
        </div>
      </SectionCard>

      {coverage && coverage.issues.length > 0 && (
        <SectionCard
          title="مشکل‌های اعتبارسنجی"
          description={`${faNumber(coverage.issues.length)} مورد`}
        >
          <ul className="space-y-1.5">
            {coverage.issues.slice(0, 5).map((issue, i) => (
              <li
                key={i}
                dir="auto"
                className="rounded-lg bg-rose-50 px-3 py-2 text-xs leading-5 text-rose-800"
              >
                {issue}
              </li>
            ))}
          </ul>
          {coverage.issues.length > 5 && (
            <p className="mt-2 text-xs text-slate-500">
              و {faNumber(coverage.issues.length - 5)} مورد دیگر
            </p>
          )}
        </SectionCard>
      )}

      <SectionCard title="تاریخچهٔ اجراها" description="۲۰ اجرای آخر" flush>
        {runs.length === 0 ? (
          <EmptyState icon={History} title="هنوز اجرایی برای آرشیو ثبت نشده است." />
        ) : (
          <Table>
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                <OpsHead>عمل</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead>شروع</OpsHead>
                <OpsHead>مدت</OpsHead>
                <OpsHead numeric>نمادها</OpsHead>
                <OpsHead numeric>صورت‌ها</OpsHead>
                <OpsHead>دلیل</OpsHead>
                <OpsHead>
                  <span className="sr-only">جزئیات</span>
                </OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {runs.map((run) => (
                <TableRow key={run.runId}>
                  <TableCell className={`${opsCell} font-medium text-slate-900`} title={run.action}>
                    {archiveActionLabel(run.action)}
                  </TableCell>
                  <TableCell className={opsCell}>
                    <RunStatusBadge status={run.status} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={run.startedAt} />
                  </TableCell>
                  <TableCell className={`${opsCell} whitespace-nowrap`}>
                    {opsElapsed(run.startedAt, run.completedAt)}
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.symbolsProcessed)}</TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(run.statementsProcessed)}
                  </TableCell>
                  <TableCell
                    className={`${opsCell} max-w-56 truncate text-slate-500`}
                    title={run.reason ?? undefined}
                  >
                    {run.reason ?? "—"}
                  </TableCell>
                  <TableCell className={`${opsCell} text-end`}>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`جزئیات اجرای ${archiveActionLabel(run.action)}`}
                      className={`h-8 rounded-lg px-2.5 text-xs ${run.errorMessage ? "text-rose-700 hover:bg-rose-50 hover:text-rose-800" : "text-slate-600"}`}
                      onClick={() => setSelected(run)}
                    >
                      {run.errorMessage ? "خطا" : "جزئیات"}
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <DetailSheet
        open={selected !== null}
        onOpenChange={(open) => !open && setSelected(null)}
        title={selected ? `اجرای ${archiveActionLabel(selected.action)}` : "جزئیات اجرا"}
        description={selected ? `شناسهٔ اجرا: ${selected.runId}` : undefined}
      >
        {selected && (
          <>
            <DetailList
              rows={[
                ["وضعیت", <RunStatusBadge key="s" status={selected.status} />],
                ["شروع", <DateTimeText key="b" value={selected.startedAt} />],
                ["پایان", <DateTimeText key="e" value={selected.completedAt} />],
                [
                  "مجموعه‌داده‌ها",
                  selected.datasets.length
                    ? selected.datasets.map(archiveDatasetLabel).join("، ")
                    : "—",
                ],
                ["نمادهای پردازش‌شده", faNumber(selected.symbolsProcessed)],
                ["صورت‌های پردازش‌شده", faNumber(selected.statementsProcessed)],
                ["دلیل", selected.reason ?? "—"],
              ]}
            />
            <div>
              <p className="mb-2 text-xs font-bold text-slate-700">متن خطا</p>
              {selected.errorMessage ? (
                <ErrorText>{selected.errorMessage}</ErrorText>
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
