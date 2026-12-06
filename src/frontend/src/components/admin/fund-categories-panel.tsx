import { useCallback, useEffect, useState } from "react";
import {
  fundCategoriesAdminApi,
  type FundCategoryAdminOverview,
  type FundCategoryAdminRow,
  type FundCategoryRunResult,
} from "@/integrations/financial-copilot/fund-categories-admin-client";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

// Feature 187 — «دسته‌بندی صندوق‌ها»: counts per category, the funds of one category (Unknown first), the admin's choice
// with a reason, and the automatic run (dry run first, apply after an on-page confirmation). Admin choices are never
// overwritten by a later automatic run.

const SOURCE_LABEL: Record<string, string> = {
  NameRule: "نام",
  ProviderType: "نوع ناشر",
  Portfolio: "پرتفوی",
  Admin: "ادمین",
};

const PAGE_SIZE = 50;

export function FundCategoriesPanel() {
  const [overview, setOverview] = useState<FundCategoryAdminOverview | null>(null);
  const [category, setCategory] = useState<string>("unknown");
  const [page, setPage] = useState(1);
  const [run, setRun] = useState<FundCategoryRunResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setOverview(
        await fundCategoriesAdminApi.get({
          category: category || undefined,
          page,
          pageSize: PAGE_SIZE,
        }),
      );
      setError(null);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "دسته‌بندی صندوق‌ها خوانده نشد.");
    }
  }, [category, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const runClassification = async (apply: boolean) => {
    setBusy(true);
    setConfirming(false);
    setError(null);
    try {
      setRun(apply ? await fundCategoriesAdminApi.apply() : await fundCategoriesAdminApi.dryRun());
      if (apply) await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "اجرای دسته‌بندی انجام نشد.");
    } finally {
      setBusy(false);
    }
  };

  const labelOf = (code: string | null) =>
    code ? (overview?.categories.find((item) => item.category === code)?.label ?? code) : "—";
  const pages = overview ? Math.max(1, Math.ceil(overview.totalRows / PAGE_SIZE)) : 1;

  return (
    <section
      aria-label="دسته‌بندی صندوق‌ها"
      className="space-y-4 rounded-xl border border-border bg-surface/60 p-4"
      data-testid="fund-categories-panel"
    >
      <div>
        <h2 className="text-base font-semibold">دسته‌بندی صندوق‌ها</h2>
        <p className="mt-1 text-xs text-muted-foreground">
          دستهٔ هر صندوق از نام بورسی، نام رسمی، نوع ناشر و ترکیب پرتفوی تعیین می‌شود. انتخاب ادمین
          همیشه می‌ماند و اجرای خودکار آن را عوض نمی‌کند. پیش از «اعمال»، «اجرای آزمایشی» را ببینید.
        </p>
      </div>

      {overview && (
        <p className="text-xs text-muted-foreground" data-testid="fund-categories-totals">
          {persianCount(overview.universe)} صندوق · {persianCount(overview.classified)}{" "}
          دسته‌بندی‌شده · {persianCount(overview.notYetClassified)} هنوز اجرا نشده
        </p>
      )}

      {overview && (
        <ul className="flex flex-wrap gap-1.5" aria-label="تعداد هر دسته">
          {overview.categories.map((item) => (
            <li key={item.category}>
              <button
                type="button"
                onClick={() => {
                  setCategory(item.category);
                  setPage(1);
                }}
                className={cn(
                  "rounded-full px-2.5 py-1 text-xs ring-1 ring-border",
                  category === item.category
                    ? "bg-primary text-primary-foreground"
                    : "hover:bg-accent",
                )}
              >
                {item.label} ({persianCount(item.count)})
              </button>
            </li>
          ))}
        </ul>
      )}

      <div className="flex flex-wrap gap-2 text-sm">
        <button
          type="button"
          disabled={busy}
          onClick={() => void runClassification(false)}
          className="rounded-lg border border-border px-4 py-2 font-medium disabled:opacity-50"
        >
          اجرای آزمایشی
        </button>
        {run && !run.applied && !confirming && (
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

      {confirming && run && (
        <div className="space-y-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs">
          <p>
            {persianCount(run.added)} صندوق تازه دسته‌بندی و {persianCount(run.changed)} صندوق
            دسته‌اش عوض می‌شود؛ {persianCount(run.keptAdminDecisions)} انتخاب ادمین دست نمی‌خورد.
            ادامه می‌دهید؟
          </p>
          <div className="flex gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => void runClassification(true)}
              className="rounded-lg bg-primary px-3 py-1.5 font-medium text-primary-foreground disabled:opacity-50"
            >
              بله، اعمال شود
            </button>
            <button
              type="button"
              onClick={() => setConfirming(false)}
              className="rounded-lg border border-border px-3 py-1.5"
            >
              انصراف
            </button>
          </div>
        </div>
      )}

      {run && <RunSummary run={run} labelOf={labelOf} />}

      {error && (
        <p role="alert" className="text-xs text-rose">
          {error}
        </p>
      )}

      {overview && (
        <div className="space-y-2">
          <h3 className="text-sm font-semibold">
            {labelOf(category)} ({persianCount(overview.totalRows)})
          </h3>
          {overview.rows.length === 0 ? (
            <p className="text-xs text-muted-foreground">صندوقی در این دسته نیست.</p>
          ) : (
            <ul className="divide-y divide-border rounded-lg border border-border">
              {overview.rows.map((row) => (
                <AdminRow
                  key={row.key}
                  row={row}
                  categories={overview.categories.map((item) => ({
                    code: item.category,
                    label: item.label,
                  }))}
                  labelOf={labelOf}
                  onSaved={() => void load()}
                />
              ))}
            </ul>
          )}
          {pages > 1 && (
            <div className="flex items-center gap-2 text-xs">
              <button
                type="button"
                disabled={page <= 1}
                onClick={() => setPage((value) => value - 1)}
                className="rounded border border-border px-2 py-1 disabled:opacity-50"
              >
                قبلی
              </button>
              <span>
                صفحهٔ {persianCount(page)} از {persianCount(pages)}
              </span>
              <button
                type="button"
                disabled={page >= pages}
                onClick={() => setPage((value) => value + 1)}
                className="rounded border border-border px-2 py-1 disabled:opacity-50"
              >
                بعدی
              </button>
            </div>
          )}
        </div>
      )}
    </section>
  );
}

function RunSummary({
  run,
  labelOf,
}: {
  run: FundCategoryRunResult;
  labelOf: (code: string | null) => string;
}) {
  return (
    <div
      className="space-y-2 rounded-lg border border-border p-3 text-xs"
      data-testid="fund-categories-run"
    >
      <p className="font-medium">
        {run.applied ? "اعمال شد" : "نتیجهٔ اجرای آزمایشی (چیزی ذخیره نشد)"}:{" "}
        {persianCount(run.universe)} صندوق، {persianCount(run.added)} تازه،{" "}
        {persianCount(run.changed)} تغییر، {persianCount(run.unchanged)} بدون تغییر،{" "}
        {persianCount(run.keptAdminDecisions)} انتخاب ادمین. نوع ناشر:{" "}
        {persianCount(run.providerTitlesMapped)} از {persianCount(run.providerTitlesSeen)} صندوق.
      </p>
      <p className="text-muted-foreground">
        {run.categoriesAfter
          .filter((item) => item.count > 0)
          .map((item) => `${item.label} ${persianCount(item.count)}`)
          .join(" · ")}
      </p>
      {run.changes.length > 0 && (
        <details>
          <summary className="cursor-pointer">
            فهرست تغییرها ({persianCount(run.changes.length)})
          </summary>
          <ul className="mt-2 max-h-96 space-y-1 overflow-y-auto">
            {run.changes.map((change) => (
              <li key={change.key} className="flex flex-wrap gap-x-2">
                <span className="font-medium">{change.symbol ?? change.name}</span>
                <span>
                  {labelOf(change.fromCategory)} ← {labelOf(change.toCategory)}
                </span>
                {change.suggested && <span>پیشنهاد: {labelOf(change.suggested)}</span>}
                <span className="text-muted-foreground">
                  {SOURCE_LABEL[change.source] ?? change.source}: {change.evidence || "—"}
                </span>
              </li>
            ))}
          </ul>
        </details>
      )}
    </div>
  );
}

function AdminRow({
  row,
  categories,
  labelOf,
  onSaved,
}: {
  row: FundCategoryAdminRow;
  categories: { code: string; label: string }[];
  labelOf: (code: string | null) => string;
  onSaved: () => void;
}) {
  const [editing, setEditing] = useState(false);
  const [choice, setChoice] = useState(row.suggested ?? row.category);
  const [reason, setReason] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const save = async () => {
    setSaving(true);
    setError(null);
    try {
      await fundCategoriesAdminApi.override(row.key, choice, reason);
      setEditing(false);
      onSaved();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "ذخیره نشد.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <li className="space-y-1.5 p-2 text-xs">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span className="font-medium">{row.symbol ?? "بدون نماد"}</span>
        <span className="min-w-0 flex-1 truncate text-muted-foreground" title={row.name}>
          {row.name}
        </span>
        <span>{row.categoryLabel}</span>
        {row.suggested && <span className="text-amber-600">پیشنهاد: {labelOf(row.suggested)}</span>}
        <span className="text-muted-foreground">
          {SOURCE_LABEL[row.source] ?? row.source}
          {row.evidence ? `: ${row.evidence}` : ""}
        </span>
        {!editing && (
          <button
            type="button"
            onClick={() => setEditing(true)}
            className="rounded border border-border px-2 py-0.5"
          >
            تغییر دسته
          </button>
        )}
      </div>
      {row.reviewReason && <p className="text-muted-foreground">دلیل ادمین: {row.reviewReason}</p>}
      {editing && (
        <div className="flex flex-wrap items-center gap-2">
          <select
            value={choice}
            onChange={(event) => setChoice(event.target.value)}
            className="rounded border border-border bg-background px-2 py-1"
            aria-label="دستهٔ تازه"
          >
            {categories.map((item) => (
              <option key={item.code} value={item.code}>
                {item.label}
              </option>
            ))}
          </select>
          <input
            value={reason}
            onChange={(event) => setReason(event.target.value)}
            placeholder="دلیل (الزامی)"
            maxLength={500}
            className="min-w-48 flex-1 rounded border border-border bg-background px-2 py-1"
            aria-label="دلیل تغییر"
          />
          <button
            type="button"
            disabled={saving || reason.trim().length === 0}
            onClick={() => void save()}
            className="rounded bg-primary px-3 py-1 text-primary-foreground disabled:opacity-50"
          >
            ذخیره
          </button>
          <button
            type="button"
            onClick={() => setEditing(false)}
            className="rounded border border-border px-3 py-1"
          >
            انصراف
          </button>
          {error && (
            <span role="alert" className="text-rose">
              {error}
            </span>
          )}
        </div>
      )}
    </li>
  );
}
