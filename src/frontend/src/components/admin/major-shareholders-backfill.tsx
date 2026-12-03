import { useState } from "react";
import { CircleStop, History, Play } from "lucide-react";
import {
  type ShareholderBackfill,
  type ShareholderInstrument,
  type ShareholderStatus,
  resumeShareholderBackfill,
  startShareholderBackfill,
  stopShareholderBackfill,
} from "@/integrations/financial-copilot/shareholders-admin-client";
import { formatDisclosurePublicationDate } from "@/lib/format/disclosure";
import { faNumber } from "./data-ops-labels";
import {
  BACKFILL_DEPTHS,
  backfillDepthLabel,
  backfillEstimate,
  backfillEstimateText,
  describeBackfillError,
  isBackfillActive,
} from "./major-shareholders-format";
import { ActionButton, ErrorText, Notice, RunStatusBadge, SectionCard } from "./data-ops-ui";

// Change 181 «history-backfill» — the lists of earlier days: depth, estimate, start, progress, stop and continue.

const fieldClass =
  "h-9 rounded-lg border border-slate-200 bg-white px-3 text-sm text-slate-900 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20";

type Busy = "all" | "one" | "stop" | "resume" | null;

function progressText(backfill: ShareholderBackfill) {
  const { run } = backfill;
  const done =
    run.planned > 0
      ? `${faNumber(run.processed)} از ${faNumber(run.planned)} نماد`
      : "هنوز شروع نشده";
  return `${done} · ${faNumber(backfill.snapshotsStored)} فهرست ذخیره شد · ${faNumber(run.failed)} خطا`;
}

/** A queued run that has already read something is waiting for the daily work or for the worker to come back. */
function activeLabel(backfill: ShareholderBackfill) {
  if (backfill.run.status === "Running") return "در حال دریافت فهرست‌های گذشته";
  return backfill.run.processed > 0
    ? "مکث برای اجرای روزانه؛ از همان‌جا ادامه می‌دهد"
    : "دریافت فهرست‌های گذشته در صف است";
}

function endedReason(backfill: ShareholderBackfill) {
  const error = backfill.run.lastError;
  if (!error) return null;
  return error.startsWith("Stopped by ") ? "با دستور مدیر متوقف شد." : error;
}

export function ShareholderBackfillSection({
  status,
  selected,
  onChanged,
}: {
  status: ShareholderStatus;
  /** The symbol chosen in «یک نماد», for a backfill of that symbol alone. */
  selected: ShareholderInstrument | null;
  onChanged: () => Promise<void>;
}) {
  const [days, setDays] = useState<number>(BACKFILL_DEPTHS[0]);
  const [busy, setBusy] = useState<Busy>(null);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const backfill = status.backfill;
  const active = isBackfillActive(backfill);
  const depths = BACKFILL_DEPTHS.filter((depth) => depth <= status.backfillMaxDays);
  const estimateAll = backfillEstimateText(
    backfillEstimate(days, status.ordinaryShares, status.delayBetweenRequestsMilliseconds),
  );
  const estimateOne = backfillEstimateText(
    backfillEstimate(days, 1, status.delayBetweenRequestsMilliseconds),
  );
  const canStart = status.enabled && !active && busy === null;

  async function act(
    key: Exclude<Busy, null>,
    action: "start" | "stop" | "resume",
    work: () => Promise<string>,
  ) {
    setBusy(key);
    setError(null);
    setMessage(null);
    try {
      setMessage(await work());
    } catch (e) {
      setError(describeBackfillError(e, action));
    } finally {
      setBusy(null);
      await onChanged();
    }
  }

  const start = (instrument: ShareholderInstrument | null) =>
    act(instrument ? "one" : "all", "start", async () => {
      const result = await startShareholderBackfill(days, instrument?.instrumentCode);
      // The route answers with the active backfill when one exists; that one has started or is for another scope.
      const other =
        result.run.status !== "Queued" ||
        result.run.processed > 0 ||
        (result.run.instrumentCode ?? null) !== (instrument?.instrumentCode ?? null);
      if (other)
        return "یک دریافت فهرست‌های گذشته از قبل فعال است؛ وضعیت آن در همین بخش دیده می‌شود.";
      return instrument
        ? `دریافت فهرست‌های گذشتهٔ ${instrument.symbol} در صف قرار گرفت.`
        : "دریافت فهرست‌های گذشتهٔ همهٔ نمادها در صف پردازش پس‌زمینه قرار گرفت.";
    });

  const stop = (runId: string) =>
    act("stop", "stop", async () => {
      await stopShareholderBackfill(runId);
      return "دریافت متوقف شد؛ آنچه ذخیره شده می‌ماند و با «ادامه» از همان‌جا پی گرفته می‌شود.";
    });

  const resume = (runId: string) =>
    act("resume", "resume", async () => {
      await resumeShareholderBackfill(runId);
      return "دریافت دوباره در صف قرار گرفت و از همان‌جا ادامه می‌دهد.";
    });

  const resumable =
    backfill && (backfill.run.status === "Aborted" || backfill.run.status === "Abandoned");

  return (
    <SectionCard
      title="دریافت فهرست‌های گذشته"
      description="فهرست‌های روزهای قبل از TSETMC خوانده و پیش از قدیمی‌ترین فهرست هر نماد ذخیره می‌شود. اجراهای روزانه مقدم‌اند و این کار برای آن‌ها مکث می‌کند."
    >
      <div className="space-y-3" data-testid="shareholder-backfill">
        {error && <Notice tone="error">{error}</Notice>}
        {message && <Notice tone="success">{message}</Notice>}

        {backfill && active && (
          <Notice
            tone="running"
            action={
              <ActionButton
                icon={CircleStop}
                tone="danger"
                busy={busy === "stop"}
                disabled={busy !== null}
                confirm={{
                  title: "دریافت فهرست‌های گذشته متوقف شود؟",
                  description:
                    "آنچه تا اینجا ذخیره شده می‌ماند. بعداً با «ادامه» از همان نماد پی گرفته می‌شود.",
                  confirmLabel: "بله، متوقف کن",
                }}
                onRun={() => void stop(backfill.run.id)}
              >
                توقف
              </ActionButton>
            }
          >
            <span className="font-semibold">{activeLabel(backfill)}</span>{" "}
            <RunStatusBadge status={backfill.run.status} />
            <span className="mt-1 block text-xs tabular-nums">{progressText(backfill)}</span>
            <span className="mt-0.5 block text-xs">
              از {formatDisclosurePublicationDate(backfill.from)}
              {backfill.run.instrumentCode ? " · یک نماد" : " · همهٔ نمادها"} · وضعیت هر ۵ ثانیه
              به‌روز می‌شود.
            </span>
          </Notice>
        )}

        {backfill && !active && (
          <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 px-4 py-3 text-sm">
            <p className="flex flex-wrap items-center gap-2 text-xs font-bold text-slate-700">
              <History aria-hidden="true" className="size-4 text-slate-400" />
              آخرین دریافت فهرست‌های گذشته
              <RunStatusBadge status={backfill.run.status} />
            </p>
            <p className="mt-1.5 text-xs tabular-nums text-slate-600">
              از {formatDisclosurePublicationDate(backfill.from)}
              {backfill.run.instrumentCode ? " · یک نماد" : " · همهٔ نمادها"} ·{" "}
              {progressText(backfill)}
            </p>
            {endedReason(backfill) && (
              <div className="mt-2">
                <ErrorText>{endedReason(backfill)}</ErrorText>
              </div>
            )}
            {resumable && (
              <div className="mt-3">
                <ActionButton
                  icon={Play}
                  busy={busy === "resume"}
                  disabled={!status.enabled || busy !== null}
                  onRun={() => void resume(backfill.run.id)}
                >
                  ادامه
                </ActionButton>
              </div>
            )}
          </div>
        )}

        <div className="rounded-xl border border-slate-200/80 p-4">
          <label className="flex flex-wrap items-center gap-3 text-xs font-bold text-slate-700">
            چند روز به عقب
            <select
              value={days}
              onChange={(event) => setDays(Number(event.target.value))}
              disabled={active}
              className={fieldClass}
            >
              {depths.map((depth) => (
                <option key={depth} value={depth}>
                  {backfillDepthLabel(depth)}
                </option>
              ))}
            </select>
          </label>
          <p className="mt-2 text-[11px] leading-5 text-slate-500 tabular-nums">
            همهٔ نمادها ({faNumber(status.ordinaryShares)} سهم): {estimateAll}. نمادهایی که
            تاریخچه‌شان کامل است درخواستی مصرف نمی‌کنند. بهتر است عصر شروع شود.
          </p>
          <div className="mt-3 flex flex-wrap items-center gap-2">
            <ActionButton
              icon={History}
              busy={busy === "all"}
              disabled={!canStart}
              confirm={{
                title: "دریافت فهرست‌های گذشتهٔ همهٔ نمادها؟",
                description: `${backfillDepthLabel(days)} به عقب برای ${faNumber(status.ordinaryShares)} سهم: ${estimateAll}. در پس‌زمینه اجرا می‌شود، برای اجراهای روزانه مکث می‌کند و هر زمان می‌توان آن را متوقف کرد.`,
                confirmLabel: "بله، شروع کن",
              }}
              onRun={() => void start(null)}
            >
              شروع دریافت برای همه نمادها
            </ActionButton>
            <ActionButton
              icon={History}
              busy={busy === "one"}
              disabled={!canStart || selected === null}
              onRun={() => selected && void start(selected)}
            >
              {selected ? `دریافت گذشتهٔ ${selected.symbol}` : "دریافت گذشتهٔ این نماد"}
            </ActionButton>
          </div>
          <p className="mt-2 text-[11px] leading-5 text-slate-500 tabular-nums">
            {selected
              ? `فقط ${selected.symbol}: ${estimateOne}.`
              : "برای یک نماد، آن را در «دریافت دستی ← یک نماد» انتخاب کنید."}
          </p>
        </div>
      </div>
    </SectionCard>
  );
}
