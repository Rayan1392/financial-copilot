import { useState } from "react";
import {
  fundPortfolioAdminApi,
  type FundReprocessResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { toPersianNumerals } from "@/lib/format/persian";
import {
  REPROCESS_FIELD_LABELS,
  REPROCESS_REASON_LABELS,
  reprocessCsv,
  reprocessValue,
} from "@/lib/fund-portfolio/stored-reprocess";

// Change portfolio-accuracy (BUG-107) — «بازپردازش گزارش‌های ذخیره‌شده»: a dry run first, then the real run after an
// on-page confirmation. Raw names, quantities and amounts are never changed; only derived fields are.

const PAGE = 200;

export function FundStoredReprocessPanel({ onApplied }: { onApplied: () => void }) {
  const [result, setResult] = useState<FundReprocessResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showAll, setShowAll] = useState(false);

  const run = async (apply: boolean) => {
    setBusy(true);
    setError(null);
    setConfirming(false);
    try {
      const next = await fundPortfolioAdminApi.reprocess(apply);
      setResult(next);
      setShowAll(false);
      if (apply) onApplied();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "بازپردازش انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  const download = () => {
    if (!result) return;
    const blob = new Blob([reprocessCsv(result)], { type: "text/csv;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `fund-report-reprocess-${result.mode}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  const rows = result
    ? [
        ...result.changes.map((change, index) => ({
          key: `c:${index}`,
          fund: change.fundName,
          month: change.month,
          where: `${change.sheet} · ردیف ${toPersianNumerals(change.row)}`,
          name: change.name,
          what: REPROCESS_FIELD_LABELS[change.field] ?? change.field,
          detail: `${reprocessValue(change.field, change.before)} ← ${reprocessValue(change.field, change.after)}`,
          review: false,
        })),
        ...result.needsReview.map((item, index) => ({
          key: `r:${index}`,
          fund: item.fundName,
          month: item.month,
          where: item.sheet
            ? `${item.sheet}${item.row !== null ? ` · ردیف ${toPersianNumerals(item.row)}` : ""}`
            : "—",
          name: item.name,
          what: "نیاز به بررسی",
          detail: REPROCESS_REASON_LABELS[item.reason] ?? item.reason,
          review: true,
        })),
      ]
    : [];
  const visible = showAll ? rows : rows.slice(0, PAGE);
  const applied = result?.mode === "apply";

  return (
    <section
      dir="rtl"
      className="space-y-3 rounded-xl border border-border bg-surface/60 p-4"
      aria-label="بازپردازش گزارش‌های ذخیره‌شده"
    >
      <div>
        <h2 className="text-base font-semibold">بازپردازش گزارش‌های ذخیره‌شده</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          فایل اصلی هر گزارش ثبت‌شده با قواعد فعلی دوباره خوانده می‌شود تا ستون افزایش سرمایه، تفکیک
          سهم از حق تقدم و نماد قدیمی حذف‌شده درست شوند. نام، تعداد و مبلغ خام دست نمی‌خورند و
          نگاشت‌های ذخیره‌شده عوض نمی‌شوند. «اجرای آزمایشی» چیزی را تغییر نمی‌دهد و اجرای دوباره
          تغییری ندارد.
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
        {result && (
          <button
            type="button"
            disabled={busy}
            onClick={download}
            className="rounded-lg border border-border px-4 py-2 font-medium disabled:opacity-50"
          >
            دانلود CSV
          </button>
        )}
        {result && !applied && result.rowsChanged > 0 && !confirming && (
          <button
            type="button"
            disabled={busy}
            onClick={() => setConfirming(true)}
            className="rounded-lg bg-primary px-4 py-2 font-medium text-primary-foreground disabled:opacity-50"
          >
            اعمال بازپردازش
          </button>
        )}
      </div>

      {confirming && result && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            {persianCount(result.rowsChanged)} ردیف در {persianCount(result.reportsChanged)} گزارش
            اصلاح می‌شود و برای هر گزارش یک رکورد ممیزی ثبت می‌شود. ردیف‌های «نیاز به بررسی» دست
            نمی‌خورند. ادامه می‌دهید؟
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

      {result && (
        <div className="space-y-2" data-testid="stored-reprocess-result">
          <p className="text-xs">
            {applied ? "اعمال شد" : "نتیجهٔ اجرای آزمایشی"}: {persianCount(result.reports)} گزارش
            بررسی شد · {persianCount(result.reportsChanged)} گزارش و{" "}
            {persianCount(result.rowsChanged)} ردیف تغییر {applied ? "کرد" : "می‌کند"} · نیاز به
            بررسی {persianCount(result.needsReview.length)}
          </p>
          {rows.length > 0 && (
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className="w-full text-xs">
                <thead className="bg-muted/40 text-muted-foreground">
                  <tr>
                    <th className="px-2 py-1.5 text-right font-normal">صندوق</th>
                    <th className="px-2 py-1.5 text-right font-normal">ماه</th>
                    <th className="px-2 py-1.5 text-right font-normal">محل</th>
                    <th className="px-2 py-1.5 text-right font-normal">نام</th>
                    <th className="px-2 py-1.5 text-right font-normal">فیلد</th>
                    <th className="px-2 py-1.5 text-right font-normal">قبل ← بعد / دلیل</th>
                  </tr>
                </thead>
                <tbody>
                  {visible.map((row) => (
                    <tr key={row.key} className="border-t border-border align-top">
                      <td className="px-2 py-1.5">{row.fund}</td>
                      <td className="px-2 py-1.5">
                        {row.month ? jalaliMonthLabel(row.month) : "—"}
                      </td>
                      <td className="px-2 py-1.5 text-muted-foreground">{row.where}</td>
                      <td className="px-2 py-1.5">{row.name}</td>
                      <td className={row.review ? "px-2 py-1.5 text-amber-600" : "px-2 py-1.5"}>
                        {row.what}
                      </td>
                      <td className="px-2 py-1.5 text-muted-foreground">{row.detail}</td>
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
        </div>
      )}
    </section>
  );
}
