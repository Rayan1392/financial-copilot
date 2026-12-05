import { useState } from "react";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  fundPortfolioAdminApi,
  type FundBackfillReview,
  type FundSymbolChoicesResult,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { persianCount } from "@/lib/format/fund-portfolio";
import {
  BACKFILL_REASON_LABELS,
  CHOICE_REJECTION_LABELS,
  MAX_CHOICES,
  choicesPayload,
  markNoListedSymbol,
  type ManualChoice,
} from "@/lib/fund-portfolio/symbol-backfill";
import { FundInstrumentPicker } from "./fund-instrument-picker";

// Change 179 «manual-choices»: the admin picks the symbol of each «نیاز به بررسی» name, or «نماد بورسی ندارد».

const PAGE = 50;

export function FundSymbolManualChoices({
  items,
  onSaved,
}: {
  items: FundBackfillReview[];
  onSaved: () => void;
}) {
  const [choices, setChoices] = useState<Map<string, ManualChoice>>(new Map());
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [shown, setShown] = useState(PAGE);
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<FundSymbolChoicesResult | null>(null);
  /** Names saved in this session; they leave the list until the next dry run. */
  const [done, setDone] = useState<Set<string>>(new Set());

  const setChoice = (name: string, choice: ManualChoice | null) =>
    setChoices((current) => {
      const next = new Map(current);
      if (choice) next.set(name, choice);
      else next.delete(name);
      return next;
    });
  const toggleSelected = (name: string) =>
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(name)) next.delete(name);
      else next.add(name);
      return next;
    });
  const open = items.filter((item) => !done.has(item.name));
  const visible = open.slice(0, shown);
  const allVisibleSelected = visible.length > 0 && visible.every((item) => selected.has(item.name));
  const picked = [...choices.values()];
  const symbols = picked.filter((choice) => choice.kind === "instrument").length;
  const none = picked.length - symbols;

  const save = async () => {
    setBusy(true);
    setError(null);
    setConfirming(false);
    try {
      const saved = await fundPortfolioAdminApi.symbolChoices(choicesPayload(choices));
      setResult(saved);
      setDone(
        (current) =>
          new Set([...current, ...saved.applied.map((item) => item.name), ...saved.noListedSymbol]),
      );
      setChoices(new Map());
      setSelected(new Set());
      onSaved();
    } catch (caught) {
      setError(
        caught instanceof FinancialCopilotApiError && caught.code === "BACKFILL_RUNNING"
          ? "اجرای دیگری در جریان است؛ کمی بعد دوباره امتحان کنید."
          : caught instanceof Error
            ? caught.message
            : "ثبت انتخاب‌ها انجام نشد.",
      );
    } finally {
      setBusy(false);
    }
  };

  return (
    <div
      className="space-y-2 rounded-lg border border-border p-3"
      data-testid="symbol-manual-choices"
    >
      <div>
        <h3 className="text-sm font-semibold">انتخاب دستی</h3>
        <p className="mt-1 text-xs text-muted-foreground">
          برای هر مورد یکی از نامزدها را بزنید، نماد را جست‌وجو کنید یا «نماد بورسی ندارد» را بزنید.
          نماد انتخاب‌شده روی همهٔ ماه‌های آن نام نوشته و نگاشتش ذخیره می‌شود. نام‌هایی که قبلاً
          نماد گرفته‌اند دست نمی‌خورند.
        </p>
      </div>

      <div className="flex flex-wrap items-center gap-2 text-xs">
        <button
          type="button"
          disabled={busy || selected.size === 0}
          onClick={() => {
            setChoices((current) => markNoListedSymbol(current, selected));
            setSelected(new Set());
          }}
          className="rounded-lg border border-border px-3 py-1.5 disabled:opacity-50"
        >
          «نماد بورسی ندارد» برای {persianCount(selected.size)} انتخاب‌شده
        </button>
        {picked.length > 0 && !confirming && (
          <button
            type="button"
            disabled={busy || picked.length > MAX_CHOICES}
            onClick={() => setConfirming(true)}
            className="rounded-lg bg-primary px-3 py-1.5 font-medium text-primary-foreground disabled:opacity-50"
          >
            ثبت انتخاب‌ها ({persianCount(picked.length)})
          </button>
        )}
        {picked.length > 0 && (
          <button
            type="button"
            disabled={busy}
            onClick={() => setChoices(new Map())}
            className="text-muted-foreground underline"
          >
            پاک کردن انتخاب‌ها
          </button>
        )}
      </div>

      {confirming && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            {persianCount(symbols)} نام نماد می‌گیرند و روی همهٔ ماه‌هایشان نوشته می‌شود؛{" "}
            {persianCount(none)} نام «نماد بورسی ندارد» ثبت می‌شوند. ادامه می‌دهید؟
          </p>
          <div className="flex gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => void save()}
              className="rounded-lg bg-primary px-3 py-1.5 font-medium text-primary-foreground disabled:opacity-50"
            >
              بله، ثبت شود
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

      {busy && <p className="text-xs text-muted-foreground">در حال ثبت…</p>}
      {error && (
        <p
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2 text-xs text-destructive"
        >
          {error}
        </p>
      )}
      {result && (
        <div className="space-y-1 text-xs" role="status">
          <p>
            ثبت شد: {persianCount(result.applied.length)} نماد در{" "}
            {persianCount(result.applied.reduce((sum, item) => sum + item.lines, 0))} ردیف ·{" "}
            {persianCount(result.noListedSymbol.length)} «نماد بورسی ندارد»
            {result.rejected.length > 0 && ` · ${persianCount(result.rejected.length)} رد شد`}
          </p>
          {result.rejected.length > 0 && (
            <ul className="list-inside list-disc text-muted-foreground">
              {result.rejected.map((item) => (
                <li key={item.name}>
                  {item.name}: {CHOICE_REJECTION_LABELS[item.reason] ?? item.reason}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}

      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full text-xs">
          <thead className="bg-muted/40 text-muted-foreground">
            <tr>
              <th className="px-2 py-1.5 text-right font-normal">
                <input
                  type="checkbox"
                  aria-label="انتخاب همهٔ موارد نمایش‌داده‌شده"
                  checked={allVisibleSelected}
                  disabled={busy}
                  onChange={() =>
                    setSelected((current) => {
                      const next = new Set(current);
                      for (const item of visible) {
                        if (allVisibleSelected) next.delete(item.name);
                        else next.add(item.name);
                      }
                      return next;
                    })
                  }
                />
              </th>
              <th className="px-2 py-1.5 text-right font-normal">نام</th>
              <th className="px-2 py-1.5 text-right font-normal">ردیف</th>
              <th className="px-2 py-1.5 text-right font-normal">دلیل</th>
              <th className="px-2 py-1.5 text-right font-normal">انتخاب</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((item) => {
              const choice = choices.get(item.name);
              return (
                <tr key={item.name} className="border-t border-border align-top">
                  <td className="px-2 py-1.5">
                    <input
                      type="checkbox"
                      aria-label={`انتخاب ${item.name}`}
                      checked={selected.has(item.name)}
                      disabled={busy}
                      onChange={() => toggleSelected(item.name)}
                    />
                  </td>
                  <td className="px-2 py-1.5">{item.name}</td>
                  <td className="px-2 py-1.5">{persianCount(item.lines)}</td>
                  <td className="px-2 py-1.5 text-muted-foreground">
                    {BACKFILL_REASON_LABELS[item.reason] ?? item.reason}
                  </td>
                  <td className="space-y-1 px-2 py-1.5">
                    {choice?.kind === "none" ? (
                      <span className="inline-flex items-center gap-2 rounded-lg border border-border bg-muted/40 px-2 py-1">
                        نماد بورسی ندارد
                        <button
                          type="button"
                          aria-label={`حذف انتخاب ${item.name}`}
                          onClick={() => setChoice(item.name, null)}
                          className="text-muted-foreground hover:text-foreground"
                        >
                          ×
                        </button>
                      </span>
                    ) : (
                      <>
                        {!choice && (item.candidateInstruments ?? []).length > 0 && (
                          <div className="flex flex-wrap gap-1">
                            {(item.candidateInstruments ?? []).map((candidate) => (
                              <button
                                key={candidate.tradingInstrumentId}
                                type="button"
                                disabled={busy}
                                title={`${candidate.name} · ${candidate.isin}`}
                                onClick={() =>
                                  setChoice(item.name, {
                                    kind: "instrument",
                                    instrument: candidate,
                                  })
                                }
                                className="rounded-lg border border-border px-2 py-0.5 hover:bg-muted"
                              >
                                <strong>{candidate.symbol}</strong>{" "}
                                <span className="text-muted-foreground">{candidate.isin}</span>
                              </button>
                            ))}
                          </div>
                        )}
                        <div className="flex flex-wrap items-center gap-2">
                          <FundInstrumentPicker
                            kind="security"
                            value={choice?.kind === "instrument" ? choice.instrument : null}
                            onChange={(value) =>
                              setChoice(
                                item.name,
                                value ? { kind: "instrument", instrument: value } : null,
                              )
                            }
                          />
                          {!choice && (
                            <button
                              type="button"
                              disabled={busy}
                              onClick={() => setChoice(item.name, { kind: "none" })}
                              className="text-muted-foreground underline"
                            >
                              نماد بورسی ندارد
                            </button>
                          )}
                        </div>
                      </>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {shown < open.length && (
        <button
          type="button"
          onClick={() => setShown((value) => value + PAGE)}
          className="text-xs text-primary underline"
        >
          نمایش {persianCount(Math.min(PAGE, open.length - shown))} مورد دیگر (از{" "}
          {persianCount(open.length)})
        </button>
      )}
    </div>
  );
}
