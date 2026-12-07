import { Link } from "@tanstack/react-router";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  isActiveRun,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { isStored } from "@/lib/fund-portfolio/funds-table";
import {
  fundPortfolioAdminApi,
  type FundAdminSummary,
  type FundImportCheck,
  type FundImportConfirmResult,
  type FundImportPreview,
  type FundImportUnresolvedLine,
  type FundInstrumentRef,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  fileSize,
  fundAmountText,
  jalaliMonthLabel,
  persianCount,
  weightPercent,
} from "@/lib/format/fund-portfolio";
import { toPersianNumerals } from "@/lib/format/persian";
import {
  clearChoiceDraft,
  loadChoiceDraft,
  saveChoiceDraft,
} from "@/lib/fund-portfolio/choice-draft";
import {
  buildMappings,
  guessMainName,
  restoreChoices,
  type LineChoice,
} from "@/lib/fund-portfolio/import-choices";
import { cn } from "@/lib/utils";
import { CodalFetchPanel } from "./codal-fetch-panel";
import { FundsTable } from "./fund-portfolio-funds-table";
import { FundInstrumentPicker } from "./fund-instrument-picker";
import { FundSymbolBackfillPanel } from "./fund-symbol-backfill-panel";
import { FundStoredRebuildPanel } from "./fund-stored-rebuild-panel";
import { FundStoredReprocessPanel } from "./fund-stored-reprocess-panel";
import { UnlistedFundCleanupPanel } from "./unlisted-fund-cleanup-panel";
import { FundCategoriesPanel } from "./fund-categories-panel";
import {
  compareFundsBySymbol,
  fundOptionLabel,
  fundShortName,
} from "@/lib/fund-portfolio/fund-label";

// Feature 179 — /admin/fund-portfolio: import a monthly disclosure workbook (preview → confirm) and list the funds.

type FundChoice =
  | { mode: "unset" }
  | { mode: "existing"; fundId: string }
  | {
      mode: "new";
      instrument: FundInstrumentRef | null;
      aliases: string;
      /** Change unlisted-funds: «این صندوق نماد بورسی ندارد»; then name and Codal symbol replace the symbol search. */
      unlisted: boolean;
      name: string;
      codalSymbol: string;
    };

function newFundChoice(preview: FundImportPreview | null): FundChoice {
  return {
    mode: "new",
    instrument: null,
    aliases: "",
    unlisted: false,
    name: preview?.fundNameInReport ?? "",
    codalSymbol: "",
  };
}

function splitAliases(value: string): string[] {
  return value
    .split(/[،,]/u)
    .map((alias) => alias.trim())
    .filter(Boolean);
}

const KIND_LABELS: Record<string, string> = {
  OrdinaryEquity: "سهم",
  PreemptiveRight: "حق تقدم",
  InvestmentFundUnit: "واحد صندوق",
  Option: "اختیار معامله",
  FixedIncomeSecurity: "درآمد ثابت",
  CommodityCertificate: "گواهی کالایی",
  Unresolved: "نامشخص",
};

const CHANGE_LABELS: Record<string, string> = {
  NewEntry: "ورود",
  FullExit: "خروج",
  Increase: "افزایش",
  Decrease: "کاهش",
  Unchanged: "بدون تغییر",
  NotHeld: "—",
};

/** Confirm refused because the preview expired (410) or no longer exists (404): a new preview of the file helps. */
function isPreviewGone(caught: unknown): boolean {
  return (
    caught instanceof FinancialCopilotApiError &&
    (caught.code === "PREVIEW_EXPIRED" || caught.code === "PREVIEW_NOT_FOUND")
  );
}

export function FundPortfolioAdminPage() {
  const [funds, setFunds] = useState<FundAdminSummary[]>([]);
  const [fundsError, setFundsError] = useState<string | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [preview, setPreview] = useState<FundImportPreview | null>(null);
  const [fundChoice, setFundChoice] = useState<FundChoice | null>(null);
  const [choices, setChoices] = useState<Record<string, LineChoice>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [needsReplace, setNeedsReplace] = useState(false);
  const [result, setResult] = useState<FundImportConfirmResult | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  // Change fund-selection-by-symbol: the fund-dependent checks are reloaded for the chosen fund; only the newest answer counts.
  const [fundContextLoading, setFundContextLoading] = useState(false);
  // Change unlisted-funds: the registered fund a FUND_EXISTS refusal named, offered as the choice.
  const [existingFundId, setExistingFundId] = useState<string | null>(null);
  const fundContextRequest = useRef(0);

  const [fundsLoading, setFundsLoading] = useState(true);
  const loadFunds = useCallback(() => {
    fundPortfolioAdminApi
      .funds()
      .then((items) => {
        setFunds(items);
        setFundsError(null);
      })
      .catch((caught) =>
        setFundsError(caught instanceof Error ? caught.message : "فهرست صندوق‌ها بارگذاری نشد."),
      )
      .finally(() => setFundsLoading(false));
  }, []);

  useEffect(() => loadFunds(), [loadFunds]);

  // Change funds-table-redesign: the funds table follows the Codal run and reloads after each stored report.
  const [codalView, setCodalView] = useState<CodalFetchRunView | null>(null);
  const [liveRunId, setLiveRunId] = useState<string | null>(null);
  const codalSeen = useRef<{ runId: string; stored: number; active: boolean } | null>(null);
  const onCodalProgress = useCallback(
    (view: CodalFetchRunView | null) => {
      setCodalView(view);
      if (!view) return;
      const stored = view.items.filter(isStored).length;
      const active = isActiveRun(view.run);
      if (active) setLiveRunId(view.run.id);
      const previous = codalSeen.current;
      codalSeen.current = { runId: view.run.id, stored, active };
      if (!previous) return;
      const sameRun = previous.runId === view.run.id;
      if (stored > (sameRun ? previous.stored : 0) || (sameRun && previous.active && !active))
        loadFunds();
    },
    [loadFunds],
  );

  const reset = () => {
    setFile(null);
    setPreview(null);
    setFundChoice(null);
    setChoices({});
    setError(null);
    setNeedsReplace(false);
    setNotice(null);
    setExistingFundId(null);
  };

  // BUG-093: every change of the line choices is kept in this browser under the file's SHA-256.
  const fileSha256 = preview?.fileSha256 ?? null;
  useEffect(() => {
    if (fileSha256) saveChoiceDraft(fileSha256, choices);
  }, [fileSha256, choices]);

  const runPreview = async (selected: File) => {
    reset();
    setFile(selected);
    setResult(null);
    setBusy(true);
    try {
      const value = await fundPortfolioAdminApi.preview(selected);
      const restored = restoreChoices(value.unresolved, loadChoiceDraft(value.fileSha256));
      setPreview(value);
      setChoices(restored.choices);
      setNotice(
        restored.restored > 0
          ? `${persianCount(restored.restored)} انتخاب قبلی شما برای این فایل برگردانده شد.`
          : null,
      );
      setFundChoice(
        value.proposedFund
          ? { mode: "existing", fundId: value.proposedFund.fundId }
          : (value.fundCandidates?.length ?? 0) > 1
            ? { mode: "unset" }
            : newFundChoice(value),
      );
      setNeedsReplace(value.existingMonth !== null);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "خواندن فایل انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  /**
   * Change fund-selection-by-symbol: a fund chosen by hand wins. The «replace» offer and the previous-month check come
   * from the chosen fund, never from the fund the report name pointed to.
   */
  const chooseFund = async (next: FundChoice) => {
    const previous = fundChoice;
    setFundChoice(next);
    if (!preview || next.mode === "unset") {
      setNeedsReplace(false);
      return;
    }
    const nextFundId = next.mode === "existing" ? next.fundId : null;
    const previousFundId = previous?.mode === "existing" ? previous.fundId : null;
    if (previous && previous.mode !== "unset" && nextFundId === previousFundId) return;

    const request = ++fundContextRequest.current;
    setNeedsReplace(false);
    setFundContextLoading(true);
    try {
      const context = await fundPortfolioAdminApi.fundContext(preview.previewId, nextFundId);
      if (request !== fundContextRequest.current) return;
      setPreview((current) =>
        current && current.previewId === preview.previewId
          ? {
              ...current,
              existingMonth: context.existingMonth,
              previousMonthOnFile: context.previousMonthOnFile,
              checks: context.checks,
              issues: context.issues,
            }
          : current,
      );
      setNeedsReplace(context.existingMonth !== null);
    } catch (caught) {
      if (request !== fundContextRequest.current) return;
      // The confirm still checks the month for the chosen fund (MONTH_EXISTS), so a failed reload only loses the hints.
      setError(
        caught instanceof Error ? caught.message : "بررسی‌های صندوق انتخاب‌شده بارگذاری نشد.",
      );
    } finally {
      if (request === fundContextRequest.current) setFundContextLoading(false);
    }
  };

  const confirm = async (replaceExisting: boolean) => {
    if (!preview || !fundChoice) return;
    if (fundChoice.mode === "unset") {
      setError("صندوق را با نماد انتخاب کنید.");
      return;
    }
    if (fundChoice.mode === "new" && !fundChoice.unlisted && !fundChoice.instrument) {
      setError("نماد صندوق را انتخاب کنید یا «این صندوق نماد بورسی ندارد» را بزنید.");
      return;
    }
    if (fundChoice.mode === "new" && fundChoice.unlisted && !fundChoice.name.trim()) {
      setError("نام صندوق را وارد کنید.");
      return;
    }
    setExistingFundId(null);
    setBusy(true);
    setError(null);
    const send = (target: FundImportPreview, lineChoices: Record<string, LineChoice>) =>
      fundPortfolioAdminApi.confirm(target.previewId, {
        fundId: fundChoice.mode === "existing" ? fundChoice.fundId : null,
        newFund:
          fundChoice.mode === "new" && !fundChoice.unlisted && fundChoice.instrument
            ? {
                tradingInstrumentId: fundChoice.instrument.tradingInstrumentId,
                officialName: target.fundNameInReport,
                aliases: splitAliases(fundChoice.aliases),
              }
            : null,
        unlistedFund:
          fundChoice.mode === "new" && fundChoice.unlisted
            ? {
                fundName: fundChoice.name.trim() || null,
                codalSymbol: fundChoice.codalSymbol.trim() || null,
                officialName: null,
                aliases: splitAliases(fundChoice.aliases),
              }
            : null,
        mappings: buildMappings(target.unresolved, lineChoices),
        replaceExisting,
      });
    try {
      let value: FundImportConfirmResult;
      try {
        value = await send(preview, choices);
      } catch (caught) {
        // BUG-093: the preview has expired (30 minutes) or is gone. Preview the same file again, carry the choices
        // over by name and confirm once more; any other refusal is shown as before.
        if (!file || !isPreviewGone(caught)) throw caught;
        const fresh = await fundPortfolioAdminApi.preview(file);
        const carried = restoreChoices(fresh.unresolved, choices).choices;
        setPreview(fresh);
        setChoices(carried);
        value = await send(fresh, carried);
      }
      clearChoiceDraft(preview.fileSha256);
      setResult(value);
      reset();
      loadFunds();
    } catch (caught) {
      if (caught instanceof FinancialCopilotApiError && caught.code === "MONTH_EXISTS")
        setNeedsReplace(true);
      if (
        caught instanceof FinancialCopilotApiError &&
        caught.code === "FUND_EXISTS" &&
        typeof caught.extensions.existingFundId === "string"
      )
        setExistingFundId(caught.extensions.existingFundId);
      setError(caught instanceof Error ? caught.message : "ثبت گزارش انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  const step = result ? 3 : preview ? 2 : 1;

  return (
    <div dir="rtl" className="space-y-6">
      <div>
        <h1 className="text-xl font-bold">پرتفوی ماهانهٔ صندوق‌ها</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          فایل «گزارش افشای پرتفوی ماهانه» صندوق را بارگذاری کنید، پیش‌نمایش را بررسی کنید و گزارش
          را ثبت کنید. کاربران در چت با نام صندوق پرتفوی و تغییراتش را می‌بینند.
        </p>
      </div>

      <section
        className="space-y-4 rounded-xl border border-border bg-surface/60 p-4"
        aria-label="ایمپورت گزارش پرتفوی"
      >
        <Steps current={step} />
        {result && <ResultBanner result={result} />}

        <label
          className={cn(
            "flex cursor-pointer flex-col items-center justify-center gap-1 rounded-xl border border-dashed border-border px-4 py-6 text-center text-sm",
            busy && "pointer-events-none opacity-60",
          )}
          onDragOver={(event) => event.preventDefault()}
          onDrop={(event) => {
            event.preventDefault();
            const dropped = event.dataTransfer.files?.[0];
            if (dropped) void runPreview(dropped);
          }}
        >
          <span>
            {file
              ? `${file.name} · ${fileSize(file.size)}`
              : "فایل ‎.xlsx‎ یا ‎.xls‎ را اینجا رها کنید یا کلیک کنید"}
          </span>
          <span className="text-xs text-muted-foreground">
            حداکثر ۱۰ مگابایت؛ فقط مقادیر ذخیره‌شده خوانده می‌شود.
          </span>
          <input
            type="file"
            accept=".xlsx,.xls,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,application/vnd.ms-excel"
            className="sr-only"
            data-testid="fund-portfolio-file"
            onChange={(event) => {
              const selected = event.target.files?.[0];
              event.target.value = "";
              if (selected) void runPreview(selected);
            }}
          />
        </label>

        {busy && <p className="text-xs text-muted-foreground">در حال پردازش…</p>}
        {notice && (
          <p className="rounded-lg border border-border bg-surface px-3 py-2 text-xs text-muted-foreground">
            {notice}
          </p>
        )}
        {error && (
          <p
            role="alert"
            className="rounded-lg border border-destructive/30 bg-destructive/10 px-3 py-2 text-xs text-destructive"
          >
            {error}
            {existingFundId && preview && (
              <button
                type="button"
                onClick={() => {
                  const id = existingFundId;
                  setExistingFundId(null);
                  setError(null);
                  void chooseFund({ mode: "existing", fundId: id });
                }}
                className="ms-2 rounded-md border border-destructive/40 px-2 py-0.5 text-xs font-medium hover:bg-destructive/10"
              >
                انتخاب همین صندوق
              </button>
            )}
          </p>
        )}

        {preview && fundChoice && (
          <PreviewPanel
            preview={preview}
            funds={funds}
            fundChoice={fundChoice}
            onFundChoice={(next) => void chooseFund(next)}
            choices={choices}
            onChoice={(name, choice) => setChoices((current) => ({ ...current, [name]: choice }))}
            needsReplace={needsReplace}
            busy={busy || fundContextLoading}
            onConfirm={confirm}
            onCancel={reset}
          />
        )}
      </section>

      <CodalFetchPanel funds={funds} onProgress={onCodalProgress} />

      <FundSymbolBackfillPanel onApplied={loadFunds} />

      <FundStoredReprocessPanel onApplied={loadFunds} />
      <FundStoredRebuildPanel onApplied={loadFunds} />

      <UnlistedFundCleanupPanel onApplied={loadFunds} />

      <FundCategoriesPanel />

      <FundsTable
        funds={funds}
        error={fundsError}
        loading={fundsLoading}
        codalView={codalView}
        showCodal={!!codalView && (isActiveRun(codalView.run) || codalView.run.id === liveRunId)}
        onDismissCodal={() => setLiveRunId(null)}
      />
    </div>
  );
}

function Steps({ current }: { current: number }) {
  const steps = ["انتخاب فایل", "پیش‌نمایش و بررسی", "ثبت گزارش"];
  return (
    <ol className="flex flex-wrap items-center gap-3 text-xs" aria-label="مراحل">
      {steps.map((label, index) => {
        const number = index + 1;
        const done = number < current;
        return (
          <li
            key={label}
            className="flex items-center gap-2"
            aria-current={number === current ? "step" : undefined}
          >
            <span
              className={cn(
                "flex size-6 items-center justify-center rounded-full border text-[11px]",
                done
                  ? "border-emerald bg-emerald/15 text-emerald"
                  : number === current
                    ? "border-primary text-primary"
                    : "border-border text-muted-foreground",
              )}
            >
              {done ? "✓" : toPersianNumerals(number)}
            </span>
            <span className={number === current ? "font-medium" : "text-muted-foreground"}>
              {label}
            </span>
          </li>
        );
      })}
    </ol>
  );
}

function ResultBanner({ result }: { result: FundImportConfirmResult }) {
  const text =
    result.outcome === "AlreadyImported"
      ? "این فایل قبلاً ثبت شده بود؛ چیزی تغییر نکرد."
      : `${result.outcome === "Replaced" ? "گزارش جایگزین شد" : "گزارش ثبت شد"}: ${persianCount(result.lineCount)} ردیف، نسخهٔ ${toPersianNumerals(result.revision ?? 1)}${
          result.unresolvedCount > 0
            ? `، ${persianCount(result.unresolvedCount)} نام بدون نماد`
            : ""
        }.`;
  return (
    <p
      role="status"
      className="rounded-lg border border-emerald/30 bg-emerald/10 px-3 py-2 text-xs"
    >
      {text}{" "}
      {result.fundId && (
        <Link
          to="/admin/fund-portfolio/$fundId"
          params={{ fundId: result.fundId }}
          className="underline"
        >
          گزارش‌های صندوق
        </Link>
      )}
    </p>
  );
}

type PreviewPanelProps = {
  preview: FundImportPreview;
  funds: FundAdminSummary[];
  fundChoice: FundChoice;
  onFundChoice: (choice: FundChoice) => void;
  choices: Record<string, LineChoice>;
  onChoice: (name: string, choice: LineChoice) => void;
  needsReplace: boolean;
  busy: boolean;
  onConfirm: (replace: boolean) => void;
  onCancel: () => void;
};

function PreviewPanel({
  preview,
  funds,
  fundChoice,
  onFundChoice,
  choices,
  onChoice,
  needsReplace,
  busy,
  onConfirm,
  onCancel,
}: PreviewPanelProps) {
  const sections = preview.sections;
  const blocked = !preview.canConfirm || fundChoice.mode === "unset";
  return (
    <div className="space-y-4" data-testid="fund-portfolio-preview">
      <div className="grid gap-4 lg:grid-cols-2">
        <dl className="grid grid-cols-[8rem_1fr] gap-x-3 gap-y-2 rounded-lg border border-border p-3 text-xs">
          <dt className="text-muted-foreground">فایل</dt>
          <dd>
            {preview.originalFileName} · {fileSize(preview.sizeBytes)}
          </dd>
          <dt className="text-muted-foreground">نام در گزارش</dt>
          <dd>{preview.fundNameInReport ?? "پیدا نشد"}</dd>
          <dt className="text-muted-foreground">دوره</dt>
          <dd>
            منتهی به {toPersianNumerals(preview.periodEndJalali ?? "—")} (
            {jalaliMonthLabel(preview.periodEndJalali)})
          </dd>
          <dt className="text-muted-foreground">کل دارایی‌ها</dt>
          <dd>
            {fundAmountText(preview.totalAssets)}{" "}
            <span className="text-muted-foreground">
              (
              {preview.totalAssetsSource === "FormulaDenominator"
                ? "از مخرج فرمول وزن"
                : "از ارزش ÷ وزن"}
              )
            </span>
          </dd>
          <dt className="text-muted-foreground">صندوق</dt>
          <dd>
            <FundChooser
              preview={preview}
              funds={funds}
              choice={fundChoice}
              onChoice={onFundChoice}
            />
          </dd>
        </dl>

        <dl className="grid grid-cols-[10rem_1fr] gap-x-3 gap-y-2 rounded-lg border border-border p-3 text-xs">
          <dt className="text-muted-foreground">سهام و حق تقدم</dt>
          <dd>
            {persianCount(sections.equityRows)} ردیف ({persianCount(sections.heldAtMonthEnd)} در
            پایان دوره)
          </dd>
          <dt className="text-muted-foreground">اختیار معامله</dt>
          <dd>{sections.options ? `${persianCount(sections.options)} ردیف` : "ندارد"}</dd>
          <dt className="text-muted-foreground">گواهی کالایی</dt>
          <dd>
            {sections.commodityCertificates
              ? `${persianCount(sections.commodityCertificates)} ردیف`
              : "ندارد"}
          </dd>
          <dt className="text-muted-foreground">واحد صندوق‌ها</dt>
          <dd>{sections.fundUnits ? `${persianCount(sections.fundUnits)} ردیف` : "ندارد"}</dd>
          <dt className="text-muted-foreground">اوراق با درآمد ثابت</dt>
          <dd>{sections.fixedIncome ? `${persianCount(sections.fixedIncome)} ردیف` : "ندارد"}</dd>
          <dt className="text-muted-foreground">سپرده بانکی</dt>
          <dd>{sections.deposits ? `${persianCount(sections.deposits)} ردیف` : "ندارد"}</dd>
          <dt className="text-muted-foreground">تغییرات</dt>
          <dd>
            {persianCount(preview.changes.newEntries)} ورود ·{" "}
            {persianCount(preview.changes.fullExits)} خروج ·{" "}
            {persianCount(preview.changes.increases)} افزایش ·{" "}
            {persianCount(preview.changes.decreases)} کاهش
          </dd>
        </dl>
      </div>

      <div>
        <h3 className="mb-2 text-xs font-semibold">بررسی‌ها</h3>
        <ul className="space-y-1.5">
          {preview.checks.map((check) => (
            <CheckRow key={`${check.code}-${check.message}`} check={check} />
          ))}
        </ul>
      </div>

      {preview.alreadyImported && (
        <p className="rounded-lg border border-gold/40 bg-gold/10 px-3 py-2 text-xs">
          همین فایل قبلاً برای {jalaliMonthLabel(preview.alreadyImported.periodEndJalali)} ثبت شده
          است؛ ثبت دوباره لازم نیست.
        </p>
      )}

      {preview.unresolved.length > 0 && (
        <UnresolvedTable lines={preview.unresolved} choices={choices} onChoice={onChoice} />
      )}

      {needsReplace && !preview.alreadyImported && (
        <p className="rounded-lg border border-gold/40 bg-gold/10 px-3 py-2 text-xs">
          برای این صندوق گزارش {jalaliMonthLabel(preview.periodEndJalali)} ثبت شده است. «جایگزینی»
          نسخهٔ قبلی را کنار می‌گذارد ولی پاکش نمی‌کند.
        </p>
      )}

      <div className="flex flex-wrap items-center gap-2">
        {needsReplace && !preview.alreadyImported ? (
          <button
            type="button"
            disabled={busy || blocked}
            onClick={() => onConfirm(true)}
            className="rounded-lg bg-gold px-4 py-2 text-xs font-medium text-background disabled:opacity-50"
          >
            جایگزینی گزارش {jalaliMonthLabel(preview.periodEndJalali)}
          </button>
        ) : (
          <button
            type="button"
            disabled={busy || blocked}
            onClick={() => onConfirm(false)}
            className="rounded-lg bg-primary px-4 py-2 text-xs font-medium text-primary-foreground disabled:opacity-50"
          >
            ثبت گزارش {jalaliMonthLabel(preview.periodEndJalali)}
          </button>
        )}
        <button
          type="button"
          onClick={onCancel}
          className="rounded-lg border border-border px-4 py-2 text-xs"
        >
          انصراف
        </button>
        <span className="text-[11px] text-muted-foreground">پیش‌نمایش تا ۳۰ دقیقه معتبر است.</span>
      </div>
    </div>
  );
}

function FundChooser({
  preview,
  funds,
  choice,
  onChoice,
}: {
  preview: FundImportPreview;
  funds: FundAdminSummary[];
  choice: FundChoice;
  onChoice: (choice: FundChoice) => void;
}) {
  return (
    <div className="space-y-2">
      {(preview.fundCandidates?.length ?? 0) > 1 && (
        <p className="rounded-lg border border-gold/40 bg-gold/10 px-2 py-1 text-[11px]">
          نام این گزارش با چند صندوق یکی است (
          {preview.fundCandidates!.map((fund) => fundShortName(fund)).join("، ")}
          )؛ صندوق را با نماد انتخاب کنید.
        </p>
      )}
      <select
        aria-label="صندوق"
        value={choice.mode === "existing" ? choice.fundId : choice.mode}
        onChange={(event) =>
          onChoice(
            event.target.value === "new"
              ? newFundChoice(preview)
              : event.target.value === "unset"
                ? { mode: "unset" }
                : { mode: "existing", fundId: event.target.value },
          )
        }
        className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs"
      >
        {choice.mode === "unset" && <option value="unset">— صندوق را انتخاب کنید —</option>}
        {[...funds]
          .sort((a, b) => compareFundsBySymbol(a.fund, b.fund))
          .map((item) => (
            <option key={item.fund.fundId} value={item.fund.fundId}>
              {fundOptionLabel(item.fund)}
            </option>
          ))}
        <option value="new">صندوق جدید…</option>
      </select>
      {choice.mode === "existing" && preview.proposedFund?.fundId === choice.fundId && (
        <p className="text-[11px] text-muted-foreground">از روی نام گزارش پیدا شد.</p>
      )}
      {choice.mode === "existing" && preview.proposedFund?.fundId !== choice.fundId && (
        <p className="text-[11px] text-muted-foreground">
          انتخاب دستی: گزارش برای همین صندوق ثبت می‌شود.
        </p>
      )}
      {choice.mode === "new" && (
        <div className="space-y-2">
          <label className="flex items-center gap-2 text-xs">
            <input
              type="checkbox"
              checked={choice.unlisted}
              onChange={(event) =>
                onChoice({
                  ...choice,
                  unlisted: event.target.checked,
                  // OQ-372: the short name is offered once, as a name users type in chat.
                  aliases:
                    event.target.checked && !choice.aliases.trim()
                      ? (preview.suggestedShortName ?? "")
                      : choice.aliases,
                })
              }
            />
            این صندوق نماد بورسی ندارد
          </label>
          {choice.unlisted ? (
            <div className="space-y-2" data-testid="unlisted-fund-fields">
              <label className="flex flex-col gap-1 text-[11px] text-muted-foreground">
                نام صندوق
                <input
                  aria-label="نام صندوق"
                  value={choice.name}
                  onChange={(event) => onChoice({ ...choice, name: event.target.value })}
                  className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs text-foreground"
                />
              </label>
              <label className="flex flex-col gap-1 text-[11px] text-muted-foreground">
                نماد کدال (اختیاری)
                <input
                  aria-label="نماد کدال"
                  value={choice.codalSymbol}
                  maxLength={40}
                  onChange={(event) => onChoice({ ...choice, codalSymbol: event.target.value })}
                  placeholder="مثلاً پیشرو سهام"
                  className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs text-foreground"
                />
              </label>
              <label className="flex flex-col gap-1 text-[11px] text-muted-foreground">
                نام‌های دیگر
                <input
                  aria-label="نام‌های دیگر"
                  value={choice.aliases}
                  onChange={(event) => onChoice({ ...choice, aliases: event.target.value })}
                  placeholder="نام‌هایی که کاربر در چت تایپ می‌کند، با «،» جدا (مثلاً پیشرو مفید)"
                  className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs text-foreground"
                />
              </label>
            </div>
          ) : (
            <>
              <FundInstrumentPicker
                kind="fund"
                value={choice.instrument}
                onChange={(instrument) => onChoice({ ...choice, instrument })}
              />
              <input
                value={choice.aliases}
                onChange={(event) => onChoice({ ...choice, aliases: event.target.value })}
                placeholder="نام‌هایی که کاربر تایپ می‌کند، با «،» جدا (مثلاً اهرم)"
                className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs"
              />
            </>
          )}
        </div>
      )}
    </div>
  );
}

function CheckRow({ check }: { check: FundImportCheck }) {
  const icon = { ok: "✓", warning: "!", info: "i", error: "×" }[check.status];
  return (
    <li className="flex items-start gap-2 text-xs">
      <span
        aria-hidden
        className={cn(
          "mt-0.5 flex size-4 shrink-0 items-center justify-center rounded-full text-[10px]",
          check.status === "ok" && "bg-emerald/15 text-emerald",
          check.status === "warning" && "bg-gold/15 text-gold",
          check.status === "info" && "bg-muted text-muted-foreground",
          check.status === "error" && "bg-destructive/15 text-destructive",
        )}
      >
        {icon}
      </span>
      <span>{toPersianNumerals(check.message)}</span>
    </li>
  );
}

function UnresolvedTable({
  lines,
  choices,
  onChoice,
}: {
  lines: FundImportUnresolvedLine[];
  choices: Record<string, LineChoice>;
  onChoice: (name: string, choice: LineChoice) => void;
}) {
  const [showAll, setShowAll] = useState(false);
  const visible = useMemo(() => (showAll ? lines : lines.slice(0, 15)), [lines, showAll]);
  return (
    <div>
      <h3 className="mb-1 text-xs font-semibold">
        نام‌های بدون نماد ({persianCount(lines.length)})
      </h3>
      <p className="mb-2 text-[11px] text-muted-foreground">
        نگاشت یک بار ذخیره می‌شود و برای همهٔ صندوق‌ها و ماه‌های بعد به کار می‌رود. ردیف بدون نماد
        هم ثبت می‌شود و با نام گزارش نمایش داده می‌شود. «نماد بورسی ندارد» (مثل شمش طلا) هم ذخیره
        می‌شود و دیگر پرسیده یا در «بی‌نماد» شمرده نمی‌شود.
      </p>
      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full text-xs">
          <thead className="bg-muted/40 text-muted-foreground">
            <tr>
              <th className="px-2 py-1.5 text-right font-normal">نام در گزارش</th>
              <th className="px-2 py-1.5 text-right font-normal">نوع</th>
              <th className="px-2 py-1.5 text-right font-normal">وزن</th>
              <th className="px-2 py-1.5 text-right font-normal">نماد</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((line) => {
              const choice = choices[line.normalizedName] ?? { mode: "symbol", instrument: null };
              return (
                <tr key={line.normalizedName} className="border-t border-border align-top">
                  <td className="px-2 py-1.5">
                    {line.rawName}
                    {line.change === "FullExit" && (
                      <span className="mr-1 text-muted-foreground">(خروج)</span>
                    )}
                  </td>
                  <td className="px-2 py-1.5 text-muted-foreground">
                    {KIND_LABELS[line.kind] ?? line.kind}
                  </td>
                  <td className="px-2 py-1.5">
                    {line.endingWeight
                      ? weightPercent(line.endingWeight)
                      : CHANGE_LABELS[line.change]}
                  </td>
                  <td className="space-y-1 px-2 py-1.5">
                    <select
                      aria-label={`نوع نگاشت ${line.rawName}`}
                      value={choice.mode}
                      onChange={(event) =>
                        onChoice(
                          line.normalizedName,
                          event.target.value === "link"
                            ? { mode: "link", linkedName: guessMainName(line.rawName) }
                            : event.target.value === "none"
                              ? { mode: "none" }
                              : { mode: "symbol", instrument: null },
                        )
                      }
                      className="rounded border border-border bg-background px-1 py-0.5 text-[11px]"
                    >
                      <option value="symbol">انتخاب نماد</option>
                      <option value="link">پیوند به نام اصلی</option>
                      <option value="none">نماد بورسی ندارد</option>
                    </select>
                    {choice.mode === "none" ? null : choice.mode === "symbol" ? (
                      <FundInstrumentPicker
                        kind="security"
                        value={choice.instrument}
                        onChange={(instrument) =>
                          onChoice(line.normalizedName, { mode: "symbol", instrument })
                        }
                      />
                    ) : (
                      <input
                        value={choice.linkedName}
                        aria-label={`نام اصلی ${line.rawName}`}
                        onChange={(event) =>
                          onChoice(line.normalizedName, {
                            mode: "link",
                            linkedName: event.target.value,
                          })
                        }
                        className="w-full rounded-lg border border-border bg-background px-2 py-1 text-xs"
                      />
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {lines.length > visible.length && (
        <button
          type="button"
          onClick={() => setShowAll(true)}
          className="mt-2 text-xs text-primary underline"
        >
          نمایش همهٔ {persianCount(lines.length)} نام
        </button>
      )}
    </div>
  );
}
