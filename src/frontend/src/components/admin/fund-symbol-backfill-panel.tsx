import { useState } from "react";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  fundPortfolioAdminApi,
  type FundSymbolBackfillReport,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { persianCount } from "@/lib/format/fund-portfolio";
import {
  BACKFILL_REASON_LABELS,
  BACKFILL_RULE_LABELS,
  backfillCsv,
  ruleCountRows,
} from "@/lib/fund-portfolio/symbol-backfill";
import { FundSymbolManualChoices } from "./fund-symbol-manual-choices";

// Change 179 «unresolved-backfill» — «تطبیق اقلام بی‌نماد»: a dry run first, then the real run after an on-page confirmation.

const PAGE = 200;

export function FundSymbolBackfillPanel({ onApplied }: { onApplied: () => void }) {
  const [report, setReport] = useState<FundSymbolBackfillReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showAll, setShowAll] = useState(false);
  /** Matched names the admin unticked; apply leaves them out. */
  const [excluded, setExcluded] = useState<Set<string>>(new Set());

  const run = async (apply: boolean) => {
    setBusy(true);
    setError(null);
    setConfirming(false);
    try {
      const next = await fundPortfolioAdminApi.symbolBackfill(apply, apply ? [...excluded] : []);
      setReport(next);
      setShowAll(false);
      if (!apply) setExcluded(new Set());
      if (apply) onApplied();
    } catch (caught) {
      setError(
        caught instanceof FinancialCopilotApiError && caught.code === "BACKFILL_RUNNING"
          ? "اجرای دیگری در جریان است؛ کمی بعد دوباره امتحان کنید."
          : caught instanceof Error
            ? caught.message
            : "اجرای تطبیق انجام نشد.",
      );
    } finally {
      setBusy(false);
    }
  };

  const download = () => {
    if (!report) return;
    const blob = new Blob([backfillCsv(report)], { type: "text/csv;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `fund-symbol-backfill-${report.applied ? "applied" : "dry-run"}-${report.ranAtUtc.slice(0, 10)}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  const rows = report
    ? [
        ...report.matched.map((item) => ({
          key: `m:${item.name}`,
          name: item.name,
          matched: true,
          rule: BACKFILL_RULE_LABELS[item.rule] ?? item.rule,
          symbol: item.symbol,
          lines: item.lines,
          note: "",
        })),
        ...report.needsReview.map((item) => ({
          key: `r:${item.name}`,
          name: item.name,
          matched: false,
          rule: BACKFILL_RULE_LABELS["needs-review"],
          symbol: "",
          lines: item.lines,
          note: [BACKFILL_REASON_LABELS[item.reason] ?? item.reason, item.candidates.join("، ")]
            .filter(Boolean)
            .join(" · "),
        })),
      ]
    : [];
  const visible = showAll ? rows : rows.slice(0, PAGE);
  const toApply = report?.matched.filter((item) => !excluded.has(item.name)) ?? [];
  const totalLines = toApply.reduce((sum, item) => sum + item.lines, 0);
  const toggle = (name: string) =>
    setExcluded((current) => {
      const next = new Set(current);
      if (next.has(name)) next.delete(name);
      else next.add(name);
      return next;
    });

  return (
    <section
      dir="rtl"
      className="space-y-3 rounded-xl border border-border bg-surface/60 p-4"
      aria-label="تطبیق اقلام بی‌نماد"
    >
      <div>
        <h2 className="text-base font-semibold">تطبیق اقلام بی‌نماد</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          ردیف‌های گزارش‌های ثبت‌شده که هنوز نماد ندارند با همان قواعد ایمپورت دوباره تطبیق داده
          می‌شوند؛ فقط وقتی دقیقاً یک نامزد باشد. «اجرای آزمایشی» چیزی را تغییر نمی‌دهد. «نماد بورسی
          ندارد» و نمادهای ثبت‌شده دست نمی‌خورند.
        </p>
      </div>

      <div className="flex flex-wrap gap-2 text-sm">
        <button
          type="button"
          disabled={busy}
          onClick={() => void run(false)}
          className="rounded-lg border border-border px-4 py-2 font-medium disabled:opacity-50"
        >
          اجرای آزمایشی
        </button>
        {report && (
          <button
            type="button"
            disabled={busy}
            onClick={download}
            className="rounded-lg border border-border px-4 py-2 font-medium disabled:opacity-50"
          >
            دانلود CSV
          </button>
        )}
        {report && !report.applied && toApply.length > 0 && !confirming && (
          <button
            type="button"
            disabled={busy}
            onClick={() => setConfirming(true)}
            className="rounded-lg bg-primary px-4 py-2 font-medium text-primary-foreground disabled:opacity-50"
          >
            اعمال تطبیق‌ها
          </button>
        )}
      </div>

      {confirming && report && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            {persianCount(toApply.length)} نام در {persianCount(totalLines)} ردیف گزارش نماد
            می‌گیرند و نگاشتشان ذخیره می‌شود
            {excluded.size > 0 && `؛ ${persianCount(excluded.size)} نامِ تیک‌خورده اعمال نمی‌شود`}.
            ادامه می‌دهید؟
          </p>
          <div className="flex gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => void run(true)}
              className="rounded-lg bg-primary px-3 py-1.5 font-medium text-primary-foreground disabled:opacity-50"
            >
              بله، اعمال شود
            </button>
            <button
              type="button"
              disabled={busy}
              onClick={() => setConfirming(false)}
              className="rounded-lg border border-border px-3 py-1.5 disabled:opacity-50"
            >
              انصراف
            </button>
          </div>
        </div>
      )}

      {busy && <p className="text-xs text-muted-foreground">در حال اجرا…</p>}
      {error && (
        <p
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2 text-xs text-destructive"
        >
          {error}
        </p>
      )}

      {report && (
        <div className="space-y-2" data-testid="symbol-backfill-report">
          <p className="text-xs">
            {report.applied ? "اعمال شد" : "نتیجهٔ اجرای آزمایشی"}:{" "}
            {ruleCountRows(report)
              .map((row) => `${row.label} ${persianCount(row.count)}`)
              .join(" · ")}
            {report.skippedNoListedSymbol > 0 &&
              ` · «نماد بورسی ندارد» ${persianCount(report.skippedNoListedSymbol)}`}
            {report.excluded &&
              report.excluded.length > 0 &&
              ` · اعمال‌نشده به انتخاب شما ${persianCount(report.excluded.length)}`}
          </p>
          {rows.length > 0 && (
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className="w-full text-xs">
                <thead className="bg-muted/40 text-muted-foreground">
                  <tr>
                    {!report.applied && (
                      <th className="px-2 py-1.5 text-right font-normal">اعمال نشود</th>
                    )}
                    <th className="px-2 py-1.5 text-right font-normal">نام</th>
                    <th className="px-2 py-1.5 text-right font-normal">قاعده</th>
                    <th className="px-2 py-1.5 text-right font-normal">نماد</th>
                    <th className="px-2 py-1.5 text-right font-normal">ردیف</th>
                    <th className="px-2 py-1.5 text-right font-normal">نامزدها / دلیل</th>
                  </tr>
                </thead>
                <tbody>
                  {visible.map((row) => (
                    <tr
                      key={row.key}
                      className={`border-t border-border align-top ${excluded.has(row.name) && row.matched ? "opacity-50" : ""}`}
                    >
                      {!report.applied && (
                        <td className="px-2 py-1.5">
                          {row.matched && (
                            <input
                              type="checkbox"
                              aria-label={`اعمال نشود: ${row.name}`}
                              checked={excluded.has(row.name)}
                              disabled={busy}
                              onChange={() => toggle(row.name)}
                            />
                          )}
                        </td>
                      )}
                      <td className="px-2 py-1.5">{row.name}</td>
                      <td className="px-2 py-1.5 text-muted-foreground">{row.rule}</td>
                      <td className="px-2 py-1.5">{row.symbol}</td>
                      <td className="px-2 py-1.5">{persianCount(row.lines)}</td>
                      <td className="px-2 py-1.5 text-muted-foreground">{row.note}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {!showAll && rows.length > PAGE && (
            <button
              type="button"
              onClick={() => setShowAll(true)}
              className="text-xs text-primary underline"
            >
              نمایش همهٔ {persianCount(rows.length)} مورد
            </button>
          )}
          {report.needsReview.length > 0 && (
            <FundSymbolManualChoices
              key={report.ranAtUtc}
              items={report.needsReview}
              onSaved={onApplied}
            />
          )}
        </div>
      )}
    </section>
  );
}
