import { Link } from "@tanstack/react-router";
import { useEffect, useId, useState } from "react";
import {
  Activity,
  Archive,
  ChevronLeft,
  Database,
  FileSpreadsheet,
  GitCompare,
  LayoutGrid,
  Plug,
  RadioTower,
  RotateCcw,
  Upload,
  Waves,
  type LucideIcon,
} from "lucide-react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import {
  adminApi,
  type FundPortfolioReport,
  type FundPortfolioReview,
  type FundPortfolioRun,
} from "@/integrations/financial-copilot/admin-client";
import { faNumber, fundMappingTypeLabel, triggerLabel, type OpsTone } from "./data-ops-labels";
import {
  ActionButton,
  DateTimeText,
  Notice,
  PageHeader,
  RunStatusBadge,
  SectionCard,
  StatTile,
  ToneBadge,
} from "./data-ops-ui";

// Change 055 data-operations-redesign: overview of the data sources and the fund-portfolio import block (OQ-320:
// restyled only — same calls, same confirmation before reprocessing, same decision JSON before resolving a review).

type SourceCard = {
  title: string;
  vendor: string;
  source: string;
  mode: string;
  description: string;
  to: string;
  icon: LucideIcon;
  badge: { label: string; tone: OpsTone };
};

const sources: SourceCard[] = [
  {
    title: "آرشیو نواوران امین",
    vendor: "NoavaranAmin",
    source: "NoavaranArchiveSql",
    mode: "ArchiveOneTime",
    description:
      "تصویر ثابت SQL از CodalDB؛ یک‌بار وارد، اعتبارسنجی و قفل می‌شود و زمان‌بندی ندارد.",
    to: "/admin/data/archive",
    icon: Archive,
    badge: { label: "آرشیو", tone: "info" },
  },
  {
    title: "رابط فعلی نواوران",
    vendor: "NoavaranAmin",
    source: "NoavaranCurrentApi",
    mode: "CurrentIncremental",
    description: "همگام‌سازی افزایشی دوره‌ای از سال ۱۴۰۳ به بعد از راه رابط نواوران.",
    to: "/admin/data/noavaran",
    icon: Plug,
    badge: { label: "فعال", tone: "success" },
  },
  {
    title: "CyclicalWaves v2",
    vendor: "CyclicalWaves",
    source: "CyclicalWavesV2",
    mode: "IndependentProvider",
    description:
      "ارائه‌دهندهٔ مستقل داده‌های مالی: کاتالوگ نمادها، اسکرینر، صورت‌های سود و زیان، تحلیل جامع، گیج و قیمت تعادلی.",
    to: "/admin/data/cyclicalwaves-v2",
    icon: Waves,
    badge: { label: "فعال", tone: "success" },
  },
  {
    title: "پل StockMarketDB",
    vendor: "Tsetmc",
    source: "StockMarketDb",
    mode: "MigrationBridge",
    description:
      "داده‌های معاملات بازار از پل فقط‌خواندنی SQL Server. تا آمدن رابط مستقیم TSETMC منبع مرجع داده‌های بازار است.",
    to: "/admin/data/stockmarket",
    icon: Database,
    badge: { label: "موقت", tone: "warning" },
  },
  {
    title: "CyclicalWaves قدیمی",
    vendor: "CyclicalWaves",
    source: "CyclicalWavesApi",
    mode: "ExternalSnapshot",
    description:
      "مسیر قدیمی دریافت تصویر کامل CyclicalWaves؛ متوقف شده و CyclicalWaves v2 جای آن را گرفته است.",
    to: "/admin/data/noavaran",
    icon: Waves,
    badge: { label: "متوقف", tone: "neutral" },
  },
  {
    title: "رابط مستقیم TSETMC",
    vendor: "Tsetmc",
    source: "TsetmcWebService",
    mode: "CurrentIncremental",
    description: "دریافت مستقیم از وب‌سرویس TSETMC؛ هنوز راه‌اندازی نشده است.",
    to: "/admin/data/stockmarket",
    icon: RadioTower,
    badge: { label: "برنامه‌ریزی‌شده", tone: "neutral" },
  },
];

const monitorLinks = [
  {
    title: "پایش زنده",
    description: "فعالیت لحظه‌ای همگام‌سازی همهٔ منابع.",
    to: "/admin/data/monitor",
    icon: Activity,
  },
  {
    title: "تطبیق داده‌ها",
    description: "پوشش منابع، تعارض‌ها، دادهٔ کهنه و دوره‌های ناقص.",
    to: "/admin/data/reconciliation",
    icon: GitCompare,
  },
] as const;

type FundHealth = {
  sourceAvailable: boolean;
  sourceReason: string | null;
  totalRuns: number;
  queuedItems: number;
  retryableItems: number;
  pendingReviews: number;
  lastRunAtUtc: string | null;
};

const fieldClass =
  "h-9 rounded-lg border border-slate-200 bg-white px-3 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20";

function ListPanel({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-200/80">
      <h3 className="border-b border-slate-100 px-4 py-2.5 text-xs font-bold text-slate-700">
        {title}
      </h3>
      <ul className="max-h-72 divide-y divide-slate-100 overflow-y-auto">{children}</ul>
    </div>
  );
}

function EmptyRow({ children }: { children: React.ReactNode }) {
  return <li className="px-4 py-6 text-center text-xs text-slate-500">{children}</li>;
}

/** Asks for the decision JSON before resolving a mapping review (was `window.prompt`). */
function ReviewDecisionDialog({
  review,
  approve,
  onClose,
  onSubmit,
}: {
  review: FundPortfolioReview | null;
  approve: boolean;
  onClose: () => void;
  onSubmit: (review: FundPortfolioReview, approve: boolean, resolution: string) => void;
}) {
  const [value, setValue] = useState("{}");
  const fieldId = useId();
  useEffect(() => {
    if (review) setValue(review.resolutionJson ?? "{}");
  }, [review]);

  return (
    <AlertDialog open={review !== null} onOpenChange={(open) => !open && onClose()}>
      <AlertDialogContent dir="rtl" className="light scheme-light text-right text-slate-900">
        <AlertDialogHeader className="text-right sm:text-right">
          <AlertDialogTitle>{approve ? "تأیید نگاشت" : "رد نگاشت"}</AlertDialogTitle>
          <AlertDialogDescription className="leading-6">
            {review ? `${fundMappingTypeLabel(review.mappingType)} · ${review.rawValue}` : ""}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <div>
          <label htmlFor={fieldId} className="mb-1.5 block text-xs font-medium text-slate-700">
            JSON تصمیم
          </label>
          <textarea
            id={fieldId}
            dir="ltr"
            rows={6}
            value={value}
            onChange={(event) => setValue(event.target.value)}
            className="w-full rounded-lg border border-slate-200 bg-white p-3 text-left font-mono text-xs text-slate-900 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20"
          />
        </div>
        <AlertDialogFooter className="gap-2 sm:justify-start sm:space-x-0">
          <AlertDialogAction
            className={approve ? "" : "bg-rose-600 text-white hover:bg-rose-700"}
            onClick={() => review && onSubmit(review, approve, value)}
          >
            {approve ? "تأیید" : "رد"}
          </AlertDialogAction>
          <AlertDialogCancel>انصراف</AlertDialogCancel>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

export function DataManagementOverviewPage() {
  const [file, setFile] = useState<File | null>(null);
  const [fundName, setFundName] = useState("");
  const [runs, setRuns] = useState<FundPortfolioRun[]>([]);
  const [reports, setReports] = useState<FundPortfolioReport[]>([]);
  const [reviews, setReviews] = useState<FundPortfolioReview[]>([]);
  const [sourceStatus, setSourceStatus] = useState<{
    available: boolean;
    unavailableReason: string | null;
  } | null>(null);
  const [health, setHealth] = useState<FundHealth | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [decision, setDecision] = useState<{
    review: FundPortfolioReview;
    approve: boolean;
  } | null>(null);
  const [fileInputKey, setFileInputKey] = useState(0);
  const fileId = useId();
  const fundNameId = useId();

  const refresh = () =>
    Promise.all([
      adminApi.fundPortfolioRuns(),
      adminApi.fundPortfolioReports(),
      adminApi.fundPortfolioReviews(),
      adminApi.fundPortfolioSourceStatus(),
      adminApi.fundPortfolioHealth(),
    ])
      .then(([runPage, reportPage, reviewPage, status, healthPage]) => {
        setRuns(runPage.items);
        setReports(reportPage.items);
        setReviews(reviewPage.items);
        setSourceStatus(status);
        setHealth(healthPage);
      })
      .catch((error) =>
        setMessage(
          error instanceof Error ? error.message : "بارگذاری عملیات پرتفوی صندوق ناموفق بود.",
        ),
      );
  useEffect(() => {
    void refresh();
  }, []);

  const upload = async () => {
    if (!file) return;
    try {
      const result = await adminApi.fundPortfolioUpload(file, fundName || undefined);
      setMessage(`اجرای ${result.runId} با ${faNumber(result.itemCount)} مورد در صف قرار گرفت.`);
      setFile(null);
      setFileInputKey((key) => key + 1);
      await refresh();
    } catch (error) {
      setMessage(error instanceof Error ? error.message : "آپلود ناموفق بود.");
    }
  };
  const reprocess = async (report: FundPortfolioReport) => {
    await adminApi.fundPortfolioReprocess(report.reportId);
    setMessage(`پردازش مجدد ${report.reportId} در صف قرار گرفت.`);
    await refresh();
  };
  const resolve = async (review: FundPortfolioReview, approve: boolean, resolution: string) => {
    setDecision(null);
    await adminApi.fundPortfolioResolveReview(review, approve, resolution);
    await refresh();
  };

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={LayoutGrid}
        title="عملیات داده"
        description="ورود آرشیوها، همگام‌سازی رابط‌های فعلی، منابع دادهٔ بازار، ورود دستی و پایش زنده."
      />

      <section aria-labelledby="data-sources-heading" className="space-y-3">
        <h2 id="data-sources-heading" className="text-sm font-bold text-slate-900">
          منابع داده
        </h2>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
          {sources.map(({ title, vendor, source, mode, description, to, icon: Icon, badge }) => (
            <Link
              key={source}
              to={to}
              className="group flex flex-col gap-3 rounded-2xl border border-slate-200/90 bg-white p-4 shadow-sm shadow-slate-900/[0.02] transition-colors hover:border-emerald-300 hover:bg-emerald-50/30 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/40"
            >
              <div className="flex items-start justify-between gap-2">
                <div className="flex size-9 items-center justify-center rounded-xl bg-slate-100 text-slate-600 group-hover:bg-emerald-100 group-hover:text-emerald-700">
                  <Icon aria-hidden="true" className="size-[18px]" />
                </div>
                <ToneBadge tone={badge.tone}>{badge.label}</ToneBadge>
              </div>
              <div className="flex-1">
                <h3 className="text-sm font-bold text-slate-900">{title}</h3>
                <p className="mt-1 line-clamp-2 text-xs leading-5 text-slate-500">{description}</p>
              </div>
              <div className="flex items-end justify-between gap-2">
                <p
                  dir="ltr"
                  title={`${vendor} / ${source} / ${mode}`}
                  className="truncate font-mono text-[10px] text-slate-400"
                >
                  {source} · {mode}
                </p>
                <span className="flex shrink-0 items-center gap-0.5 text-xs font-medium text-emerald-700 opacity-0 transition-opacity group-hover:opacity-100 group-focus-visible:opacity-100">
                  مشاهده <ChevronLeft aria-hidden="true" className="size-3.5" />
                </span>
              </div>
            </Link>
          ))}
        </div>
      </section>

      <SectionCard
        title="ورود اطلاعات پرتفوی صندوق"
        description="بارگذاری فایل‌های تأییدشده، پایش اجراها، بررسی نگاشت‌ها و پردازش مجدد گزارش‌ها."
        actions={
          <ToneBadge
            tone={sourceStatus ? (sourceStatus.available ? "success" : "warning") : "neutral"}
          >
            {sourceStatus?.available
              ? "رابط منبع آماده است"
              : (sourceStatus?.unavailableReason ?? "در حال بررسی رابط منبع")}
          </ToneBadge>
        }
      >
        <div className="space-y-4">
          {health && (
            <div className="grid grid-cols-2 gap-3 md:grid-cols-5">
              <StatTile
                label="اجراها"
                value={faNumber(health.totalRuns)}
                hint={
                  health.lastRunAtUtc ? (
                    <>
                      آخرین: <DateTimeText value={health.lastRunAtUtc} />
                    </>
                  ) : undefined
                }
              />
              <StatTile label="در صف" tone="info" value={faNumber(health.queuedItems)} />
              <StatTile
                label="قابل تکرار"
                tone={health.retryableItems > 0 ? "warning" : "neutral"}
                value={faNumber(health.retryableItems)}
              />
              <StatTile
                label="بررسی‌های در انتظار"
                tone={health.pendingReviews > 0 ? "warning" : "neutral"}
                value={faNumber(health.pendingReviews)}
              />
              <StatTile
                label="منبع"
                tone={health.sourceAvailable ? "success" : "danger"}
                value={health.sourceAvailable ? "آماده" : "در دسترس نیست"}
                hint={health.sourceReason ?? undefined}
              />
            </div>
          )}

          <div className="flex flex-wrap items-end gap-3 rounded-xl border border-slate-200/80 bg-slate-50/60 p-4">
            <div className="min-w-0">
              <p className="mb-1.5 text-xs font-medium text-slate-700">فایل اکسل گزارش</p>
              {/* The native control shows the browser's own (often English) text; a Persian label stands in for it. */}
              <div className="relative flex items-center gap-2">
                <input
                  key={fileInputKey}
                  id={fileId}
                  type="file"
                  accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                  onChange={(event) => setFile(event.target.files?.[0] ?? null)}
                  className="peer sr-only"
                />
                <label
                  htmlFor={fileId}
                  className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-lg border border-slate-200 bg-white px-3 text-sm font-medium text-slate-700 hover:bg-slate-50 peer-focus-visible:ring-2 peer-focus-visible:ring-emerald-500/40"
                >
                  <FileSpreadsheet aria-hidden="true" className="size-4 text-slate-500" />
                  انتخاب فایل
                </label>
                <span
                  dir={file ? "ltr" : undefined}
                  className="max-w-48 truncate text-xs text-slate-500"
                  title={file?.name}
                >
                  {file ? file.name : "فایلی انتخاب نشده"}
                </span>
              </div>
            </div>
            <div>
              <label
                htmlFor={fundNameId}
                className="mb-1.5 block text-xs font-medium text-slate-700"
              >
                نام صندوق (اختیاری)
              </label>
              <input
                id={fundNameId}
                value={fundName}
                onChange={(event) => setFundName(event.target.value)}
                placeholder="برای کمک به شناسایی صندوق"
                className={`${fieldClass} w-60`}
              />
            </div>
            <Button
              type="button"
              size="sm"
              disabled={!file}
              onClick={() => void upload()}
              className="h-9 rounded-lg"
            >
              <Upload aria-hidden="true" className="size-4" />
              قرار دادن در صف آپلود
            </Button>
          </div>

          {message && <Notice tone="info">{message}</Notice>}

          <div className="grid grid-cols-1 gap-4 xl:grid-cols-3">
            <ListPanel title="اجراهای اخیر">
              {runs.map((run) => (
                <li
                  key={run.id}
                  className="flex items-center justify-between gap-3 px-4 py-2.5 text-xs"
                >
                  <span className="flex min-w-0 items-center gap-2">
                    <RunStatusBadge status={run.status} />
                    <span className="truncate text-slate-600" title={run.triggerType}>
                      {triggerLabel(run.triggerType)}
                    </span>
                  </span>
                  <span className="shrink-0 tabular-nums text-slate-600">
                    {faNumber(run.importedCount)} از {faNumber(run.discoveredCount)} وارد شد
                  </span>
                </li>
              ))}
              {runs.length === 0 && <EmptyRow>اجرایی یافت نشد.</EmptyRow>}
            </ListPanel>

            <ListPanel title="گزارش‌ها و خطاها">
              {reports.map((report) => (
                <li
                  key={report.reportId}
                  className="flex items-center justify-between gap-2 px-4 py-2 text-xs"
                >
                  <span className="min-w-0">
                    <span className="flex items-center gap-1.5">
                      <FileSpreadsheet
                        aria-hidden="true"
                        className="size-3.5 shrink-0 text-slate-400"
                      />
                      <span
                        dir="ltr"
                        className="truncate font-medium text-slate-800"
                        title={report.originalFileName}
                      >
                        {report.originalFileName}
                      </span>
                    </span>
                    <span className="mt-1 flex items-center gap-2">
                      <RunStatusBadge status={report.parseStatus} />
                      <span className={report.issueCount > 0 ? "text-rose-700" : "text-slate-500"}>
                        {faNumber(report.issueCount)} خطا
                      </span>
                    </span>
                  </span>
                  <ActionButton
                    variant="ghost"
                    icon={RotateCcw}
                    confirm={{
                      title: "پردازش مجدد گزارش؟",
                      description: `گزارش «${report.originalFileName}» دوباره خوانده و پردازش می‌شود.`,
                      confirmLabel: "بله، پردازش مجدد",
                    }}
                    onRun={() => void reprocess(report)}
                  >
                    پردازش مجدد
                  </ActionButton>
                </li>
              ))}
              {reports.length === 0 && <EmptyRow>گزارشی یافت نشد.</EmptyRow>}
            </ListPanel>

            <ListPanel title="بررسی نگاشت‌های در انتظار">
              {reviews.map((review) => (
                <li
                  key={review.id}
                  className="flex items-center justify-between gap-2 px-4 py-2 text-xs"
                >
                  <span className="min-w-0">
                    <span className="block font-medium text-slate-800" title={review.mappingType}>
                      {fundMappingTypeLabel(review.mappingType)}
                    </span>
                    <span className="mt-0.5 block truncate text-slate-500" title={review.rawValue}>
                      {review.rawValue}
                    </span>
                  </span>
                  <span className="flex shrink-0 gap-1">
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      className="h-8 rounded-lg px-2.5 text-xs text-emerald-700 hover:bg-emerald-50"
                      onClick={() => setDecision({ review, approve: true })}
                    >
                      تأیید
                    </Button>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      className="h-8 rounded-lg px-2.5 text-xs text-rose-700 hover:bg-rose-50"
                      onClick={() => setDecision({ review, approve: false })}
                    >
                      رد
                    </Button>
                  </span>
                </li>
              ))}
              {reviews.length === 0 && <EmptyRow>نگاشت در انتظاری وجود ندارد.</EmptyRow>}
            </ListPanel>
          </div>
        </div>
      </SectionCard>

      <section aria-labelledby="data-monitor-heading" className="space-y-3">
        <h2 id="data-monitor-heading" className="text-sm font-bold text-slate-900">
          پایش
        </h2>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          {monitorLinks.map(({ title, description, to, icon: Icon }) => (
            <Link
              key={to}
              to={to}
              className="group flex items-center gap-4 rounded-2xl border border-slate-200/90 bg-white p-4 shadow-sm shadow-slate-900/[0.02] transition-colors hover:border-emerald-300 hover:bg-emerald-50/30 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/40"
            >
              <div className="flex size-10 items-center justify-center rounded-xl bg-emerald-50 text-emerald-700">
                <Icon aria-hidden="true" className="size-5" />
              </div>
              <div className="flex-1">
                <h3 className="text-sm font-bold text-slate-900">{title}</h3>
                <p className="mt-0.5 text-xs text-slate-500">{description}</p>
              </div>
              <ChevronLeft
                aria-hidden="true"
                className="size-4 text-slate-400 group-hover:text-emerald-700"
              />
            </Link>
          ))}
        </div>
      </section>

      <ReviewDecisionDialog
        review={decision?.review ?? null}
        approve={decision?.approve ?? true}
        onClose={() => setDecision(null)}
        onSubmit={(review, approve, resolution) => void resolve(review, approve, resolution)}
      />
    </div>
  );
}
