import { useCallback, useEffect, useMemo, useState } from "react";
import {
  Activity,
  ArrowDown,
  ArrowUp,
  CalendarClock,
  Coins,
  Download,
  Info,
  LoaderCircle,
  Search,
  Wallet,
} from "lucide-react";
import {
  adminApi,
  type AdminCreditBucket,
  type AdminCreditBuckets,
  type AdminCreditReport,
  type AdminCreditSort,
  type AdminCreditUserItem,
  type AdminCreditUsersPage,
  type AdminCreditUsersQuery,
} from "@/integrations/financial-copilot/admin-client";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { NO_PLAN, dimensionValues } from "@/components/admin/user-analytics-model";

// Feature 146 change user-stats-credit-report: remaining credit per plan and per user, with last login and last
// question, in the «اشتراک و اعتبار» tab of «آمار کاربران».

/** Opens the existing customer view for a row (the admin page passes its own opener). */
export type OpenCreditUser = (
  identity: { userId: string; displayName: string | null; email: string | null },
  trigger: HTMLButtonElement,
) => void;

const faNumber = new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 1 });
const number = (value: number) => faNumber.format(value);
const selectClass =
  "h-8 rounded-lg border border-slate-200 bg-white px-2 text-xs text-slate-700 focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/40";

const PLAN_SOURCE_LABELS: Record<string, string> = { tahlilapp: "تحلیل‌اپ", manual: "دستی" };
const LOGIN_PROVIDER_LABELS: Record<string, string> = {
  tahlilapp: "تحلیل‌اپ",
  native: "رمز یا کد",
  unknown: "نامشخص",
};
const STATUS_LABELS: Record<string, string> = {
  enabled: "فعال",
  locked: "قفل‌شده",
  disabled: "غیرفعال",
};
const BUCKETS: {
  key: keyof AdminCreditBuckets;
  code: AdminCreditBucket;
  label: string;
  color: string;
}[] = [
  { key: "zero", code: "zero", label: "صفر", color: "bg-rose-400" },
  { key: "low", code: "low", label: "۱ تا ۲۰", color: "bg-amber-400" },
  { key: "medium", code: "medium", label: "۲۱ تا ۱۰۰", color: "bg-sky-400" },
  { key: "high", code: "high", label: "بیش از ۱۰۰", color: "bg-emerald-500" },
];
const SORT_LABELS: Record<AdminCreditSort, string> = {
  "credit-asc": "اعتبار (کم به زیاد)",
  "credit-desc": "اعتبار (زیاد به کم)",
  "lastLogin-desc": "آخرین ورود (تازه‌ترین)",
  "lastLogin-asc": "آخرین ورود (قدیمی‌ترین)",
  "lastQuestion-desc": "آخرین پرسش (تازه‌ترین)",
  "lastQuestion-asc": "آخرین پرسش (قدیمی‌ترین)",
  "activation-desc": "تاریخ فعال‌سازی (تازه‌ترین)",
};
const PAGE_SIZES = [20, 50, 100];

type Filters = Required<
  Pick<AdminCreditUsersQuery, "plan" | "source" | "creditBucket" | "lastLogin" | "search" | "sort">
>;
const emptyFilters: Filters = {
  plan: "",
  source: "",
  creditBucket: "",
  lastLogin: "",
  search: "",
  sort: "credit-asc",
};

/** Same Persian plan names as the overview's slicers (رایگان، پلاس، پرو، مکس). */
const KNOWN_PLAN_LABELS = Object.fromEntries(
  dimensionValues("plan", []).map((value) => [value.code, value.label]),
);

function planLabel(code: string, name?: string) {
  if (code === NO_PLAN) return "بدون اشتراک";
  return KNOWN_PLAN_LABELS[code] ?? (name && name !== code ? name : code);
}

function errorText(reason: unknown, fallback: string) {
  if (reason instanceof FinancialCopilotApiError && reason.status === 403) {
    return "برای دیدن گزارش اعتبار، مجوزهای «خواندن اشتراک‌ها» و «خواندن دفتر مصرف» لازم است.";
  }
  return reason instanceof Error ? reason.message : fallback;
}

export function UserAnalyticsCreditsTab({
  timeZone,
  onOpenUser,
}: {
  timeZone: string;
  onOpenUser?: OpenCreditUser;
}) {
  const [report, setReport] = useState<AdminCreditReport | null>(null);
  const [reportError, setReportError] = useState<string | null>(null);
  const [filters, setFilters] = useState<Filters>(emptyFilters);
  const [searchDraft, setSearchDraft] = useState("");
  const [pageSize, setPageSize] = useState(20);
  const [cursors, setCursors] = useState<(string | null)[]>([null]);
  const [pageIndex, setPageIndex] = useState(0);
  const [page, setPage] = useState<AdminCreditUsersPage | null>(null);
  const [loading, setLoading] = useState(false);
  const [listError, setListError] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);

  useEffect(() => {
    let cancelled = false;
    adminApi
      .creditReport()
      .then((value) => !cancelled && setReport(value))
      .catch(
        (reason) =>
          !cancelled && setReportError(errorText(reason, "دریافت گزارش اعتبار ناموفق بود.")),
      );
    return () => {
      cancelled = true;
    };
  }, []);

  // Debounce typing so the list is not re-queried on every key.
  useEffect(() => {
    const timer = window.setTimeout(
      () =>
        setFilters((current) =>
          current.search === searchDraft.trim()
            ? current
            : { ...current, search: searchDraft.trim() },
        ),
      350,
    );
    return () => window.clearTimeout(timer);
  }, [searchDraft]);

  const load = useCallback(
    async (cursor: string | null) => {
      setLoading(true);
      setListError(null);
      try {
        setPage(await adminApi.creditUsers({ ...filters, pageSize, cursor }));
      } catch (reason) {
        setPage(null);
        setListError(errorText(reason, "دریافت فهرست کاربران ناموفق بود."));
      } finally {
        setLoading(false);
      }
    },
    [filters, pageSize],
  );

  useEffect(() => {
    setCursors([null]);
    setPageIndex(0);
    void load(null);
  }, [load]);

  const setFilter = <K extends keyof Filters>(key: K, value: Filters[K]) =>
    setFilters((current) => ({ ...current, [key]: value }));

  const next = () => {
    if (!page?.nextCursor) return;
    const index = pageIndex + 1;
    setCursors((current) => [...current.slice(0, index), page.nextCursor]);
    setPageIndex(index);
    void load(page.nextCursor);
  };
  const previous = () => {
    if (pageIndex === 0) return;
    const index = pageIndex - 1;
    setPageIndex(index);
    void load(cursors[index] ?? null);
  };

  const exportCsv = async () => {
    setExporting(true);
    try {
      const blob = await adminApi.creditUsersCsv(filters);
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `sapio-user-credits-${new Date().toISOString().slice(0, 10)}.csv`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (reason) {
      setListError(errorText(reason, "ساخت فایل CSV ناموفق بود."));
    } finally {
      setExporting(false);
    }
  };

  const planOptions = useMemo(() => {
    const codes = report?.plans.map((row) => ({ code: row.planCode, name: row.planName })) ?? [];
    return codes.length ? codes : [{ code: "Free", name: "Free" }];
  }, [report]);
  const activityOptions = useMemo(() => dimensionValues("activity", []), []);
  const dateTime = (iso: string | null, withTime = true) =>
    iso
      ? new Intl.DateTimeFormat("fa-IR", {
          timeZone,
          dateStyle: "medium",
          ...(withTime ? { timeStyle: "short" as const } : {}),
        }).format(new Date(iso))
      : null;

  if (reportError) {
    return (
      <p
        role="alert"
        className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900"
      >
        {reportError}
      </p>
    );
  }

  const totals = report?.totals;
  const finiteUsers = totals ? totals.users - totals.unlimitedUsers : 0;
  const percentOf = (part: number, whole: number) =>
    whole > 0
      ? `${new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 0 }).format((part / whole) * 100)}٪`
      : "—";

  return (
    <div className="space-y-3">
      <section
        aria-label="فیلترهای گزارش اعتبار"
        className="flex flex-wrap items-center gap-2 rounded-xl border border-slate-200 bg-white p-2"
      >
        <div
          role="group"
          aria-label="اشتراک"
          className="inline-flex flex-wrap rounded-lg border border-slate-200 bg-slate-50 p-0.5"
        >
          {[{ code: "", name: "همه" }, ...planOptions].map((option) => (
            <button
              key={option.code || "all"}
              type="button"
              aria-pressed={filters.plan === option.code}
              onClick={() => setFilter("plan", option.code)}
              className={`rounded-md px-2.5 py-1 text-xs ${
                filters.plan === option.code
                  ? "bg-white font-semibold text-slate-900 shadow-sm"
                  : "text-slate-500 hover:text-slate-800"
              }`}
            >
              {option.code ? planLabel(option.code, option.name) : option.name}
            </button>
          ))}
        </div>
        <select
          aria-label="منبع اشتراک"
          className={selectClass}
          value={filters.source}
          onChange={(event) => setFilter("source", event.target.value)}
        >
          <option value="">منبع: همه</option>
          <option value="tahlilapp">منبع: تحلیل‌اپ</option>
          <option value="manual">منبع: دستی</option>
        </select>
        <select
          aria-label="میزان اعتبار"
          className={selectClass}
          value={filters.creditBucket}
          onChange={(event) =>
            setFilter("creditBucket", event.target.value as Filters["creditBucket"])
          }
        >
          <option value="">اعتبار: همه</option>
          {BUCKETS.map((bucket) => (
            <option key={bucket.code} value={bucket.code}>
              اعتبار: {bucket.label}
            </option>
          ))}
          <option value="unlimited">اعتبار: نامحدود</option>
        </select>
        <select
          aria-label="آخرین ورود"
          className={selectClass}
          value={filters.lastLogin}
          onChange={(event) => setFilter("lastLogin", event.target.value)}
        >
          <option value="">آخرین ورود: همه</option>
          {activityOptions.map((option) => (
            <option key={option.code} value={option.code}>
              آخرین ورود: {option.label}
            </option>
          ))}
        </select>
        <label className="inline-flex h-8 min-w-0 flex-1 items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-2 text-xs sm:max-w-64">
          <Search className="size-3.5 shrink-0 text-slate-400" aria-hidden />
          <input
            aria-label="جست‌وجوی کاربر"
            className="min-w-0 flex-1 bg-transparent outline-none placeholder:text-slate-400"
            placeholder="نام، ایمیل یا شناسه"
            value={searchDraft}
            onChange={(event) => setSearchDraft(event.target.value)}
          />
        </label>
        <button
          type="button"
          onClick={() => void exportCsv()}
          disabled={exporting}
          className="mr-auto inline-flex h-8 items-center gap-1 rounded-lg border border-slate-200 bg-white px-2.5 text-xs text-slate-700 hover:bg-slate-50 disabled:opacity-60"
        >
          {exporting ? (
            <LoaderCircle className="size-3.5 animate-spin" />
          ) : (
            <Download className="size-3.5" />
          )}
          خروجی CSV
        </button>
      </section>

      {!report ? (
        <div
          role="status"
          className="flex items-center gap-2 rounded-xl border border-slate-200 bg-white p-4 text-sm text-slate-500"
        >
          <LoaderCircle className="size-4 animate-spin" /> در حال بارگذاری گزارش اعتبار...
        </div>
      ) : (
        <>
          <section aria-label="شاخص‌های اعتبار" className="grid grid-cols-2 gap-2 xl:grid-cols-4">
            <Kpi
              icon={Coins}
              label="اعتبار باقیماندهٔ کل"
              value={number(totals!.remainingCredits)}
              hint={
                totals!.unlimitedUsers
                  ? `بدون ${number(totals!.unlimitedUsers)} کاربر نامحدود`
                  : "همهٔ کاربران"
              }
            />
            <Kpi
              icon={Wallet}
              label="کاربران بدون اعتبار"
              value={number(totals!.usersWithoutCredit)}
              hint={`${percentOf(totals!.usersWithoutCredit, finiteUsers)} کاربران با اعتبار محدود`}
              tone="text-rose-700"
            />
            <Kpi
              icon={CalendarClock}
              label="منقضی در ۷ روز آینده"
              value={number(totals!.expiringWithin7Days)}
              hint="اعتبار اشتراک و شارژ"
              tone="text-amber-700"
            />
            <Kpi
              icon={Activity}
              label="ورود در ۳۰ روز اخیر"
              value={number(totals!.loggedInWithin30Days)}
              hint={`${percentOf(totals!.loggedInWithin30Days, totals!.users)} کاربران`}
            />
          </section>

          <PlanTable
            report={report}
            selectedPlan={filters.plan}
            onSelect={(code) => setFilter("plan", code)}
          />
        </>
      )}

      <section
        aria-label="کاربران و اعتبار"
        className="min-w-0 rounded-xl border border-slate-200 bg-white"
      >
        <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-3 py-2">
          <h3 className="text-sm font-bold text-slate-900">
            کاربران
            {page && (
              <span className="font-normal text-slate-500"> · {number(page.totalMatches)} نفر</span>
            )}
          </h3>
          <label className="flex items-center gap-1.5 text-xs text-slate-500">
            مرتب‌سازی
            <select
              aria-label="مرتب‌سازی"
              className={selectClass}
              value={filters.sort}
              onChange={(event) => setFilter("sort", event.target.value as AdminCreditSort)}
            >
              {(Object.keys(SORT_LABELS) as AdminCreditSort[]).map((sort) => (
                <option key={sort} value={sort}>
                  {SORT_LABELS[sort]}
                </option>
              ))}
            </select>
          </label>
        </div>

        {listError && (
          <p role="alert" className="m-3 rounded-lg bg-rose-50 p-3 text-sm text-rose-800">
            {listError}
          </p>
        )}
        {loading && !page && (
          <div role="status" className="flex items-center gap-2 p-4 text-sm text-slate-500">
            <LoaderCircle className="size-4 animate-spin" /> در حال بارگذاری کاربران...
          </div>
        )}
        {page && page.items.length === 0 && (
          <p className="p-6 text-center text-sm text-slate-500">کاربری با این فیلترها پیدا نشد.</p>
        )}
        {page && page.items.length > 0 && (
          <div className={loading ? "opacity-60" : undefined}>
            <div className="hidden overflow-x-auto md:block">
              <table className="w-full min-w-[960px] text-right text-xs">
                <thead className="bg-slate-50 text-slate-500">
                  <tr>
                    <SortableHeader label="کاربر" />
                    <SortableHeader label="اشتراک" />
                    <SortableHeader
                      label="اعتبار باقیمانده"
                      sorts={["credit-asc", "credit-desc"]}
                      sort={filters.sort}
                      onSort={(sort) => setFilter("sort", sort)}
                    />
                    <SortableHeader label="تفکیک اعتبار" />
                    <SortableHeader label="نزدیک‌ترین انقضا" />
                    <SortableHeader
                      label="آخرین ورود"
                      sorts={["lastLogin-desc", "lastLogin-asc"]}
                      sort={filters.sort}
                      onSort={(sort) => setFilter("sort", sort)}
                    />
                    <SortableHeader
                      label="آخرین پرسش"
                      sorts={["lastQuestion-desc", "lastQuestion-asc"]}
                      sort={filters.sort}
                      onSort={(sort) => setFilter("sort", sort)}
                    />
                    <SortableHeader
                      label="فعال‌سازی و همگام‌سازی"
                      sorts={["activation-desc"]}
                      sort={filters.sort}
                      onSort={(sort) => setFilter("sort", sort)}
                    />
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {page.items.map((item) => (
                    <tr key={item.userId} className="hover:bg-slate-50/70">
                      <td className="px-3 py-1.5">
                        <UserCell item={item} onOpenUser={onOpenUser} />
                      </td>
                      <td className="px-3 py-1.5 text-slate-700">
                        {planLabel(item.planCode)}
                        {item.planSource && item.planCode !== NO_PLAN && (
                          <span className="text-slate-400">
                            {" "}
                            · {PLAN_SOURCE_LABELS[item.planSource] ?? item.planSource}
                          </span>
                        )}
                        {item.status !== "enabled" && (
                          <span className="mr-1 rounded bg-slate-100 px-1 text-[10px] text-slate-500">
                            {STATUS_LABELS[item.status] ?? item.status}
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-1.5 font-semibold tabular-nums">
                        <CreditValue item={item} />
                      </td>
                      <td className="px-3 py-1.5 tabular-nums text-slate-500">
                        {item.isUnlimited
                          ? "—"
                          : `اشتراک ${number(item.planCredits)} · شارژ ${number(item.topUpCredits)}`}
                      </td>
                      <td className="px-3 py-1.5 text-slate-600">
                        {dateTime(item.nextExpiryUtc, false) ?? "—"}
                      </td>
                      <td className="px-3 py-1.5 text-slate-700">
                        {dateTime(item.lastSuccessfulLoginAtUtc) ?? (
                          <span className="text-slate-400">هرگز</span>
                        )}
                        {item.lastLoginProviderCode && item.lastSuccessfulLoginAtUtc && (
                          <span className="block text-[11px] text-slate-400">
                            {LOGIN_PROVIDER_LABELS[item.lastLoginProviderCode] ??
                              item.lastLoginProviderCode}
                          </span>
                        )}
                      </td>
                      <td className="px-3 py-1.5 text-slate-600">
                        {dateTime(item.lastQuestionAtUtc) ?? "—"}
                      </td>
                      <td className="px-3 py-1.5 text-[11px] text-slate-500">
                        {dateTime(item.planEffectiveFromUtc, false) ?? "—"}
                        {item.lastExternalSyncAtUtc && (
                          <span className="block">
                            همگام‌سازی: {dateTime(item.lastExternalSyncAtUtc)}
                          </span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <ul className="divide-y divide-slate-100 md:hidden" aria-label="کاربران">
              {page.items.map((item) => (
                <li key={item.userId} className="px-3 py-2 text-xs">
                  <div className="flex items-start justify-between gap-2">
                    <UserCell item={item} onOpenUser={onOpenUser} />
                    <span className="font-semibold tabular-nums">
                      <CreditValue item={item} />
                    </span>
                  </div>
                  <div className="mt-1 flex flex-wrap justify-between gap-x-3 text-slate-500">
                    <span>
                      {planLabel(item.planCode)}
                      {item.planSource &&
                        item.planCode !== NO_PLAN &&
                        ` · ${PLAN_SOURCE_LABELS[item.planSource] ?? item.planSource}`}
                    </span>
                    <span>ورود: {dateTime(item.lastSuccessfulLoginAtUtc, false) ?? "هرگز"}</span>
                    <span>پرسش: {dateTime(item.lastQuestionAtUtc, false) ?? "—"}</span>
                  </div>
                </li>
              ))}
            </ul>
          </div>
        )}
        {page && (
          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 px-3 py-2 text-xs text-slate-500">
            <span>صفحه {number(pageIndex + 1)}</span>
            <div className="flex items-center gap-1">
              <select
                aria-label="تعداد در صفحه"
                className={selectClass}
                value={pageSize}
                onChange={(event) => setPageSize(Number(event.target.value))}
              >
                {PAGE_SIZES.map((size) => (
                  <option key={size} value={size}>
                    {number(size)} در صفحه
                  </option>
                ))}
              </select>
              <button
                type="button"
                className="h-8 rounded-lg border border-slate-200 px-2.5 hover:bg-slate-50 disabled:opacity-50"
                disabled={loading || pageIndex === 0}
                onClick={previous}
              >
                قبلی
              </button>
              <button
                type="button"
                className="h-8 rounded-lg border border-slate-200 px-2.5 hover:bg-slate-50 disabled:opacity-50"
                disabled={loading || !page.hasMore}
                onClick={next}
              >
                بعدی
              </button>
            </div>
          </div>
        )}
      </section>
      <p className="flex items-start gap-1 text-[11px] text-slate-500">
        <Info className="mt-0.5 size-3 shrink-0" aria-hidden />
        «آخرین ورود» زمان آخرین ورود با رمز، کد یا از تحلیل‌اپ است و تمدید خودکار نشست آن را جابه‌جا
        نمی‌کند؛ برای فعالیت واقعی «آخرین پرسش» را ببینید. اعتبار باقیمانده همان اعتبار قابل‌خرج
        کاربر است (بدون اعتبار رزروشده و منقضی‌شده).
      </p>
    </div>
  );
}

function PlanTable({
  report,
  selectedPlan,
  onSelect,
}: {
  report: AdminCreditReport;
  selectedPlan: string;
  onSelect: (code: string) => void;
}) {
  const credit = (value: number | null, unlimited: boolean) =>
    unlimited ? <Unlimited /> : value === null ? "—" : number(value);
  const totals = report.totals;
  return (
    <section
      aria-label="اعتبار به تفکیک اشتراک"
      className="min-w-0 rounded-xl border border-slate-200 bg-white"
    >
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-3 py-2">
        <h3 className="text-sm font-bold text-slate-900">اعتبار باقیمانده به تفکیک اشتراک</h3>
        <div className="flex flex-wrap items-center gap-2 text-[11px] text-slate-500" aria-hidden>
          {BUCKETS.map((bucket) => (
            <span key={bucket.key} className="inline-flex items-center gap-1">
              <span className={`size-2 rounded-sm ${bucket.color}`} />
              {bucket.label}
            </span>
          ))}
        </div>
      </div>
      <div className="hidden overflow-x-auto md:block">
        <table className="w-full min-w-[900px] text-right text-xs">
          <thead className="bg-slate-50 text-slate-500">
            <tr>
              {[
                "اشتراک",
                "کاربران",
                "منبع",
                "اعتبار باقیماندهٔ کل",
                "میانگین",
                "میانه",
                "بدون اعتبار",
                "منقضی در ۷ روز",
                "ورود در ۳۰ روز",
                "توزیع اعتبار",
              ].map((header) => (
                <th key={header} className="px-3 py-2 font-medium">
                  {header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 tabular-nums">
            {report.plans.map((row) => (
              <tr
                key={row.planCode}
                className={
                  selectedPlan === row.planCode ? "bg-emerald-50/70" : "hover:bg-slate-50/70"
                }
              >
                <td className="px-3 py-2">
                  <button
                    type="button"
                    className="font-semibold text-slate-900 underline-offset-4 hover:underline"
                    aria-pressed={selectedPlan === row.planCode}
                    onClick={() => onSelect(selectedPlan === row.planCode ? "" : row.planCode)}
                  >
                    {planLabel(row.planCode, row.planName)}
                  </button>
                </td>
                <td className="px-3 py-2">{number(row.users)}</td>
                <td className="px-3 py-2 text-slate-500">
                  {row.planCode === NO_PLAN
                    ? "—"
                    : `تحلیل‌اپ ${number(row.tahlilAppUsers)} · دستی ${number(row.manualUsers)}`}
                </td>
                <td className="px-3 py-2 font-semibold">
                  {credit(row.remainingCredits, row.isUnlimited)}
                </td>
                <td className="px-3 py-2">{credit(row.averageCredits, row.isUnlimited)}</td>
                <td className="px-3 py-2">{credit(row.medianCredits, row.isUnlimited)}</td>
                <td className="px-3 py-2 text-rose-700">
                  {row.isUnlimited ? "—" : number(row.usersWithoutCredit)}
                </td>
                <td className="px-3 py-2 text-amber-700">
                  {row.isUnlimited ? "—" : number(row.expiringWithin7Days)}
                </td>
                <td className="px-3 py-2">{number(row.loggedInWithin30Days)}</td>
                <td className="w-48 px-3 py-2">
                  {row.isUnlimited ? (
                    <span className="text-[11px] text-slate-400">نامحدود</span>
                  ) : (
                    <BucketBar buckets={row.buckets} />
                  )}
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot className="border-t border-slate-200 bg-slate-50 font-semibold tabular-nums">
            <tr>
              <td className="px-3 py-2">جمع</td>
              <td className="px-3 py-2">{number(totals.users)}</td>
              <td className="px-3 py-2 text-slate-500">
                تحلیل‌اپ {number(totals.tahlilAppUsers)} · دستی {number(totals.manualUsers)}
              </td>
              <td className="px-3 py-2">{number(totals.remainingCredits)}</td>
              <td className="px-3 py-2">{credit(totals.averageCredits, false)}</td>
              <td className="px-3 py-2">{credit(totals.medianCredits, false)}</td>
              <td className="px-3 py-2 text-rose-700">{number(totals.usersWithoutCredit)}</td>
              <td className="px-3 py-2 text-amber-700">{number(totals.expiringWithin7Days)}</td>
              <td className="px-3 py-2">{number(totals.loggedInWithin30Days)}</td>
              <td className="px-3 py-2">
                <BucketBar buckets={totals.buckets} />
              </td>
            </tr>
          </tfoot>
        </table>
      </div>
      <ul className="divide-y divide-slate-100 md:hidden">
        {report.plans.map((row) => (
          <li key={row.planCode}>
            <button
              type="button"
              aria-pressed={selectedPlan === row.planCode}
              onClick={() => onSelect(selectedPlan === row.planCode ? "" : row.planCode)}
              className={`block w-full px-3 py-2 text-right text-xs ${selectedPlan === row.planCode ? "bg-emerald-50/70" : ""}`}
            >
              <span className="flex justify-between">
                <span className="font-semibold text-slate-900">
                  {planLabel(row.planCode, row.planName)}
                </span>
                <span className="text-slate-500">{number(row.users)} کاربر</span>
              </span>
              <span className="mt-1 flex justify-between text-slate-600">
                <span>کل {credit(row.remainingCredits, row.isUnlimited)}</span>
                <span>میانه {credit(row.medianCredits, row.isUnlimited)}</span>
                {!row.isUnlimited && (
                  <span className="text-rose-700">صفر: {number(row.usersWithoutCredit)}</span>
                )}
              </span>
              {!row.isUnlimited && <BucketBar buckets={row.buckets} />}
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}

function BucketBar({ buckets }: { buckets: AdminCreditBuckets }) {
  const total = buckets.zero + buckets.low + buckets.medium + buckets.high;
  if (total === 0) return <span className="text-[11px] text-slate-400">—</span>;
  const title = BUCKETS.map((bucket) => `${bucket.label}: ${number(buckets[bucket.key])}`).join(
    "، ",
  );
  return (
    <div
      className="mt-1 flex h-2 overflow-hidden rounded-full bg-slate-100"
      role="img"
      aria-label={title}
      title={title}
    >
      {BUCKETS.map((bucket) =>
        buckets[bucket.key] > 0 ? (
          <div
            key={bucket.key}
            className={bucket.color}
            style={{ width: `${(buckets[bucket.key] / total) * 100}%` }}
          />
        ) : null,
      )}
    </div>
  );
}

function Unlimited() {
  return <span className="rounded bg-violet-50 px-1.5 text-violet-700">نامحدود</span>;
}

function CreditValue({ item }: { item: AdminCreditUserItem }) {
  if (item.isUnlimited) return <Unlimited />;
  if (item.remainingCredits === null) return <span className="text-slate-400">—</span>;
  return (
    <span className={item.remainingCredits <= 0 ? "text-rose-700" : "text-slate-900"}>
      {number(item.remainingCredits)}
    </span>
  );
}

function UserCell({
  item,
  onOpenUser,
}: {
  item: AdminCreditUserItem;
  onOpenUser?: OpenCreditUser;
}) {
  const name = item.displayName || "نام ثبت نشده";
  return (
    <div className="min-w-0">
      {onOpenUser ? (
        <button
          type="button"
          className="block max-w-56 truncate text-right font-medium text-slate-800 underline-offset-4 hover:underline"
          onClick={(event) =>
            onOpenUser(
              { userId: item.userId, displayName: item.displayName, email: item.email },
              event.currentTarget,
            )
          }
        >
          {name}
        </button>
      ) : (
        <span className="block max-w-56 truncate font-medium text-slate-800">{name}</span>
      )}
      <span
        dir={item.email ? "ltr" : "rtl"}
        className={`block max-w-56 truncate text-[11px] text-slate-400 ${item.email ? "text-left" : ""}`}
      >
        {item.email || `شناسه ${item.userId.slice(0, 8)}`}
      </span>
    </div>
  );
}

function SortableHeader({
  label,
  sorts,
  sort,
  onSort,
}: {
  label: string;
  sorts?: AdminCreditSort[];
  sort?: AdminCreditSort;
  onSort?: (sort: AdminCreditSort) => void;
}) {
  if (!sorts || !onSort) return <th className="px-3 py-2 font-medium">{label}</th>;
  const activeIndex = sort ? sorts.indexOf(sort) : -1;
  const nextSort = sorts[(activeIndex + 1) % sorts.length];
  const ascending = activeIndex >= 0 && sorts[activeIndex].endsWith("-asc");
  return (
    <th
      className="px-3 py-2 font-medium"
      aria-sort={activeIndex < 0 ? "none" : ascending ? "ascending" : "descending"}
    >
      <button
        type="button"
        onClick={() => onSort(nextSort)}
        className={`inline-flex items-center gap-1 hover:text-slate-900 ${activeIndex >= 0 ? "text-slate-900" : ""}`}
      >
        {label}
        {activeIndex >= 0 &&
          (ascending ? <ArrowUp className="size-3" /> : <ArrowDown className="size-3" />)}
      </button>
    </th>
  );
}

function Kpi({
  icon: Icon,
  label,
  value,
  hint,
  tone,
}: {
  icon: typeof Coins;
  label: string;
  value: string;
  hint: string;
  tone?: string;
}) {
  return (
    <div className="rounded-xl border border-slate-200 bg-white p-3">
      <div className="flex items-center justify-between gap-2 text-xs text-slate-500">
        {label}
        <Icon className="size-4 text-slate-400" aria-hidden />
      </div>
      <p className="mt-1 text-xl font-bold tabular-nums text-slate-900">{value}</p>
      <p className={`text-[11px] ${tone ?? "text-slate-500"}`}>{hint}</p>
    </div>
  );
}
