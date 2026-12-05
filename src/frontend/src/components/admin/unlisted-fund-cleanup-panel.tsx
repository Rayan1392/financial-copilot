import { useState } from "react";
import {
  fundPortfolioAdminApi,
  type UnlistedFundCleanupReport,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { persianCount } from "@/lib/format/fund-portfolio";

// Change 179 «unlisted-funds» (OQ-373 a) — «صندوق‌های بدون نماد معاملاتی»: funds an older Codal run registered with the
// Codal symbol as their exchange symbol and no market instrument. A dry run first; apply after an on-page confirmation.

export function UnlistedFundCleanupPanel({ onApplied }: { onApplied: () => void }) {
  const [report, setReport] = useState<UnlistedFundCleanupReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async (apply: boolean) => {
    setBusy(true);
    setError(null);
    setConfirming(false);
    try {
      const next = await fundPortfolioAdminApi.unlistedFundCleanup(apply);
      setReport(next);
      if (apply) onApplied();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "بررسی صندوق‌های بدون نماد انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <section
      aria-label="صندوق‌های بدون نماد معاملاتی"
      className="space-y-3 rounded-xl border border-border bg-surface/60 p-4"
    >
      <div>
        <h2 className="text-base font-semibold">صندوق‌های بدون نماد معاملاتی</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          صندوق‌هایی که «دریافت از کدال» پیش‌تر با نماد کدال به‌جای نماد بورسی ثبت کرده است. با
          اعمال، نماد کدال به ستون «نماد کدال» منتقل می‌شود و صندوق «بدون نماد» می‌شود. اجرای دوباره
          تغییری نمی‌دهد.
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
        {report && !report.applied && report.items.length > 0 && !confirming && (
          <button
            type="button"
            disabled={busy}
            onClick={() => setConfirming(true)}
            className="rounded-lg bg-primary px-4 py-2 font-medium text-primary-foreground disabled:opacity-50"
          >
            اعمال
          </button>
        )}
      </div>

      {confirming && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            نماد {persianCount(report?.items.length ?? 0)} صندوق به «نماد کدال» منتقل می‌شود. ادامه
            می‌دهید؟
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
        <div className="space-y-2" data-testid="unlisted-fund-cleanup-result">
          <p className="text-xs">
            {report.applied
              ? `${persianCount(report.changed)} صندوق تغییر کرد.`
              : report.items.length === 0
                ? "صندوقی نیست که نماد کدال در نماد بورسی‌اش ثبت شده باشد."
                : `${persianCount(report.items.length)} صندوق تغییر می‌کند (هنوز چیزی نوشته نشده).`}
          </p>
          {report.items.length > 0 && (
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className="w-full text-xs">
                <thead className="bg-muted/40 text-muted-foreground">
                  <tr>
                    <th className="px-3 py-2 text-right font-normal">صندوق</th>
                    <th className="px-3 py-2 text-right font-normal">نماد فعلی</th>
                    <th className="px-3 py-2 text-right font-normal">نماد کدال بعد از اعمال</th>
                    <th className="px-3 py-2 text-right font-normal">نام دیگر افزوده</th>
                    <th className="px-3 py-2 text-right font-normal">در کاتالوگ</th>
                  </tr>
                </thead>
                <tbody>
                  {report.items.map((item) => (
                    <tr key={item.fundId} className="border-t border-border/70">
                      <td className="px-3 py-2">{item.fundName}</td>
                      <td className="px-3 py-2">{item.currentSymbol}</td>
                      <td className="px-3 py-2">{item.codalSymbolAfter}</td>
                      <td className="px-3 py-2">{item.aliasAdded ?? "—"}</td>
                      <td className="px-3 py-2">
                        {item.catalogHasFundUnit
                          ? "واحد صندوق با این نماد هست؛ در صفحهٔ صندوق وصل کنید"
                          : "—"}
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
