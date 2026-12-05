import { Link } from "@tanstack/react-router";
import { useCallback, useEffect, useRef, useState } from "react";
import type { FundAdminSummary } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  fundPortfolioCodalApi,
  isActiveRun,
  SCHEDULE_REQUESTER,
  type CodalFetchItem,
  type CodalFetchRunView,
  type CodalSchedule,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { OUTCOME_LABELS, OUTCOME_TONE } from "@/lib/fund-portfolio/codal-outcomes";
import { toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";
import { compareFundsBySymbol, fundOptionLabel, isUnlisted } from "@/lib/fund-portfolio/fund-label";

// Change 179 «codal-fetch» — /admin/fund-portfolio: «دریافت از کدال», the run's progress and one row per workbook.

export const CODAL_POLL_MS = 3000;

const STATUS_LABELS: Record<CodalFetchRunView["run"]["status"], string> = {
  Queued: "در صف",
  Running: "در حال دریافت…",
  Succeeded: "تمام شد",
  PartialSuccess: "تمام شد با خطا",
  Failed: "متوقف شد",
  Abandoned: "نیمه‌کاره ماند",
};

export function CodalFetchPanel({
  funds,
  onImported,
  onProgress,
}: {
  funds: FundAdminSummary[];
  /** Called once a run ends with at least one stored report, so the funds table can reload. */
  onImported?: () => void;
  /** Change «funds-table-redesign»: every run view the panel loads or polls (null before the first one). */
  onProgress?: (view: CodalFetchRunView | null) => void;
}) {
  const [view, setView] = useState<CodalFetchRunView | null>(null);
  const [monthsBack, setMonthsBack] = useState(1);
  const [fundId, setFundId] = useState<string>("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [schedule, setSchedule] = useState<CodalSchedule | null>(null);

  const load = useCallback(async () => {
    try {
      setView((await fundPortfolioCodalApi.latest()) ?? null);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "وضعیت دریافت از کدال بارگذاری نشد.");
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    let cancelled = false;
    fundPortfolioCodalApi
      .schedule()
      .then((next) => !cancelled && setSchedule(next))
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, []);

  const onProgressRef = useRef(onProgress);
  onProgressRef.current = onProgress;
  useEffect(() => {
    onProgressRef.current?.(view);
  }, [view]);

  const active = isActiveRun(view?.run);
  const onImportedRef = useRef(onImported);
  onImportedRef.current = onImported;
  useEffect(() => {
    if (!active || !view) return;
    const runId = view.run.id;
    const timer = window.setInterval(() => {
      fundPortfolioCodalApi
        .run(runId)
        .then((next) => {
          setView(next);
          // The run just ended here: reload the funds table when it stored a report.
          if (
            !isActiveRun(next.run) &&
            next.items.some((item) => item.outcome === "Imported" || item.outcome === "Replaced")
          )
            onImportedRef.current?.();
        })
        .catch(() => undefined);
    }, CODAL_POLL_MS);
    return () => window.clearInterval(timer);
  }, [active, view?.run.id]); // eslint-disable-line react-hooks/exhaustive-deps

  const start = async () => {
    setBusy(true);
    setError(null);
    try {
      const run = await fundPortfolioCodalApi.start({ fundId: fundId || null, monthsBack });
      setView({ run, items: run.id === view?.run.id ? view.items : [] });
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "شروع دریافت از کدال انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  const counts = summarize(view?.items ?? []);

  return (
    <section
      className="space-y-3 rounded-xl border border-border bg-surface/60 p-4 text-xs"
      aria-label="دریافت از کدال"
    >
      <div className="flex flex-wrap items-end gap-3">
        <div>
          <h2 className="text-sm font-semibold">دریافت از کدال</h2>
          <p className="mt-1 text-muted-foreground">
            فهرست گزارش‌های «صورت وضعیت پورتفوی» خود کدال را از جدیدترین می‌خواند. گزارشی که صندوق و
            دوره‌اش قبلاً ثبت شده اصلاً از کدال گرفته نمی‌شود؛ اصلاحیه یک بار گرفته و جایگزین
            می‌شود؛ صندوقی که در ساپیو نیست خودکار ثبت می‌شود.
          </p>
          {schedule && <p className="mt-1 text-muted-foreground">{scheduleLabel(schedule)}</p>}
        </div>
        <label className="flex flex-col gap-1">
          <span className="text-muted-foreground">بازه</span>
          <select
            aria-label="بازهٔ دریافت"
            value={monthsBack}
            onChange={(event) => setMonthsBack(Number(event.target.value))}
            className="rounded-lg border border-border bg-background px-2 py-1"
          >
            {[1, 2, 3, 6, 12].map((months) => (
              <option key={months} value={months}>
                {months === 1 ? "ماه آخر" : `${toPersianNumerals(String(months))} ماه اخیر`}
              </option>
            ))}
          </select>
        </label>
        <label className="flex flex-col gap-1">
          <span className="text-muted-foreground">صندوق</span>
          <select
            aria-label="صندوق‌های دریافت"
            value={fundId}
            onChange={(event) => setFundId(event.target.value)}
            className="rounded-lg border border-border bg-background px-2 py-1"
          >
            <option value="">همهٔ صندوق‌ها</option>
            {[...funds]
              .sort((a, b) => compareFundsBySymbol(a.fund, b.fund))
              .map((item) => (
                <option key={item.fund.fundId} value={item.fund.fundId}>
                  {isUnlisted(item.fund) ? fundOptionLabel(item.fund) : item.fund.symbol}
                </option>
              ))}
          </select>
        </label>
        <button
          type="button"
          disabled={busy || active}
          onClick={() => void start()}
          className="rounded-lg bg-primary px-4 py-2 font-medium text-primary-foreground disabled:opacity-50"
        >
          دریافت از کدال
        </button>
      </div>

      {error && (
        <p
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2 text-destructive"
        >
          {error}
        </p>
      )}

      {view && (
        <div className="space-y-2" data-testid="codal-fetch-run">
          <p role="status" className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <strong>{STATUS_LABELS[view.run.status]}</strong>
            {view.run.requestedBy === SCHEDULE_REQUESTER && (
              <span className="rounded-md bg-muted px-1.5 py-0.5">خودکار</span>
            )}
            <span className="text-muted-foreground">
              {(view.run.pagesRead ?? 0) > 0 && (
                <>{persianCount(view.run.pagesRead ?? 0)} صفحهٔ فهرست · </>
              )}
              {persianCount(view.run.lettersSeen)} اطلاعیه ·{" "}
              {persianCount(view.run.attachmentsSeen)} فایل
            </span>
            {counts.skipped > 0 && (
              <span className="text-muted-foreground">
                {persianCount(counts.skipped)} از قبل دریافت شده
              </span>
            )}
            {counts.stored > 0 && <span>{persianCount(counts.stored)} ثبت</span>}
            {counts.attention > 0 && (
              <span className="text-gold">{persianCount(counts.attention)} نیازمند بررسی</span>
            )}
          </p>
          {view.run.failureMessage && (
            <p className="rounded-lg border border-gold/40 bg-gold/10 px-3 py-2">
              {view.run.failureMessage}
            </p>
          )}
          {counts.shown.length > 0 && <ResultsTable items={counts.shown} />}
        </div>
      )}
    </section>
  );
}

function scheduleLabel(schedule: CodalSchedule) {
  if (!schedule.enabled) return "اجرای خودکار: خاموش";
  const n = (value: number) => toPersianNumerals(String(value));
  return `اجرای خودکار: هر روز از ${n(schedule.firstDay)} تا ${n(schedule.lastDay)} ماه، از ساعت ${n(schedule.hourTehran)}`;
}

/**
 * Change «codal-fetch-skip-stored»: letters skipped because their fund and period were already stored are counted, not
 * listed one by one (a run over all funds may skip hundreds).
 */
function summarize(items: CodalFetchItem[]) {
  return {
    skipped: items.filter((item) => item.outcome === "AlreadyStored").length,
    shown: items.filter((item) => item.outcome !== "AlreadyStored"),
    stored: items.filter((item) => item.outcome === "Imported" || item.outcome === "Replaced")
      .length,
    attention: items.filter(
      (item) => OUTCOME_TONE[item.outcome] !== "ok" && OUTCOME_TONE[item.outcome] !== "muted",
    ).length,
  };
}

function ResultsTable({ items }: { items: CodalFetchItem[] }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full">
        <thead className="text-muted-foreground">
          <tr>
            <th className="px-2 py-1.5 text-right font-normal">صندوق</th>
            <th className="px-2 py-1.5 text-right font-normal">نماد کدال</th>
            <th className="px-2 py-1.5 text-right font-normal">ماه</th>
            <th className="px-2 py-1.5 text-right font-normal">نتیجه</th>
            <th className="px-2 py-1.5 text-right font-normal">بی‌نماد</th>
            <th className="px-2 py-1.5 text-right font-normal">پیوست</th>
          </tr>
        </thead>
        <tbody>
          {items.map((item) => (
            <tr key={item.id} className="border-t border-border align-top">
              <td className="px-2 py-1.5">
                {item.fundId ? (
                  <Link
                    to="/admin/fund-portfolio/$fundId"
                    params={{ fundId: item.fundId }}
                    className="text-primary hover:underline"
                  >
                    {item.fundSymbol ?? "—"}
                  </Link>
                ) : (
                  (item.fundSymbol ?? "—")
                )}
              </td>
              <td className="px-2 py-1.5">{item.codalSymbol}</td>
              <td className="px-2 py-1.5">
                {jalaliMonthLabel(item.periodEndJalali)}
                {item.isCorrection && <span className="text-muted-foreground"> (اصلاحیه)</span>}
              </td>
              <td className="px-2 py-1.5">
                <span
                  className={cn(
                    OUTCOME_TONE[item.outcome] === "ok" && "text-emerald",
                    OUTCOME_TONE[item.outcome] === "muted" && "text-muted-foreground",
                    OUTCOME_TONE[item.outcome] === "warning" && "text-gold",
                    OUTCOME_TONE[item.outcome] === "error" && "text-destructive",
                  )}
                >
                  {OUTCOME_LABELS[item.outcome]}
                </span>
                {item.message && (
                  <span className="block text-[11px] text-muted-foreground">{item.message}</span>
                )}
              </td>
              <td className="px-2 py-1.5">
                {item.unresolvedCount ? persianCount(item.unresolvedCount) : "—"}
              </td>
              <td className="max-w-[18rem] px-2 py-1.5">
                {item.letterUrl ? (
                  <a
                    href={item.letterUrl}
                    target="_blank"
                    rel="noreferrer noopener"
                    className="text-primary hover:underline"
                  >
                    {item.attachmentDescription}
                  </a>
                ) : (
                  item.attachmentDescription
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
