import { Link } from "@tanstack/react-router";
import {
  ArrowDown,
  ArrowUp,
  ArrowUpDown,
  ChevronLeft,
  ChevronRight,
  LoaderCircle,
  Search,
  X,
} from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import type { FundAdminSummary } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  fundPortfolioCodalApi,
  isActiveRun,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { OUTCOME_LABELS, OUTCOME_TONE } from "@/lib/fund-portfolio/codal-outcomes";
import {
  codalStates,
  currentFunds,
  DEFAULT_SORT,
  filterFunds,
  fundName,
  isListRun,
  isStored,
  nextSort,
  PAGE_SIZES,
  pageCount,
  pageNumbers,
  sortFunds,
  type FundCodalState,
  type PageSize,
  type Sort,
  type SortKey,
} from "@/lib/fund-portfolio/funds-table";
import { cn } from "@/lib/utils";
import { fundDisplayName, fundShortName, isUnlisted } from "@/lib/fund-portfolio/fund-label";
import { UnlistedBadge } from "./unlisted-badge";

// Change 179 «funds-table-redesign» — /admin/fund-portfolio «صندوق‌ها»: count, search, sort, pages, and the live
// progress of «دریافت از کدال» on the rows.

const PAGE_SIZE_KEY = "fund-portfolio-admin:funds-page-size";

function readPageSize(): PageSize {
  try {
    const stored = Number(window.localStorage.getItem(PAGE_SIZE_KEY));
    return (PAGE_SIZES as readonly number[]).includes(stored) ? (stored as PageSize) : 10;
  } catch {
    return 10;
  }
}

function savePageSize(size: PageSize) {
  try {
    window.localStorage.setItem(PAGE_SIZE_KEY, String(size));
  } catch {
    // Not kept in a private window: the default is used next time.
  }
}

const COLUMNS: { key: SortKey; label: string; numeric?: boolean }[] = [
  { key: "symbol", label: "نماد" },
  { key: "name", label: "صندوق" },
  { key: "months", label: "ماه‌های ثبت‌شده", numeric: true },
  { key: "lastMonth", label: "آخرین ماه" },
  { key: "unresolved", label: "بی‌نماد در آخرین گزارش", numeric: true },
];

export function FundsTable({
  funds,
  error,
  loading = false,
  codalView = null,
  showCodal = false,
  onDismissCodal,
}: {
  funds: FundAdminSummary[];
  error: string | null;
  loading?: boolean;
  /** The Codal panel's latest run view. */
  codalView?: CodalFetchRunView | null;
  /** True while the run is active, and after it ends until dismissed. */
  showCodal?: boolean;
  onDismissCodal?: () => void;
}) {
  const [query, setQuery] = useState("");
  const [sort, setSort] = useState<Sort>(DEFAULT_SORT);
  const [pageSize, setPageSize] = useState<PageSize>(readPageSize);
  const [page, setPage] = useState(1);
  const codalSymbols = useCodalSymbols(showCodal ? (codalView?.run.id ?? null) : null);

  const rows = useMemo(() => sortFunds(filterFunds(funds, query), sort), [funds, query, sort]);
  const pages = pageCount(rows.length, pageSize);
  // A reload that leaves fewer pages keeps the reader on the last one.
  useEffect(() => {
    if (page > pages) setPage(pages);
  }, [page, pages]);
  const shown = Math.min(page, pages);
  const first = (shown - 1) * pageSize;
  const visible = rows.slice(first, first + pageSize);

  const live = showCodal && codalView ? codalView : null;
  const states = useMemo(
    () => (live ? codalStates(live, funds, codalSymbols) : null),
    [live, funds, codalSymbols],
  );
  const reading = states ? currentFunds(states, funds) : [];

  const goToCurrent = () => {
    const target = reading[0];
    if (!target) return;
    let index = rows.findIndex((item) => item.fund.fundId === target.fund.fundId);
    if (index < 0) {
      setQuery("");
      index = sortFunds(funds, sort).findIndex((item) => item.fund.fundId === target.fund.fundId);
    }
    if (index >= 0) setPage(Math.floor(index / pageSize) + 1);
  };

  return (
    <section
      className="overflow-hidden rounded-xl border border-border bg-surface/60"
      aria-label="صندوق‌ها"
    >
      <header className="flex flex-wrap items-center gap-3 border-b border-border px-4 py-3">
        <div className="flex items-center gap-2">
          <h2 className="text-sm font-semibold">صندوق‌ها</h2>
          <span
            data-testid="funds-count"
            className="rounded-full bg-muted px-2 py-0.5 text-[11px] text-muted-foreground"
          >
            {query.trim() && rows.length !== funds.length
              ? `${persianCount(rows.length)} از ${persianCount(funds.length)} صندوق`
              : `${persianCount(funds.length)} صندوق`}
          </span>
        </div>
        <label className="relative ms-auto w-full sm:w-64">
          <span className="sr-only">جست‌وجوی صندوق</span>
          <Search className="pointer-events-none absolute right-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground" />
          <input
            type="search"
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setPage(1);
            }}
            placeholder="جست‌وجوی نماد یا نام صندوق"
            className="w-full rounded-lg border border-border bg-background py-1.5 pe-2 ps-8 text-xs outline-none focus:border-primary"
          />
        </label>
      </header>

      {live && (
        <CodalStrip
          view={live}
          reading={reading}
          onGoToCurrent={reading.length > 0 ? goToCurrent : undefined}
          onDismiss={!isActiveRun(live.run) ? onDismissCodal : undefined}
        />
      )}

      {error && (
        <p role="alert" className="px-4 py-3 text-xs text-destructive">
          {error}
        </p>
      )}

      {!error && loading && funds.length === 0 && <SkeletonRows />}

      {!error && !loading && funds.length === 0 && (
        <p className="px-4 py-8 text-center text-xs text-muted-foreground">
          هنوز گزارشی ثبت نشده است.
        </p>
      )}

      {funds.length > 0 && rows.length === 0 && (
        <p className="px-4 py-8 text-center text-xs text-muted-foreground">
          صندوقی با «{query.trim()}» پیدا نشد.
        </p>
      )}

      {rows.length > 0 && (
        <div className="max-h-[36rem] overflow-auto">
          <table className="w-full text-xs">
            <thead className="sticky top-0 z-10 bg-surface text-muted-foreground shadow-[0_1px_0_var(--color-border)]">
              <tr>
                {COLUMNS.map((column) => (
                  <SortHeader
                    key={column.key}
                    label={column.label}
                    active={sort.key === column.key}
                    direction={sort.direction}
                    numeric={column.numeric}
                    onClick={() => {
                      setSort(nextSort(sort, column.key));
                      setPage(1);
                    }}
                  />
                ))}
                {states && <th className="px-3 py-2 text-right font-normal">دریافت از کدال</th>}
              </tr>
            </thead>
            <tbody>
              {visible.map((item) => {
                const state = states?.get(item.fund.fundId);
                const name = fundName(item);
                return (
                  <tr
                    key={item.fund.fundId}
                    data-testid="fund-row"
                    aria-current={state?.kind === "current" ? "true" : undefined}
                    className={cn(
                      "border-t border-border/70 transition-colors even:bg-muted/20 hover:bg-muted/40",
                      state?.kind === "current" &&
                        "bg-primary/10 even:bg-primary/10 hover:bg-primary/15",
                    )}
                  >
                    <td className="whitespace-nowrap px-3 py-2 font-medium">
                      <Link
                        to="/admin/fund-portfolio/$fundId"
                        params={{ fundId: item.fund.fundId }}
                        className="text-primary hover:underline"
                      >
                        {item.fund.symbol ?? fundDisplayName(item.fund)}
                      </Link>
                      {isUnlisted(item.fund) && <UnlistedBadge fund={item.fund} />}
                    </td>
                    <td className="min-w-48 px-3 py-2">
                      <span className="block">{name}</span>
                      {name !== item.fund.nameInReports && (
                        <span className="block text-[11px] text-muted-foreground">
                          {item.fund.nameInReports}
                        </span>
                      )}
                    </td>
                    <td className="px-3 py-2 tabular-nums">{persianCount(item.monthsOnFile)}</td>
                    <td className="whitespace-nowrap px-3 py-2">
                      {jalaliMonthLabel(item.lastPeriodEndJalali)}
                    </td>
                    <td className="px-3 py-2">
                      {item.unresolvedLinesInLastReport > 0 ? (
                        <span className="rounded-full bg-gold/15 px-2 py-0.5 text-gold tabular-nums">
                          {persianCount(item.unresolvedLinesInLastReport)}
                        </span>
                      ) : (
                        <span className="text-muted-foreground">—</span>
                      )}
                    </td>
                    {states && (
                      <td className="whitespace-nowrap px-3 py-2">
                        {state && <CodalCell state={state} />}
                      </td>
                    )}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {rows.length > 0 && (
        <Pager
          page={shown}
          pages={pages}
          first={first + 1}
          last={first + visible.length}
          total={rows.length}
          pageSize={pageSize}
          onPage={setPage}
          onPageSize={(size) => {
            setPageSize(size);
            savePageSize(size);
            setPage(1);
          }}
        />
      )}
    </section>
  );
}

/** Codal symbols of the funds, loaded once per run shown (an umbrella fund's sub-funds share one). */
function useCodalSymbols(runId: string | null): ReadonlyMap<string, string | null> {
  const [symbols, setSymbols] = useState<ReadonlyMap<string, string | null>>(new Map());
  useEffect(() => {
    if (!runId) return;
    let cancelled = false;
    Promise.resolve(fundPortfolioCodalApi.funds())
      .then((funds) => {
        if (cancelled || !Array.isArray(funds)) return;
        setSymbols(new Map(funds.map((fund) => [fund.fundId, fund.effectiveCodalSymbol])));
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [runId]);
  return symbols;
}

function SortHeader({
  label,
  active,
  direction,
  numeric,
  onClick,
}: {
  label: string;
  active: boolean;
  direction: Sort["direction"];
  numeric?: boolean;
  onClick: () => void;
}) {
  const Icon = !active ? ArrowUpDown : direction === "asc" ? ArrowUp : ArrowDown;
  return (
    <th
      className="px-3 py-2 text-right font-normal"
      aria-sort={active ? (direction === "asc" ? "ascending" : "descending") : "none"}
    >
      <button
        type="button"
        onClick={onClick}
        className={cn(
          "inline-flex items-center gap-1 whitespace-nowrap rounded-md hover:text-foreground",
          active && "font-medium text-foreground",
          numeric && "tabular-nums",
        )}
      >
        {label}
        <Icon className={cn("size-3", !active && "opacity-40")} />
      </button>
    </th>
  );
}

function CodalCell({ state }: { state: FundCodalState }) {
  switch (state.kind) {
    case "current":
      return (
        <span className="inline-flex items-center gap-1 font-medium text-primary">
          <LoaderCircle className="size-3 animate-spin" />
          در حال دریافت
          {state.periodEndJalali ? ` · ${jalaliMonthLabel(state.periodEndJalali)}` : "…"}
        </span>
      );
    case "done": {
      const tone = OUTCOME_TONE[state.item.outcome];
      return (
        <span
          className={cn(
            tone === "ok" && "text-emerald",
            tone === "muted" && "text-muted-foreground",
            tone === "warning" && "text-gold",
            tone === "error" && "text-destructive",
          )}
        >
          {OUTCOME_LABELS[state.item.outcome]} · {jalaliMonthLabel(state.item.periodEndJalali)}
          {state.months > 1 && (
            <span className="text-muted-foreground"> (+{persianCount(state.months - 1)} ماه)</span>
          )}
        </span>
      );
    }
    case "nothingNew":
      return <span className="text-muted-foreground">گزارش جدیدی نبود</span>;
    case "queued":
      return <span className="text-muted-foreground">در صف</span>;
    case "notReached":
      return <span className="text-muted-foreground">بررسی نشد</span>;
    case "noCodalSymbol":
      return <span className="text-muted-foreground">بدون نماد کدال</span>;
    case "outOfScope":
      return null;
  }
}

function CodalStrip({
  view,
  reading,
  onGoToCurrent,
  onDismiss,
}: {
  view: CodalFetchRunView;
  reading: FundAdminSummary[];
  onGoToCurrent?: () => void;
  onDismiss?: () => void;
}) {
  const { run, items } = view;
  const active = isActiveRun(run);
  const total = run.symbolsTotal ?? 0;
  const done = Math.min(run.symbolsDone ?? 0, total);
  const stored = items.filter(isStored).length;
  const listRun = isListRun(run);
  const pages = run.pagesRead ?? 0;
  const skipped = items.filter((item) => item.outcome === "AlreadyStored").length;
  const attention = items.filter((item) => {
    const tone = OUTCOME_TONE[item.outcome];
    return tone === "warning" || tone === "error";
  }).length;

  let text: string;
  if (active) {
    if (run.status === "Queued") text = "دریافت از کدال در صف اجراست…";
    else if (!run.currentCodalSymbol)
      text = listRun
        ? `در حال خواندن فهرست گزارش‌های پورتفوی کدال — صفحهٔ ${persianCount(pages + 1)}`
        : "دریافت از کدال در صف اجراست…";
    else {
      const names = reading.map((item) => fundShortName(item.fund));
      const fundText = names.length > 0 ? names.join("، ") : run.currentCodalSymbol;
      const codalText =
        names.length > 0 && !names.includes(run.currentCodalSymbol)
          ? ` (نماد کدال ${run.currentCodalSymbol})`
          : "";
      const month = run.currentPeriodEndJalali
        ? ` — صورت وضعیت ${jalaliMonthLabel(run.currentPeriodEndJalali)}`
        : " — جست‌وجوی اطلاعیه‌ها";
      text = `در حال دریافت از کدال: ${fundText}${codalText}${month}`;
    }
  } else {
    const ended =
      run.status === "Succeeded"
        ? "دریافت از کدال تمام شد"
        : run.status === "PartialSuccess"
          ? "دریافت از کدال تمام شد (با خطا)"
          : "دریافت از کدال متوقف شد";
    const parts = [`${persianCount(stored)} گزارش ثبت شد`];
    if (skipped > 0) parts.push(`${persianCount(skipped)} از قبل دریافت شده`);
    if (attention > 0) parts.push(`${persianCount(attention)} نیازمند بررسی`);
    text = `${ended}: ${parts.join("، ")}`;
  }

  return (
    <div
      role="status"
      data-testid="funds-codal-strip"
      className={cn(
        "space-y-2 border-b border-border px-4 py-2.5 text-xs",
        active && "bg-primary/5",
        !active && run.status === "Succeeded" && "bg-emerald/10",
        !active && run.status !== "Succeeded" && "bg-gold/10",
      )}
    >
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        {active && <LoaderCircle className="size-3.5 animate-spin text-primary" />}
        <span className="font-medium">{text}</span>
        {active && total > 0 && (
          <span className="text-muted-foreground">
            صندوق {persianCount(Math.min(done + 1, total))} از {persianCount(total)}
          </span>
        )}
        {active && listRun && pages > 0 && (
          <span className="text-muted-foreground">{persianCount(pages)} صفحه از فهرست کدال</span>
        )}
        {active && stored > 0 && <span className="text-emerald">{persianCount(stored)} ثبت</span>}
        {active && skipped > 0 && (
          <span className="text-muted-foreground">{persianCount(skipped)} از قبل دریافت شده</span>
        )}
        <span className="ms-auto flex items-center gap-2">
          {onGoToCurrent && (
            <button type="button" onClick={onGoToCurrent} className="text-primary hover:underline">
              برو به صندوق در حال دریافت
            </button>
          )}
          {onDismiss && (
            <button
              type="button"
              onClick={onDismiss}
              aria-label="بستن"
              className="rounded-md p-0.5 text-muted-foreground hover:bg-muted hover:text-foreground"
            >
              <X className="size-3.5" />
            </button>
          )}
        </span>
      </div>
      {active && total > 0 && (
        <div
          className="h-1 overflow-hidden rounded-full bg-muted"
          role="progressbar"
          aria-valuemin={0}
          aria-valuemax={total}
          aria-valuenow={done}
          aria-label="پیشرفت دریافت از کدال"
        >
          <div
            className="h-full rounded-full bg-primary transition-[width] duration-500"
            style={{ width: `${Math.round((done / total) * 100)}%` }}
          />
        </div>
      )}
    </div>
  );
}

function SkeletonRows() {
  return (
    <div className="space-y-2 px-4 py-3" aria-label="در حال بارگذاری">
      {Array.from({ length: 5 }, (_, index) => (
        <div key={index} className="h-6 animate-pulse rounded-md bg-muted/60" />
      ))}
    </div>
  );
}

function Pager({
  page,
  pages,
  first,
  last,
  total,
  pageSize,
  onPage,
  onPageSize,
}: {
  page: number;
  pages: number;
  first: number;
  last: number;
  total: number;
  pageSize: PageSize;
  onPage: (page: number) => void;
  onPageSize: (size: PageSize) => void;
}) {
  const button =
    "inline-flex h-7 min-w-7 items-center justify-center rounded-md px-2 tabular-nums hover:bg-muted disabled:pointer-events-none disabled:opacity-40";
  return (
    <footer className="flex flex-wrap items-center gap-3 border-t border-border px-4 py-2.5 text-xs text-muted-foreground">
      <span data-testid="funds-range">
        نمایش {persianCount(first)} تا {persianCount(last)} از {persianCount(total)}
      </span>
      <label className="flex items-center gap-1.5">
        <span>تعداد در صفحه</span>
        <select
          aria-label="تعداد در صفحه"
          value={pageSize}
          onChange={(event) => onPageSize(Number(event.target.value) as PageSize)}
          className="rounded-md border border-border bg-background px-1.5 py-0.5 text-foreground"
        >
          {PAGE_SIZES.map((size) => (
            <option key={size} value={size}>
              {persianCount(size)}
            </option>
          ))}
        </select>
      </label>
      {pages > 1 && (
        <nav aria-label="صفحه‌های صندوق‌ها" className="ms-auto flex items-center gap-0.5">
          <button
            type="button"
            className={button}
            disabled={page <= 1}
            onClick={() => onPage(page - 1)}
            aria-label="صفحهٔ قبل"
          >
            <ChevronRight className="size-3.5" />
          </button>
          {pageNumbers(page, pages).map((number, index) =>
            number === null ? (
              <span key={`gap-${index}`} className="px-1">
                …
              </span>
            ) : (
              <button
                key={number}
                type="button"
                className={cn(
                  button,
                  number === page &&
                    "border border-border bg-background font-medium text-foreground",
                )}
                aria-current={number === page ? "page" : undefined}
                aria-label={`صفحهٔ ${persianCount(number)}`}
                onClick={() => onPage(number)}
              >
                {persianCount(number)}
              </button>
            ),
          )}
          <button
            type="button"
            className={button}
            disabled={page >= pages}
            onClick={() => onPage(page + 1)}
            aria-label="صفحهٔ بعد"
          >
            <ChevronLeft className="size-3.5" />
          </button>
        </nav>
      )}
    </footer>
  );
}
