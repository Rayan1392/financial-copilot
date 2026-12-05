import { useState } from "react";
import {
  fundPortfolioAdminApi,
  type FundRebuildResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { fundAmountText, jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { REPROCESS_REASON_LABELS, rebuildCsv } from "@/lib/fund-portfolio/stored-reprocess";

// BUG-110 — «بازخوانی کامل از فایل ذخیره‌شده»: re-reads every stored report with today's reader; a report that
// reads differently (pages of a multi-sheet table, a commodity sheet, deposits) is written again as a new revision.
// A dry run first, then the real run after an on-page confirmation.

export function FundStoredRebuildPanel({ onApplied }: { onApplied: () => void }) {
  const [result, setResult] = useState<FundRebuildResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async (apply: boolean) => {
    setBusy(true);
    setError(null);
    setConfirming(false);
    try {
      setResult(await fundPortfolioAdminApi.rebuild(apply));
      if (apply) onApplied();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "بازخوانی انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  const download = () => {
    if (!result) return;
    const blob = new Blob([rebuildCsv(result)], { type: "text/csv;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `fund-report-rebuild-${result.mode}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  const applied = result?.mode === "apply";

  return (
    <section
      dir="rtl"
      className="space-y-3 rounded-xl border border-border bg-surface/60 p-4"
      aria-label="بازخوانی کامل از فایل ذخیره‌شده"
    >
      <div>
        <h2 className="text-base font-semibold">بازخوانی کامل از فایل ذخیره‌شده</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          فایل اصلی هر گزارش فعال با خوانندهٔ فعلی دوباره خوانده می‌شود. گزارشی که ردیف‌هایش امروز
          فرق می‌کند (مثلاً صفحه‌های ادامهٔ جدول سهام، شیت گواهی سپرده کالایی یا سپرده‌ها) به‌صورت
          نسخهٔ تازهٔ همان ماه دوباره ثبت می‌شود و نسخهٔ قبلی کنار می‌رود. نگاشت‌های نماد حفظ
          می‌شوند. «اجرای آزمایشی» چیزی را تغییر نمی‌دهد و اجرای دوباره تغییری ندارد.
        </p>
      </div>

      <div className="flex flex-wrap gap-2 text-sm">
        <button
          type="button"
          disabled={busy}
          onClick={() => void run(false)}
          className="rounded-lg border border-border px-4 py-2 font-medium disabled:opacity-50"
        >
          اجرای آزمایشی بازخوانی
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
        {result && !applied && result.reportsChanged > 0 && !confirming && (
          <button
            type="button"
            disabled={busy}
            onClick={() => setConfirming(true)}
            className="rounded-lg bg-primary px-4 py-2 font-medium text-primary-foreground disabled:opacity-50"
          >
            اعمال بازخوانی
          </button>
        )}
      </div>

      {confirming && result && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            {persianCount(result.reportsChanged)} گزارش به‌صورت نسخهٔ تازه دوباره ثبت می‌شود.
            گزارش‌های «نیاز به بررسی» دست نمی‌خورند. ادامه می‌دهید؟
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
        <div className="space-y-2" data-testid="stored-rebuild-result">
          <p className="text-xs">
            {applied ? "اعمال شد" : "نتیجهٔ اجرای آزمایشی"}: {persianCount(result.reports)} گزارش
            بررسی شد · {persianCount(result.reportsChanged)} گزارش{" "}
            {applied ? "دوباره ثبت شد" : "دوباره ثبت می‌شود"} · نیاز به بررسی{" "}
            {persianCount(result.needsReview.length)}
          </p>
          {(result.items.length > 0 || result.needsReview.length > 0) && (
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className="w-full text-xs">
                <thead className="bg-muted/40 text-muted-foreground">
                  <tr>
                    <th className="px-2 py-1.5 text-right font-normal">صندوق</th>
                    <th className="px-2 py-1.5 text-right font-normal">ماه</th>
                    <th className="px-2 py-1.5 text-right font-normal">ردیف‌ها</th>
                    <th className="px-2 py-1.5 text-right font-normal">ارزش پایان دوره</th>
                    <th className="px-2 py-1.5 text-right font-normal">شیت‌های اضافه / دلیل</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr key={item.reportId} className="border-t border-border align-top">
                      <td className="px-2 py-1.5">{item.fundName}</td>
                      <td className="px-2 py-1.5">
                        {item.month ? jalaliMonthLabel(item.month) : "—"}
                      </td>
                      <td className="px-2 py-1.5 tabular-nums font-fanum">
                        {persianCount(item.linesBefore)} ← {persianCount(item.linesAfter)}
                      </td>
                      <td className="px-2 py-1.5 tabular-nums font-fanum">
                        {fundAmountText(item.valueBefore)} ← {fundAmountText(item.valueAfter)}
                      </td>
                      <td className="px-2 py-1.5 text-muted-foreground">
                        {item.sheetsAdded.length > 0 ? item.sheetsAdded.join("، ") : "—"}
                      </td>
                    </tr>
                  ))}
                  {result.needsReview.map((item, index) => (
                    <tr key={`r:${index}`} className="border-t border-border align-top">
                      <td className="px-2 py-1.5">{item.fundName}</td>
                      <td className="px-2 py-1.5">
                        {item.month ? jalaliMonthLabel(item.month) : "—"}
                      </td>
                      <td className="px-2 py-1.5">—</td>
                      <td className="px-2 py-1.5">—</td>
                      <td className="px-2 py-1.5 text-amber-600">
                        {REPROCESS_REASON_LABELS[item.reason] ?? item.reason}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
