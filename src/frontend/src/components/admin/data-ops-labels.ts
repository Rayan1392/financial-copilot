import { formatDisclosureReceiptDate } from "@/lib/format/disclosure";

// Change 055 data-operations-redesign: Persian names for the codes the data pages receive from the API
// (OQ-319, accepted 2026-12-02). A code without a confirmed name is shown as the code; the raw code always goes in a
// tooltip so operators can still search logs for it.

export type OpsTone = "success" | "danger" | "warning" | "running" | "info" | "neutral";

type Label = { label: string; tone: OpsTone };

// Values of CyclicalWavesV2SyncRunStatus, ArchiveImportRunStatus, DataSyncRunStatus, FundamentalIndexCatchUpRunStatus
// and NadpcoScheduledSyncRunStatus (backend Application/FinancialData), and the monthly-activity backfill batch and
// month statuses (MonthlyActivityBackfillCoordinator, MonthlyActivityBackfillOutboxRelay).
const runStatuses: Record<string, Label> = {
  Succeeded: { label: "موفق", tone: "success" },
  Completed: { label: "انجام شد", tone: "success" },
  Failed: { label: "ناموفق", tone: "danger" },
  CompletedWithErrors: { label: "پایان با خطا", tone: "warning" },
  PartiallySucceeded: { label: "پایان با خطا", tone: "warning" },
  TimedOut: { label: "پایان مهلت", tone: "danger" },
  Running: { label: "در حال اجرا", tone: "running" },
  Requested: { label: "درخواست شد", tone: "info" },
  Queued: { label: "در صف", tone: "info" },
  Pending: { label: "در انتظار", tone: "neutral" },
  Retryable: { label: "قابل تکرار", tone: "warning" },
  Cancelled: { label: "لغو شد", tone: "neutral" },
  Missed: { label: "نوبت از دست رفت", tone: "warning" },
  SkippedAlreadyRunning: { label: "رد شد (هم‌زمان)", tone: "neutral" },
  SkippedDisabled: { label: "رد شد (غیرفعال)", tone: "neutral" },
  RejectedFrozen: { label: "رد شد (آرشیو قفل)", tone: "neutral" },
  HungRecovered: { label: "گیر کرده بود؛ بسته شد", tone: "warning" },
  Started: { label: "شروع شد", tone: "running" },
  InProgress: { label: "در حال اجرا", tone: "running" },
  Publishing: { label: "در حال ارسال به صف", tone: "running" },
  PublishFailed: { label: "ارسال به صف ناموفق", tone: "danger" },
  NothingToEnqueue: { label: "کاری برای انجام نبود", tone: "neutral" },
  CompletedWithRetryables: { label: "پایان؛ بخشی بعداً تکرار می‌شود", tone: "warning" },
  CompletedWithFailures: { label: "پایان با شکست", tone: "danger" },
  NoDataYet: { label: "هنوز داده‌ای منتشر نشده", tone: "neutral" },
  // FundPortfolioParseStatus and FundPortfolioMappingReviewStatus.
  Parsing: { label: "در حال خواندن", tone: "running" },
  PartiallyParsed: { label: "بخشی خوانده شد", tone: "warning" },
  Parsed: { label: "خوانده شد", tone: "success" },
  NeedsReview: { label: "نیاز به بررسی", tone: "warning" },
  Superseded: { label: "جایگزین شد", tone: "neutral" },
  Approved: { label: "تأیید شد", tone: "success" },
  Rejected: { label: "رد شد", tone: "neutral" },
  // ShareholderSyncStatus (Feature 181).
  Aborted: { label: "متوقف شد (خطاهای پیاپی)", tone: "danger" },
  Abandoned: { label: "نیمه‌کاره رها شد", tone: "warning" },
  NoNewData: { label: "دادهٔ تازه‌ای نبود", tone: "neutral" },
  CheckFailed: { label: "بررسی دادهٔ تازه ناموفق", tone: "warning" },
  // Change 181 «partial-publication» (BUG-126).
  Settling: { label: "در انتظار تکمیل انتشار", tone: "neutral" },
};

const triggers: Record<string, string> = {
  Scheduled: "زمان‌بندی‌شده",
  Automatic: "خودکار",
  Manual: "دستی",
  Admin: "دستی (ادمین)",
  StartupCatchUp: "جبران پس از راه‌اندازی",
  CodalAnnouncement: "اطلاعیهٔ کدال",
  MissedRecovery: "جبران نوبت ازدست‌رفته",
  DataAdmin: "دستی (ادمین)",
  Worker: "پردازشگر پس‌زمینه",
  // FundPortfolioImportTriggerType.
  ManualUpload: "بارگذاری دستی",
  BulkBackfill: "تکمیل گروهی",
  ScheduledDiscovery: "یافتن زمان‌بندی‌شده",
  Reprocess: "پردازش دوباره",
  // ShareholderSyncTrigger, change 181 «partial-publication» (BUG-126).
  Verify: "بازخوانی صبح",
  Repair: "اصلاح جلسه‌ها",
};

// FundPortfolioMappingReviewType (Application/FinancialData/FundPortfolio/FundPortfolioImportContracts.cs).
const fundMappingTypes: Record<string, string> = {
  AmbiguousFundIdentity: "صندوق نامشخص",
  UnresolvedSecurity: "اوراق ناشناخته",
  UnknownSheet: "برگهٔ ناشناخته",
  HeaderLayoutMismatch: "سرستون‌های نامنطبق",
  InvalidDate: "تاریخ نامعتبر",
  UnitAmbiguity: "واحد نامشخص",
  ReportPeriodConflict: "تعارض دورهٔ گزارش",
  ReconciliationFailure: "جمع‌ها نمی‌خوانند",
  SecurityNameMapping: "نگاشت نام اوراق",
};

// CyclicalWavesV2SyncScope; the names are the page's own action buttons for the same scope.
const cyclicalWavesScopes: Record<string, string> = {
  Catalog: "کاتالوگ نمادها",
  Ticker: "یک نماد",
  Screener: "اسکرینر مالی",
  IncomeStatements: "صورت‌های سود و زیان",
  Analysis: "تحلیل جامع",
  GaugeCatalog: "کاتالوگ گیج‌ها",
  GaugeDetails: "جزئیات گیج‌ها",
  EquilibriumCatalog: "کاتالوگ قیمت تعادلی",
  EquilibriumDetails: "بازه‌های قیمت تعادلی",
  TickerGaugeEquilibrium: "گیج و قیمت تعادلی نماد",
  Full: "همگام‌سازی کامل",
};

// ArchiveImportAction and ArchiveImportDataset (Application/FinancialData/Ingestion/ArchiveImportContracts.cs).
const archiveActions: Record<string, string> = {
  DryRun: "اجرای آزمایشی",
  Import: "ورود",
  Validate: "اعتبارسنجی",
  Freeze: "قفل کردن",
  ReImport: "ورود دوباره",
};

const archiveDatasets: Record<string, string> = {
  Companies: "شرکت‌ها",
  FinancialStatements: "صورت‌های مالی",
  MonthlyActivity: "فعالیت ماهانه",
  FinancialRatios: "نسبت‌های مالی",
  DerivedMetrics: "شاخص‌های محاسبه‌شده",
};

const analysisModes: Record<string, string> = { incremental: "افزایشی", full: "کامل" };

export function runStatusLabel(code: string | null | undefined): Label & { code: string } {
  const key = code ?? "";
  return { code: key, ...(runStatuses[key] ?? { label: key || "—", tone: "neutral" }) };
}

export function triggerLabel(code: string | null | undefined) {
  return code ? (triggers[code] ?? code) : "—";
}

export function cyclicalWavesScopeLabel(scope: string, analysisMode?: string | null) {
  const label = cyclicalWavesScopes[scope] ?? scope;
  return analysisMode ? `${label} (${analysisModes[analysisMode] ?? analysisMode})` : label;
}

export function fundMappingTypeLabel(code: string) {
  return fundMappingTypes[code] ?? code;
}

export function archiveActionLabel(code: string) {
  return archiveActions[code] ?? code;
}

export function archiveDatasetLabel(code: string) {
  return archiveDatasets[code] ?? code;
}

/** Persian digits with thousands separators; «—» for a missing value. */
export function faNumber(value: number | null | undefined) {
  return value == null ? "—" : value.toLocaleString("fa-IR");
}

/** Persian digits without grouping, for years, months and identifiers («۱۴۰۳/۰۷»). */
export function faDigits(value: string | number) {
  return String(value).replace(/\d/g, (digit) => "۰۱۲۳۴۵۶۷۸۹"[Number(digit)]);
}

/** Shamsi year and month as «۱۴۰۳/۰۷». */
export function shamsiMonthLabel(year: number, month: number) {
  return faDigits(`${year}/${String(month).padStart(2, "0")}`);
}

/**
 * Jalali Tehran date and time on one line («۱۴۰۵/۰۹/۱۱، ۱۵:۴۳») and the UTC ISO time for the tooltip (OQ-318).
 */
export function opsDateTime(iso: string | null | undefined): { text: string; title?: string } {
  if (!iso) return { text: "—" };
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return { text: iso };
  // The formatter joins date and time with a Latin comma; bidi then glues the comma to the digits. Isolate each part
  // (FSI … PDI) and join with the Persian comma so the line reads «date، time» in RTL text.
  const [day, time] = formatDisclosureReceiptDate(iso).split(/[,،]\s*/);
  const text = time ? `⁨${day}⁩، ⁨${time}⁩` : day;
  return { text, title: `UTC: ${date.toISOString()}` };
}

/** «۲ دقیقه و ۱۰ ثانیه», «۸۵۰ میلی‌ثانیه», «۱ ساعت و ۵ دقیقه». */
export function opsDuration(ms: number | null | undefined) {
  if (ms == null || Number.isNaN(ms)) return "—";
  if (ms < 1000) return `${faNumber(Math.round(ms))} میلی‌ثانیه`;
  const totalSeconds = Math.round(ms / 1000);
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;
  const parts = [
    hours && `${faNumber(hours)} ساعت`,
    minutes && `${faNumber(minutes)} دقیقه`,
    seconds && !hours && `${faNumber(seconds)} ثانیه`,
  ].filter(Boolean);
  return parts.length ? parts.join(" و ") : "۰ ثانیه";
}

/** Duration between two ISO times, or «—». */
export function opsElapsed(from: string | null | undefined, to: string | null | undefined) {
  if (!from || !to) return "—";
  const ms = new Date(to).getTime() - new Date(from).getTime();
  return Number.isNaN(ms) || ms < 0 ? "—" : opsDuration(ms);
}
