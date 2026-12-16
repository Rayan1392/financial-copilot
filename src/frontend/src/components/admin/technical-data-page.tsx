import { useCallback, useEffect, useMemo, useState } from "react";
import { Check, CandlestickChart, History, Link2, Play, RefreshCw, Search, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type AdjustmentComparisonReport,
  type AppliedBandPeriod,
  type BackfillRun,
  type BandSamplingStatus,
  type InsCodeLink,
  type InsCodeLinkStatus,
  type TechnicalCoverageStatus,
  type TechnicalUniverseReport,
  applyBandPeriods,
  decideInsCodeLink,
  getBandSampling,
  listBandPeriods,
  startBandSampling,
  FUND_BAND_GROUPS,
  getTechnicalCoverage,
  getTechnicalUniverse,
  listBackfillRuns,
  listInsCodeLinks,
  scanInsCodeLinks,
  startTechnicalCoverage,
  type TechnicalSnapshotRow,
  type TechnicalSnapshotRun,
  getInstrumentSnapshots,
  listSnapshotRuns,
  rebuildInstrumentSnapshots,
  startSnapshotRun,
} from "@/integrations/financial-copilot/technical-data-admin-client";
import { type OpsTone, faNumber } from "./data-ops-labels";
import {
  BACKFILL_STATUS,
  BAND_MARKET_LABELS,
  DEFECT_LABELS,
  EVIDENCE_LABELS,
  EXCLUSION_LABELS,
  FACT_LABELS,
  INELIGIBILITY_LABELS,
  LINK_STATUS,
  RATING_LABELS,
  SNAPSHOT_TIMEFRAME_LABELS,
  UNIVERSE_CLASS_LABELS,
  describeTechnicalDataError,
  faBillionToman,
  faDate,
  faPercent,
} from "./technical-data-format";
import {
  ActionButton,
  DateTimeText,
  EmptyState,
  ErrorText,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  SectionCard,
  StatTile,
  ToneBadge,
  opsCell,
  opsNumericCell,
  opsTabsList,
  opsTabsTrigger,
} from "./data-ops-ui";

// Feature 199 phase 0 (C2): «پوشش داده تکنیکال» — the coverage report for the phase-1 scope checkpoint (OQ-493),
// the history backfill runs, and the InsCode links that wait for a decision.

export function TechnicalDataPage() {
  return (
    <div className="space-y-5">
      <PageHeader
        icon={CandlestickChart}
        title="پوشش داده تکنیکال"
        description="کندل‌های تعدیل‌شدهٔ ذخیره‌شده برای تحلیل تکنیکال: چند نماد چند سال داده دارند، چند رأی از ۲۶ رأی گیج قابل محاسبه است، اجرای بک‌فیل تاریخچه و پیوند کدهای تغییرکردهٔ نمادها."
      />
      <Tabs defaultValue="coverage" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="coverage" className={opsTabsTrigger}>
            پوشش
          </TabsTrigger>
          <TabsTrigger value="universe" className={opsTabsTrigger}>
            دامنهٔ نمادها
          </TabsTrigger>
          <TabsTrigger value="bands" className={opsTabsTrigger}>
            دامنهٔ نوسان
          </TabsTrigger>
          <TabsTrigger value="backfill" className={opsTabsTrigger}>
            اجرای بک‌فیل
          </TabsTrigger>
          <TabsTrigger value="snapshots" className={opsTabsTrigger}>
            اسنپ‌شات‌ها
          </TabsTrigger>
          <TabsTrigger value="links" className={opsTabsTrigger}>
            پیوند نمادها
          </TabsTrigger>
        </TabsList>
        <TabsContent value="coverage" className="mt-4">
          <CoverageTab />
        </TabsContent>
        <TabsContent value="universe" className="mt-4">
          <UniverseTab />
        </TabsContent>
        <TabsContent value="bands" className="mt-4">
          <BandsTab />
        </TabsContent>
        <TabsContent value="backfill" className="mt-4">
          <BackfillTab />
        </TabsContent>
        <TabsContent value="snapshots" className="mt-4">
          <SnapshotsTab />
        </TabsContent>
        <TabsContent value="links" className="mt-4">
          <LinksTab />
        </TabsContent>
      </Tabs>
    </div>
  );
}

function CoverageTab() {
  const [status, setStatus] = useState<TechnicalCoverageStatus | null | undefined>(undefined);
  const [error, setError] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);
  const [view, setView] = useState<"groups" | "votes" | "instruments" | "adjustments">("groups");
  const [query, setQuery] = useState("");
  const [onlyBelowRule, setOnlyBelowRule] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      setStatus(await getTechnicalCoverage(true));
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!status?.running) return;
    const timer = setTimeout(() => void load(), 3000);
    return () => clearTimeout(timer);
  }, [status, load]);

  const start = async () => {
    setStarting(true);
    try {
      await startTechnicalCoverage();
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setStarting(false);
    }
  };

  const report = status?.report ?? null;
  const instruments = useMemo(() => {
    const text = query.trim();
    return (report?.instruments ?? []).filter(
      (item) =>
        (!text || item.symbol.includes(text) || String(item.insCode).includes(text)) &&
        (!onlyBelowRule || !item.dailyGaugeRuleMet),
    );
  }, [report, query, onlyBelowRule]);

  const exportJson = () => {
    if (!report) return;
    const blob = new Blob([JSON.stringify(report, null, 2)], { type: "application/json" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `technical-coverage-${report.generatedAt.slice(0, 10)}.json`;
    link.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div className="space-y-5">
      <SectionCard
        title="گزارش پوشش"
        description="گزارش از کندل‌های ذخیره‌شدهٔ فعلی ساخته می‌شود و فقط تا ری‌استارت سرور می‌ماند. فقط نمادهای داخل دامنه (سهام، صندوق‌های سهامی/اهرمی و کالایی، صندوق‌های بدون دسته) شمرده می‌شوند و گروه‌ها با دسته و کدهای خام TSETMC جدا شده‌اند."
        actions={
          <>
            <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
              <RefreshCw aria-hidden="true" className="size-4" />
              تازه‌سازی
            </Button>
            {report && (
              <Button type="button" size="sm" variant="outline" onClick={exportJson}>
                خروجی JSON
              </Button>
            )}
            <ActionButton
              icon={Play}
              busy={starting || !!status?.running}
              onRun={() => void start()}
            >
              ساخت گزارش
            </ActionButton>
          </>
        }
      >
        {error && <ErrorText>{error}</ErrorText>}
        {status === undefined && !error && <LoadingBlocks count={2} />}
        {status === null && (
          <EmptyState icon={CandlestickChart} title="هنوز گزارشی ساخته نشده است">
            «ساخت گزارش» را بزنید؛ برای همهٔ نمادها چند ده ثانیه طول می‌کشد.
          </EmptyState>
        )}
        {status?.running && (
          <Notice tone="running">
            در حال ساخت: {faNumber(status.progress?.instrumentsDone ?? 0)} از{" "}
            {faNumber(status.progress?.instrumentsTotal ?? 0)} نماد
          </Notice>
        )}
        {status?.error && <ErrorText>{status.error}</ErrorText>}
        {report && (
          <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
            <StatTile
              label="نماد با کندل ذخیره‌شده"
              value={faNumber(report.instrumentsBuilt)}
              hint={<DateTimeText value={report.generatedAt} />}
            />
            <StatTile
              label="روزهای بازار"
              value={faNumber(report.calendar.tradingDays)}
              hint={`${faNumber(report.calendar.holidays)} تعطیل · از ${faDate(report.calendar.firstDay)}`}
            />
            <StatTile
              label="رویدادهای تعدیل تأییدشده"
              value={faNumber(report.adjustmentEvents.Verified ?? 0)}
              hint={`از ${faNumber(Object.values(report.adjustmentEvents).reduce((sum, value) => sum + value, 0))} رویداد`}
            />
            <StatTile
              label="پیوند نماد در انتظار تأیید"
              value={faNumber(report.insCodeLinks.Proposed ?? 0)}
              tone={(report.insCodeLinks.Proposed ?? 0) > 0 ? "warning" : "neutral"}
            />
          </div>
        )}
        {report && (report.calendar.longClosures?.length || report.calendar.missingWeekdays) ? (
          <Notice tone="info">
            تعطیلی‌های طولانی تقویم بازار (۵ روز کاری یا بیشتر):{" "}
            {(report.calendar.longClosures ?? [])
              .map(
                (closure) =>
                  `${faDate(closure.from)} تا ${faDate(closure.to)} (${faNumber(closure.weekdays)} روز)`,
              )
              .join("، ") || "—"}
            {report.calendar.missingWeekdays
              ? ` · ${faNumber(report.calendar.missingWeekdays)} روز کاری بدون ردیف تقویم`
              : ""}
          </Notice>
        ) : null}
      </SectionCard>

      {report && (
        <Tabs value={view} onValueChange={(value) => setView(value as typeof view)} dir="rtl">
          <TabsList className={opsTabsList}>
            <TabsTrigger value="groups" className={opsTabsTrigger}>
              گروه‌ها
            </TabsTrigger>
            <TabsTrigger value="votes" className={opsTabsTrigger}>
              رأی‌ها
            </TabsTrigger>
            <TabsTrigger value="instruments" className={opsTabsTrigger}>
              نمادها
            </TabsTrigger>
            {report.derivedAdjustments && (
              <TabsTrigger value="adjustments" className={opsTabsTrigger}>
                تعدیل از قیمت دیروز
              </TabsTrigger>
            )}
          </TabsList>
          <TabsContent value="groups" className="mt-4">
            <SectionCard
              title="پوشش به تفکیک گروه"
              description="«قاعدهٔ گیج»: دست‌کم ۸۰٪ رأی‌های هر گروه (اسیلاتورها و میانگین‌ها) روی آخرین کندل محاسبه‌پذیر است (فرض OQ-487)."
              flush
            >
              <Table>
                <TableHeader>
                  <TableRow>
                    <OpsHead>دسته</OpsHead>
                    <OpsHead>کد بازار / نوع / ISIN</OpsHead>
                    <OpsHead numeric>نماد (فعال / واجد شرایط)</OpsHead>
                    <OpsHead numeric>≥۱ / ۲ / ۴ / ۵ سال</OpsHead>
                    <OpsHead numeric>کامل بودن OHLC</OpsHead>
                    <OpsHead>پرچم‌ها (نقص / واقعیت)</OpsHead>
                    <OpsHead numeric>قاعدهٔ گیج روزانه / هفتگی</OpsHead>
                    <OpsHead numeric>میانهٔ رأی روزانه / هفتگی</OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {report.groups.map((group) => (
                    <TableRow
                      key={`${group.universeClass}|${group.marketCode}|${group.instrumentKind}|${group.isinPrefix}`}
                    >
                      <TableCell className={opsCell}>
                        {UNIVERSE_CLASS_LABELS[group.universeClass] ?? group.universeClass}
                      </TableCell>
                      <TableCell className={`${opsCell} font-mono`} dir="ltr">
                        {group.marketCode} / {group.instrumentKind} / {group.isinPrefix}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(group.instruments)} ({faNumber(group.active)} /{" "}
                        {faNumber(group.eligible)})
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(group.atLeast1Year)} / {faNumber(group.atLeast2Years)} /{" "}
                        {faNumber(group.atLeast4Years)} / {faNumber(group.atLeast5Years)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faPercent(group.ohlcCompletePercent)}
                      </TableCell>
                      <TableCell className={opsCell}>
                        <div className="flex flex-wrap gap-1">
                          {Object.entries(group.defectPercent).map(([flag, percent]) => (
                            <ToneBadge key={flag} tone="warning">
                              {DEFECT_LABELS[flag] ?? flag} {faPercent(percent)}
                            </ToneBadge>
                          ))}
                          {Object.entries(group.factPercent).map(([flag, percent]) => (
                            <ToneBadge key={flag} tone="neutral">
                              {FACT_LABELS[flag] ?? flag} {faPercent(percent)}
                            </ToneBadge>
                          ))}
                          {Object.keys(group.defectPercent).length +
                            Object.keys(group.factPercent).length ===
                            0 && "—"}
                        </div>
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(group.dailyGaugeRuleMet)} / {faNumber(group.weeklyGaugeRuleMet)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(group.medianDailyVotes)} / {faNumber(group.medianWeeklyVotes)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </SectionCard>
          </TabsContent>
          <TabsContent value="votes" className="mt-4">
            <SectionCard
              title="۲۶ رأی TradingView"
              description="تعداد نمادهایی که هر رأی روی آخرین کندلشان محاسبه‌پذیر است. «حداقل کندل» برآورد گرم‌شدن است و در فاز ۱ با مرجع طلایی سنجیده می‌شود."
              flush
            >
              <Table>
                <TableHeader>
                  <TableRow>
                    <OpsHead>رأی</OpsHead>
                    <OpsHead>گروه</OpsHead>
                    <OpsHead numeric>حداقل کندل</OpsHead>
                    <OpsHead numeric>روزانه</OpsHead>
                    <OpsHead numeric>هفتگی</OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {report.voteAvailability.map((vote) => (
                    <TableRow key={vote.vote}>
                      <TableCell className={`${opsCell} font-mono`} dir="ltr">
                        {vote.vote}
                      </TableCell>
                      <TableCell className={opsCell}>
                        {vote.group === "Oscillator" ? "اسیلاتور" : "میانگین متحرک"}
                      </TableCell>
                      <TableCell className={opsNumericCell}>{faNumber(vote.minimumBars)}</TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(vote.dailyInstruments)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(vote.weeklyInstruments)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </SectionCard>
          </TabsContent>
          <TabsContent value="instruments" className="mt-4">
            <SectionCard
              title="نمادها"
              flush
              actions={
                <div className="flex flex-wrap items-center gap-2">
                  <div className="relative">
                    <Search
                      aria-hidden="true"
                      className="pointer-events-none absolute end-2 top-2 size-4 text-slate-400"
                    />
                    <Input
                      aria-label="جست‌وجوی نماد"
                      placeholder="نماد یا کد"
                      value={query}
                      onChange={(event) => setQuery(event.target.value)}
                      className="h-8 w-44 pe-8"
                    />
                  </div>
                  <label className="flex items-center gap-1.5 text-xs text-slate-600">
                    <input
                      type="checkbox"
                      checked={onlyBelowRule}
                      onChange={(event) => setOnlyBelowRule(event.target.checked)}
                    />
                    فقط بدون قاعدهٔ گیج روزانه
                  </label>
                </div>
              }
            >
              {instruments.length === 0 ? (
                <EmptyState icon={Search} title="نمادی با این فیلتر نیست" />
              ) : (
                <Table>
                  <TableHeader>
                    <TableRow>
                      <OpsHead>نماد</OpsHead>
                      <OpsHead>از / تا</OpsHead>
                      <OpsHead numeric>کندل</OpsHead>
                      <OpsHead numeric>سال</OpsHead>
                      <OpsHead numeric>بدون OHLC</OpsHead>
                      <OpsHead numeric>رأی روزانه / هفتگی</OpsHead>
                      <OpsHead>رأی‌های ناموجود (روزانه)</OpsHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {instruments.slice(0, 300).map((item) => (
                      <TableRow key={item.insCode}>
                        <TableCell className={opsCell}>
                          {item.symbol || "—"}
                          {!item.isActive && (
                            <span className="ms-1 text-xs text-slate-400">(غیرفعال)</span>
                          )}
                        </TableCell>
                        <TableCell className={opsCell}>
                          {faDate(item.firstDate)} تا {faDate(item.lastDate)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>{faNumber(item.bars)}</TableCell>
                        <TableCell className={opsNumericCell}>{faNumber(item.years)}</TableCell>
                        <TableCell className={opsNumericCell}>
                          {faNumber(item.missingOhlcBars)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faNumber(item.dailyVotes)} / {faNumber(item.weeklyVotes)}
                        </TableCell>
                        <TableCell className={`${opsCell} font-mono text-xs`} dir="ltr">
                          {item.dailyMissingVotes.join(", ") || "—"}
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              )}
              {instruments.length > 300 && (
                <p className="p-3 text-xs text-slate-500">
                  {faNumber(300)} نماد از {faNumber(instruments.length)} نشان داده شد؛ برای بقیه
                  فیلتر کنید یا خروجی JSON بگیرید.
                </p>
              )}
            </SectionCard>
          </TabsContent>
          {report.derivedAdjustments && (
            <TabsContent value="adjustments" className="mt-4">
              <AdjustmentComparisonSection comparison={report.derivedAdjustments} />
            </TabsContent>
          )}
        </Tabs>
      )}
    </div>
  );
}

/**
 * BUG-158 dry run: how many instruments the base-price adjustment rule would change before its switch
 * (TechnicalBars__DerivedAdjustments) is turned on.
 */
function AdjustmentComparisonSection({ comparison }: { comparison: AdjustmentComparisonReport }) {
  return (
    <div className="space-y-4">
      <SectionCard
        title="تعدیل از قیمت دیروز (پیش از روشن کردن)"
        description="مقایسهٔ ضریب فعلی (رویدادهای سرویس تعدیل + ۱۰ روز اخیر) با ضریبی که از «قیمت دیروز» بورس در کل تاریخچه ساخته می‌شود."
        flush
      >
        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead>دسته / بازار</OpsHead>
              <OpsHead numeric>نماد (تغییر می‌کند)</OpsHead>
              <OpsHead numeric>از قیمت دیروز / تأییدشده / فقط سرویس / موقت</OpsHead>
              <OpsHead numeric>افزایش قیمت مبنا</OpsHead>
              <OpsHead numeric>افزایش قیمت مبنا</OpsHead>
              <OpsHead numeric>رویداد سرویس بدون پشتوانه</OpsHead>
              <OpsHead numeric>روز بدون قیمت دیروز</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {comparison.groups.map((group) => (
              <TableRow key={`${group.universeClass}|${group.marketCode}`}>
                <TableCell className={opsCell}>
                  {UNIVERSE_CLASS_LABELS[group.universeClass] ?? group.universeClass} /{" "}
                  <span className="font-mono" dir="ltr">
                    {group.marketCode}
                  </span>
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(group.instruments)} ({faNumber(group.instrumentsChanged)})
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(group.derivedBoundaries)} / {faNumber(group.confirmedBoundaries)} /{" "}
                  {faNumber(group.publishedBoundaries)} / {faNumber(group.provisionalBoundaries)}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(group.raisedBoundaries ?? 0)}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(group.unsupportedPublished)}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(group.barsWithoutYesterday)} از {faNumber(group.bars)}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
        {comparison.failed > 0 && (
          <p className="p-3 text-xs text-amber-700">
            {faNumber(comparison.failed)} نماد خوانده نشد.
          </p>
        )}
      </SectionCard>
      <SectionCard title="بیشترین تغییر" flush>
        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead>نماد</OpsHead>
              <OpsHead numeric>کندل‌های تغییرکرده</OpsHead>
              <OpsHead numeric>بیشترین تغییر</OpsHead>
              <OpsHead>روز</OpsHead>
              <OpsHead numeric>رویداد / بدون پشتوانه</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {comparison.largestChanges.map((item) => (
              <TableRow key={item.insCode}>
                <TableCell className={opsCell}>{item.symbol}</TableCell>
                <TableCell className={opsNumericCell}>{faNumber(item.changedBars)}</TableCell>
                <TableCell className={opsNumericCell}>
                  {faPercent(item.largestChangePercent)}
                </TableCell>
                <TableCell className={opsCell}>{faDate(item.largestChangeDate)}</TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(item.baseGapBoundaries)} / {faNumber(item.unsupported)}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </SectionCard>
    </div>
  );
}

function UniverseTab() {
  const [report, setReport] = useState<TechnicalUniverseReport | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [query, setQuery] = useState("");
  const [classFilter, setClassFilter] = useState("all");
  const [onlyIneligible, setOnlyIneligible] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    setLoading(true);
    try {
      setReport(await getTechnicalUniverse());
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const instruments = useMemo(() => {
    const text = query.trim();
    return (report?.instruments ?? []).filter(
      (item) =>
        (classFilter === "all" || item.class === classFilter) &&
        (!onlyIneligible || !item.isEligible) &&
        (!text ||
          item.symbol.includes(text) ||
          item.name.includes(text) ||
          String(item.insCode).includes(text)),
    );
  }, [report, query, classFilter, onlyIneligible]);

  const settings = report?.settings;

  return (
    <div className="space-y-5">
      <SectionCard
        title="دامنهٔ تحلیل تکنیکال"
        description="فقط تابلوی عادی: سهام بورس، فرابورس و بازار پایه، صندوق‌های سهامی و اهرمی، و صندوق‌های طلا و کالایی (انرژی هم). صندوق‌های درآمد ثابت، مختلط و پروژه، حق تقدم، اوراق، اختیار و گواهی‌ها بیرون‌اند. صندوقی که دسته‌اش معلوم نیست فهرست می‌شود ولی تحلیل نمی‌شود؛ دسته را در صفحهٔ صندوق‌ها تعیین کنید."
        actions={
          <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
            <RefreshCw aria-hidden="true" className="size-4" />
            تازه‌سازی
          </Button>
        }
      >
        {error && <ErrorText>{error}</ErrorText>}
        {loading && !report && <LoadingBlocks count={2} />}
        {report && settings && (
          <>
            <Notice tone="info">
              شرط ورود در {faNumber(report.marketDaysInWindow)} روز بازار اخیر (
              {faDate(report.windowFirstDay)} تا {faDate(report.windowLastDay)}): دست‌کم{" "}
              {faNumber(settings.minimumTradedDays)} روز معامله از{" "}
              {faNumber(settings.windowMarketDays)}
              {settings.haltMarketDays
                ? ` (یک توقف ${faNumber(settings.haltMarketDays)} روزه یا بیشتر از شمارش کنار می‌رود و حداقل به همان نسبت کم می‌شود، نه کمتر از ${faNumber(settings.minimumTradedDaysAfterHalt ?? 0)} روز)`
                : ""}
              ، معامله در {faNumber(settings.notTradingAfterMarketDays)} روز آخر
              {settings.minimumMedianDailyValueRial > 0
                ? `، میانهٔ ارزش روزانه دست‌کم ${faBillionToman(settings.minimumMedianDailyValueRial)} میلیارد تومان`
                : "؛ کف ارزش معاملات هنوز تعیین نشده (صدک‌های زیر برای انتخاب آن است)"}
              .
            </Notice>
            <div className="mt-3 grid grid-cols-2 gap-3 md:grid-cols-5">
              {report.classes.map((item) => (
                <StatTile
                  key={item.class}
                  label={UNIVERSE_CLASS_LABELS[item.class] ?? item.class}
                  value={`${faNumber(item.eligible)} از ${faNumber(item.instruments)}`}
                  hint={
                    item.class === "Index"
                      ? "شاخص‌ها جدا از انبار شاخص خوانده می‌شوند"
                      : Object.entries(item.ineligibility)
                          .filter(([, count]) => count > 0)
                          .map(
                            ([flag, count]) =>
                              `${INELIGIBILITY_LABELS[flag] ?? flag}: ${faNumber(count)}`,
                          )
                          .join(" · ") || "واجد شرایط"
                  }
                  tone={
                    item.class === "UnclassifiedFund" && item.instruments > 0
                      ? "warning"
                      : "neutral"
                  }
                />
              ))}
            </div>
          </>
        )}
      </SectionCard>

      {report && (
        <SectionCard
          title="میانهٔ ارزش معاملات روزانه (میلیارد تومان)"
          description="صدک‌های میانهٔ ارزش روزانهٔ نمادهای هر دسته در همین بازه، برای انتخاب کف ارزش معاملات."
          flush
        >
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>دسته</OpsHead>
                {["p10", "p25", "p50", "p75", "p90"].map((p) => (
                  <OpsHead key={p} numeric>
                    صدک {faNumber(Number(p.slice(1)))}
                  </OpsHead>
                ))}
              </TableRow>
            </TableHeader>
            <TableBody>
              {report.classes
                .filter((item) => Object.keys(item.medianValuePercentilesRial).length > 0)
                .map((item) => (
                  <TableRow key={item.class}>
                    <TableCell className={opsCell}>
                      {UNIVERSE_CLASS_LABELS[item.class] ?? item.class}
                    </TableCell>
                    {["p10", "p25", "p50", "p75", "p90"].map((p) => (
                      <TableCell key={p} className={opsNumericCell}>
                        {faBillionToman(item.medianValuePercentilesRial[p])}
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
            </TableBody>
          </Table>
          <div className="flex flex-wrap gap-1 p-3">
            {Object.entries(report.exclusions).map(([reason, count]) => (
              <ToneBadge key={reason} tone="neutral">
                {EXCLUSION_LABELS[reason] ?? reason}: {faNumber(count)}
              </ToneBadge>
            ))}
          </div>
        </SectionCard>
      )}

      {report && (
        <SectionCard
          title="نمادهای داخل دامنه"
          flush
          actions={
            <div className="flex flex-wrap items-center gap-2">
              <select
                aria-label="دسته"
                value={classFilter}
                onChange={(event) => setClassFilter(event.target.value)}
                className="h-8 rounded-md border border-slate-200 bg-white px-2 text-xs"
              >
                <option value="all">همهٔ دسته‌ها</option>
                {report.classes.map((item) => (
                  <option key={item.class} value={item.class}>
                    {UNIVERSE_CLASS_LABELS[item.class] ?? item.class}
                  </option>
                ))}
              </select>
              <div className="relative">
                <Search
                  aria-hidden="true"
                  className="pointer-events-none absolute end-2 top-2 size-4 text-slate-400"
                />
                <Input
                  aria-label="جست‌وجوی نماد در دامنه"
                  placeholder="نماد، نام یا کد"
                  value={query}
                  onChange={(event) => setQuery(event.target.value)}
                  className="h-8 w-44 pe-8"
                />
              </div>
              <label className="flex items-center gap-1.5 text-xs text-slate-600">
                <input
                  type="checkbox"
                  checked={onlyIneligible}
                  onChange={(event) => setOnlyIneligible(event.target.checked)}
                />
                فقط فاقد شرایط
              </label>
            </div>
          }
        >
          {instruments.length === 0 ? (
            <EmptyState icon={Search} title="نمادی با این فیلتر نیست" />
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>نماد</OpsHead>
                  <OpsHead>دسته</OpsHead>
                  <OpsHead numeric>روز معامله</OpsHead>
                  <OpsHead numeric>میانهٔ ارزش روزانه</OpsHead>
                  <OpsHead>آخرین معامله</OpsHead>
                  <OpsHead>وضعیت</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {instruments.slice(0, 300).map((item) => (
                  <TableRow key={item.insCode}>
                    <TableCell className={opsCell}>
                      {item.symbol || "—"}
                      <span className="ms-1 text-xs text-slate-400">{item.name}</span>
                    </TableCell>
                    <TableCell className={opsCell}>
                      {UNIVERSE_CLASS_LABELS[item.class] ?? item.class}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(item.tradedDays)}</TableCell>
                    <TableCell className={opsNumericCell}>
                      {faBillionToman(item.medianDailyValueRial)}
                    </TableCell>
                    <TableCell className={opsCell}>{faDate(item.lastTradedDay)}</TableCell>
                    <TableCell className={opsCell}>
                      {item.isEligible ? (
                        <div className="flex flex-wrap gap-1">
                          <ToneBadge tone="success">واجد شرایط</ToneBadge>
                          {(item.longestHaltMarketDays ?? 0) > 0 && (
                            <ToneBadge tone="warning">
                              توقف {faNumber(item.longestHaltMarketDays ?? 0)} روزه
                            </ToneBadge>
                          )}
                        </div>
                      ) : (
                        <div className="flex flex-wrap gap-1">
                          {item.class === "UnclassifiedFund" && (
                            <ToneBadge tone="warning">دستهٔ صندوق نامعلوم</ToneBadge>
                          )}
                          {item.ineligibility
                            .split(",")
                            .map((flag) => flag.trim())
                            .filter((flag) => flag && flag !== "None")
                            .map((flag) => (
                              <ToneBadge key={flag} tone="neutral">
                                {INELIGIBILITY_LABELS[flag] ?? flag}
                              </ToneBadge>
                            ))}
                        </div>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
          {instruments.length > 300 && (
            <p className="p-3 text-xs text-slate-500">
              {faNumber(300)} نماد از {faNumber(instruments.length)} نشان داده شد؛ برای بقیه فیلتر
              کنید.
            </p>
          )}
        </SectionCard>
      )}
    </div>
  );
}

function BandsTab() {
  const [status, setStatus] = useState<BandSamplingStatus | null | undefined>(undefined);
  const [applied, setApplied] = useState<AppliedBandPeriod[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const [sampling, periods] = await Promise.all([getBandSampling(), listBandPeriods()]);
      setStatus(sampling);
      setApplied(periods);
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!status?.running) return;
    const timer = setTimeout(() => void load(), 3000);
    return () => clearTimeout(timer);
  }, [status, load]);

  const run = async (action: () => Promise<unknown>, done: string) => {
    setBusy(true);
    setNotice(null);
    try {
      await action();
      setNotice(done);
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
    }
  };

  const report = status?.report ?? null;
  const canApply = !!report?.finishedAt && !report.cancelled && !status?.running;

  return (
    <div className="space-y-5">
      <SectionCard
        title="نمونه‌برداری دامنهٔ نوسان"
        description="دامنهٔ نوسان هر روز = قیمت پایانی دیروز × درصد دامنهٔ بازار. برای هر بازار دو نماد مرجع پرمعامله هر ۲۰ روز بازار نمونه‌برداری می‌شوند و روز تغییر درصد با نصف‌کردن بازه پیدا می‌شود (از TSETMC، با فاصله بین درخواست‌ها). دوره‌ها بعد از بررسی و «اعمال» در ساخت شبانهٔ کندل‌ها برای پرچم «بسته‌شدن در سقف/کف» به کار می‌روند."
        actions={
          <>
            <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
              <RefreshCw aria-hidden="true" className="size-4" />
              تازه‌سازی
            </Button>
            <ActionButton
              icon={Play}
              busy={busy || !!status?.running}
              onRun={() => void run(() => startBandSampling(), "نمونه‌برداری شروع شد.")}
            >
              شروع نمونه‌برداری
            </ActionButton>
            <ActionButton
              icon={Play}
              busy={busy || !!status?.running}
              onRun={() =>
                void run(
                  () => startBandSampling(FUND_BAND_GROUPS),
                  "نمونه‌برداری صندوق‌ها به تفکیک نوع شروع شد.",
                )
              }
            >
              صندوق‌ها به تفکیک نوع
            </ActionButton>
            {canApply && (
              <ActionButton
                icon={Check}
                busy={busy}
                onRun={() =>
                  void run(
                    () => applyBandPeriods(),
                    "دوره‌ها اعمال شد؛ ساخت شبانه کندل‌ها را دوباره ارزیابی می‌کند.",
                  )
                }
              >
                اعمال دوره‌ها
              </ActionButton>
            )}
          </>
        }
      >
        {error && <ErrorText>{error}</ErrorText>}
        {notice && <Notice tone="success">{notice}</Notice>}
        {status === undefined && !error && <LoadingBlocks count={2} />}
        {status === null && (
          <EmptyState icon={CandlestickChart} title="هنوز نمونه‌برداری انجام نشده است">
            «شروع نمونه‌برداری» حدود چند صد درخواست به TSETMC می‌فرستد و چند دقیقه طول می‌کشد.
          </EmptyState>
        )}
        {status?.running && (
          <Notice tone="running">
            در حال نمونه‌برداری: {faNumber(report?.callsMade ?? 0)} درخواست،{" "}
            {faNumber(report?.markets.length ?? 0)} بازار تمام شده
          </Notice>
        )}
        {status?.error && <ErrorText>{status.error}</ErrorText>}
        {report?.stoppedAtCallLimit && (
          <Notice tone="warning">
            به سقف تعداد درخواست رسید؛ بازارهای باقی‌مانده نمونه‌برداری نشدند.
          </Notice>
        )}
        {report?.cancelled && (
          <Notice tone="warning">نمونه‌برداری متوقف شد؛ قابل اعمال نیست.</Notice>
        )}
      </SectionCard>

      {report && report.markets.length > 0 && (
        <SectionCard title="دوره‌های پیدا‌شده" flush>
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>بازار</OpsHead>
                <OpsHead>نماد مرجع</OpsHead>
                <OpsHead>دوره‌ها</OpsHead>
                <OpsHead numeric>نمونه (نامنظم / ناهمخوان / خطا)</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {report.markets.map((market) => (
                <TableRow key={market.market}>
                  <TableCell className={opsCell}>
                    {BAND_MARKET_LABELS[market.market] ?? market.market}
                  </TableCell>
                  <TableCell className={opsCell}>
                    {market.references.map((item) => item.symbol).join("، ") || "—"}
                  </TableCell>
                  <TableCell className={opsCell}>
                    <div className="flex flex-wrap gap-1">
                      {market.periods.map((period) => (
                        <ToneBadge key={period.from} tone="neutral">
                          {faDate(period.from)} تا {period.to ? faDate(period.to) : "اکنون"}:{" "}
                          {faPercent(period.percent)}
                        </ToneBadge>
                      ))}
                      {market.periods.length === 0 && "—"}
                    </div>
                  </TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(market.samples)} ({faNumber(market.irregularSamples)} /{" "}
                    {faNumber(market.disagreements)} / {faNumber(market.failedCalls)})
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </SectionCard>
      )}

      <SectionCard title="دوره‌های اعمال‌شده" flush>
        {applied.length === 0 ? (
          <EmptyState icon={CandlestickChart} title="هنوز دوره‌ای اعمال نشده است" />
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>بازار</OpsHead>
                <OpsHead>از</OpsHead>
                <OpsHead>تا</OpsHead>
                <OpsHead numeric>درصد</OpsHead>
                <OpsHead>اعمال</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {applied.map((period) => (
                <TableRow key={`${period.market}|${period.from}`}>
                  <TableCell className={opsCell}>
                    {BAND_MARKET_LABELS[period.market] ?? period.market}
                  </TableCell>
                  <TableCell className={opsCell}>{faDate(period.from)}</TableCell>
                  <TableCell className={opsCell}>
                    {period.to ? faDate(period.to) : "اکنون"}
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faPercent(period.percent)}</TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={period.appliedAt} /> · {period.appliedBy}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </SectionCard>
    </div>
  );
}

function BackfillTab() {
  const [runs, setRuns] = useState<BackfillRun[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setRuns(await listBackfillRuns());
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <SectionCard
      title="اجراهای بک‌فیل تاریخچه"
      description="اجرای جدید فعلاً از API ادمین شروع می‌شود؛ پیش‌فرض آزمایشی (dry run) است و چیزی را بازنویسی نمی‌کند."
      flush
      actions={
        <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
          <RefreshCw aria-hidden="true" className="size-4" />
          تازه‌سازی
        </Button>
      }
    >
      {error && (
        <div className="p-4">
          <ErrorText>{error}</ErrorText>
        </div>
      )}
      {runs === null && !error && (
        <div className="p-4">
          <LoadingBlocks count={2} />
        </div>
      )}
      {runs?.length === 0 && <EmptyState icon={CandlestickChart} title="هنوز اجرایی نیست" />}
      {runs && runs.length > 0 && (
        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead>وضعیت</OpsHead>
              <OpsHead>بازه</OpsHead>
              <OpsHead>نوع</OpsHead>
              <OpsHead numeric>روز پردازش‌شده</OpsHead>
              <OpsHead numeric>معاملاتی / تعطیل / ناموفق</OpsHead>
              <OpsHead numeric>ردیف معامله / شاخص درج‌شده</OpsHead>
              <OpsHead>درخواست‌دهنده</OpsHead>
              <OpsHead>پایان</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {runs.map((run) => {
              const status = BACKFILL_STATUS[run.status] ?? {
                label: run.status,
                tone: "neutral" as OpsTone,
              };
              const options = [
                run.dryRun ? "آزمایشی" : "واقعی",
                run.fillMissingOhlc ? "پرکردن OHLC" : null,
                run.replaceIndexValues ? "جایگزینی شاخص" : null,
              ]
                .filter(Boolean)
                .join(" · ");
              return (
                <TableRow key={run.id}>
                  <TableCell className={opsCell}>
                    <ToneBadge tone={status.tone}>{status.label}</ToneBadge>
                  </TableCell>
                  <TableCell className={opsCell}>
                    {faDate(run.from)} تا {faDate(run.to)}
                  </TableCell>
                  <TableCell className={opsCell}>{options}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.datesProcessed)}</TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(run.tradingDays)} / {faNumber(run.holidays)} /{" "}
                    {faNumber(run.failedDates)}
                  </TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(run.tradeRowsInserted)} / {faNumber(run.indexRowsInserted)}
                  </TableCell>
                  <TableCell className={opsCell}>{run.requestedBy}</TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={run.finishedAt} />
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
    </SectionCard>
  );
}

// Feature 199 phase 1 (C3): snapshot runs (nightly after the adjusted bars when TechnicalSnapshots__Enabled, or
// started here) and one instrument's current daily/weekly snapshots with an on-demand rebuild.
function SnapshotsTab() {
  const [runs, setRuns] = useState<TechnicalSnapshotRun[] | null>(null);
  const [running, setRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [insCode, setInsCode] = useState("");
  const [rows, setRows] = useState<TechnicalSnapshotRow[] | null | undefined>(undefined);

  const load = useCallback(async () => {
    setError(null);
    try {
      const result = await listSnapshotRuns();
      setRuns(result.runs);
      setRunning(result.running);
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const act = async (action: () => Promise<unknown>, done: string) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await action();
      setMessage(done);
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
    }
  };

  const code = insCode.trim();
  const lookup = () => act(async () => setRows(await getInstrumentSnapshots(code)), "");
  const rebuild = () =>
    act(async () => {
      await rebuildInstrumentSnapshots(code);
      setRows(await getInstrumentSnapshots(code));
    }, "اسنپ‌شات این نماد دوباره ساخته شد.");

  return (
    <div className="space-y-4">
      <SectionCard
        title="اجراهای اسنپ‌شات تکنیکال"
        description="هر شب بعد از ساخت کندل‌های تعدیلی، برای نمادهای دامنهٔ تحلیل امتیاز گیج‌ها، شاخص‌ها، سطوح و تقاطع‌ها ذخیره می‌شود (با سوییچ TechnicalSnapshots__Enabled). ورودی بدون تغییر چیزی نمی‌نویسد."
        flush
        actions={
          <>
            <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
              <RefreshCw aria-hidden="true" className="size-4" />
              تازه‌سازی
            </Button>
            <ActionButton
              icon={Play}
              busy={busy || running}
              onRun={() => void act(() => startSnapshotRun(), "اجرای اسنپ‌شات شروع شد.")}
            >
              اجرای همه
            </ActionButton>
            <ActionButton
              icon={History}
              busy={busy || running}
              onRun={() =>
                void act(
                  () => startSnapshotRun(60),
                  "اجرای اسنپ‌شات با ۶۰ روز گذشته شروع شد (برای همهٔ نمادها چند ده دقیقه طول می‌کشد).",
                )
              }
            >
              اجرا با ۶۰ روز گذشته
            </ActionButton>
            <ActionButton
              icon={RefreshCw}
              busy={busy || running}
              onRun={() =>
                void act(
                  () => startSnapshotRun(0, true),
                  "تازه‌سازی کامل شروع شد: اول معاملات روزانه از TSETMC خوانده می‌شود، بعد کندل‌ها و اسنپ‌شات همهٔ نمادها از نو ساخته می‌شوند (حدود نیم ساعت).",
                )
              }
            >
              تازه‌سازی کامل (داده، کندل، اسنپ‌شات)
            </ActionButton>
          </>
        }
      >
        {error && (
          <div className="p-4">
            <ErrorText>{error}</ErrorText>
          </div>
        )}
        {message && (
          <div className="p-4">
            <Notice tone="info">{message}</Notice>
          </div>
        )}
        {runs === null && !error && (
          <div className="p-4">
            <LoadingBlocks count={2} />
          </div>
        )}
        {runs?.length === 0 && <EmptyState icon={CandlestickChart} title="هنوز اجرایی نیست" />}
        {runs && runs.length > 0 && (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead>تاریخ</OpsHead>
                <OpsHead>شروع‌کننده</OpsHead>
                <OpsHead numeric>نماد</OpsHead>
                <OpsHead numeric>نوشته / بدون تغییر / بی‌کندل / ناموفق</OpsHead>
                <OpsHead numeric>سیگنال</OpsHead>
                <OpsHead>پایان</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {runs.map((run) => {
                const status = BACKFILL_STATUS[run.status] ?? {
                  label: run.status,
                  tone: "neutral" as OpsTone,
                };
                return (
                  <TableRow
                    key={run.id}
                    title={[run.error, ...run.failures].filter(Boolean).join("\n")}
                  >
                    <TableCell className={opsCell}>
                      <ToneBadge tone={status.tone}>{status.label}</ToneBadge>
                    </TableCell>
                    <TableCell className={opsCell}>{faDate(run.asOf)}</TableCell>
                    <TableCell className={opsCell}>
                      {run.trigger === "nightly" ? "شبانه" : run.trigger.replace(/^admin:/, "")}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(run.instruments)}</TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(run.written)} / {faNumber(run.unchanged)} / {faNumber(run.noBars)} /{" "}
                      {faNumber(run.failed)}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(run.signalsWritten)}</TableCell>
                    <TableCell className={opsCell}>
                      <DateTimeText value={run.finishedAt} />
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <SectionCard
        title="اسنپ‌شات یک نماد"
        description="کد InsCode نماد را وارد کنید (مثلاً فولاد 46348559193224090)."
        flush
        actions={
          <div className="flex items-center gap-2">
            <Input
              dir="ltr"
              inputMode="numeric"
              className="h-8 w-52 font-mono"
              placeholder="InsCode"
              aria-label="InsCode"
              value={insCode}
              onChange={(event) => setInsCode(event.target.value.replace(/[^0-9]/g, ""))}
            />
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={!code || busy}
              onClick={() => void lookup()}
            >
              <Search aria-hidden="true" className="size-4" />
              نمایش
            </Button>
            <ActionButton
              icon={RefreshCw}
              busy={busy}
              disabled={!code}
              onRun={() => void rebuild()}
            >
              ساخت دوباره
            </ActionButton>
          </div>
        }
      >
        {rows === null && (
          <EmptyState icon={CandlestickChart} title="برای این نماد اسنپ‌شاتی ذخیره نشده است" />
        )}
        {rows && rows.length > 0 && (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>تاریخ</OpsHead>
                <OpsHead>بازه</OpsHead>
                <OpsHead>خلاصه</OpsHead>
                <OpsHead numeric>اسیلاتورها</OpsHead>
                <OpsHead numeric>میانگین‌ها</OpsHead>
                <OpsHead>واجد شرایط</OpsHead>
                <OpsHead>نسخه</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {rows.map((row) => {
                const label = row.summaryLabel ? RATING_LABELS[row.summaryLabel] : undefined;
                return (
                  <TableRow key={`${row.tradingDate}-${row.timeframe}`}>
                    <TableCell className={opsCell}>{faDate(row.tradingDate)}</TableCell>
                    <TableCell className={opsCell}>
                      {SNAPSHOT_TIMEFRAME_LABELS[row.timeframe] ?? row.timeframe}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {label && row.summaryNeedle ? (
                        <ToneBadge tone={label.tone}>{label.label}</ToneBadge>
                      ) : (
                        <ToneBadge tone="neutral">پوشش ناکافی</ToneBadge>
                      )}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(row.oscillatorsPresent)} از {faNumber(row.oscillatorsApplicable)}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(row.movingAveragesPresent)} از{" "}
                      {faNumber(row.movingAveragesApplicable)}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {row.eligible ? "بله" : "خیر"}
                      {row.haltMarketDays >= 5 && (
                        <ToneBadge tone="warning">
                          توقف {faNumber(row.haltMarketDays)} روزه
                        </ToneBadge>
                      )}
                    </TableCell>
                    <TableCell className={`${opsCell} font-mono`} dir="ltr">
                      {row.algorithmVersion} · g{row.generation}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </SectionCard>
    </div>
  );
}

function LinksTab() {
  const [filter, setFilter] = useState<InsCodeLinkStatus | "all">("Proposed");
  const [links, setLinks] = useState<InsCodeLink[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [scanning, setScanning] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [notes, setNotes] = useState<Record<string, string>>({});

  const load = useCallback(async () => {
    setError(null);
    try {
      setLinks(await listInsCodeLinks(filter === "all" ? undefined : filter));
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, [filter]);

  useEffect(() => {
    void load();
  }, [load]);

  const scan = async () => {
    setScanning(true);
    setNotice(null);
    try {
      const result = await scanInsCodeLinks();
      setNotice(
        `${faNumber(result.symbolsWithSeveralCodes)} نماد با چند کد بررسی شد: ${faNumber(result.proposals)} پیشنهاد (${faNumber(result.saved.added)} تازه)، ` +
          `کنار گذاشته: ${faNumber(result.skippedOverlapping)} هم‌پوشان، ${faNumber(result.skippedGapTooLong)} فاصلهٔ زیاد، ${faNumber(result.skippedPriceDiscontinuous)} گسست قیمت.`,
      );
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setScanning(false);
    }
  };

  const decide = async (link: InsCodeLink, confirm: boolean) => {
    setBusyId(link.id);
    setError(null);
    try {
      await decideInsCodeLink(link.id, confirm, notes[link.id]);
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusyId(null);
    }
  };

  return (
    <SectionCard
      title="پیوند کد نمادها"
      description="وقتی TSETMC به نمادی کد تازه می‌دهد (انتقال بازار، بازگشایی)، تاریخچه در دو کد می‌ماند. پیشنهادها: نماد یکسان، بازه‌های جدا، فاصلهٔ حداکثر ۱۸۰ روز و پیوستگی قیمت. فقط پیوند تأییدشده برای اتصال تاریخچه به کار می‌رود؛ هر تصمیم با نام و زمان ثبت می‌شود."
      flush
      actions={
        <div className="flex flex-wrap items-center gap-2">
          <select
            aria-label="وضعیت پیوند"
            value={filter}
            onChange={(event) => setFilter(event.target.value as InsCodeLinkStatus | "all")}
            className="h-8 rounded-md border border-slate-200 bg-white px-2 text-sm"
          >
            <option value="Proposed">پیشنهادی</option>
            <option value="Confirmed">تأییدشده</option>
            <option value="Rejected">ردشده</option>
            <option value="all">همه</option>
          </select>
          <ActionButton icon={Link2} busy={scanning} onRun={() => void scan()}>
            بررسی دوباره
          </ActionButton>
        </div>
      }
    >
      {notice && (
        <div className="p-4">
          <Notice tone="info">{notice}</Notice>
        </div>
      )}
      {error && (
        <div className="p-4">
          <ErrorText>{error}</ErrorText>
        </div>
      )}
      {links === null && !error && (
        <div className="p-4">
          <LoadingBlocks count={2} />
        </div>
      )}
      {links?.length === 0 && (
        <EmptyState icon={Link2} title="پیوندی در این وضعیت نیست">
          «بررسی دوباره» نمادهای چندکدی را از نو می‌سنجد.
        </EmptyState>
      )}
      {links && links.length > 0 && (
        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead>نماد</OpsHead>
              <OpsHead>کد قدیم (تا)</OpsHead>
              <OpsHead>کد جدید (از)</OpsHead>
              <OpsHead numeric>فاصله (روز)</OpsHead>
              <OpsHead numeric>آخرین پایانی → مبنا / پایانی</OpsHead>
              <OpsHead>شاهد</OpsHead>
              <OpsHead>وضعیت</OpsHead>
              <OpsHead>تصمیم</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {links.map((link) => {
              const status = LINK_STATUS[link.status] ?? {
                label: link.status,
                tone: "neutral" as OpsTone,
              };
              return (
                <TableRow key={link.id}>
                  <TableCell className={opsCell}>
                    {link.symbol}
                    {!link.stillProposedByLastScan && (
                      <span className="ms-1 text-xs text-amber-600">(دیگر پیدا نمی‌شود)</span>
                    )}
                  </TableCell>
                  <TableCell className={opsCell}>
                    <span className="font-mono" dir="ltr">
                      {link.oldInsCode}
                    </span>{" "}
                    ({faDate(link.oldLastDay)}، {faNumber(link.oldBars)} روز)
                  </TableCell>
                  <TableCell className={opsCell}>
                    <span className="font-mono" dir="ltr">
                      {link.newInsCode}
                    </span>{" "}
                    ({faDate(link.newFirstDay)}، {faNumber(link.newBars)} روز)
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(link.gapCalendarDays)}</TableCell>
                  <TableCell className={opsNumericCell}>
                    {faNumber(link.oldLastClose)} → {faNumber(link.newFirstYesterday)} /{" "}
                    {faNumber(link.newFirstClose)}
                    <div className="text-xs text-slate-400">
                      {faPercent(link.baseChangePercent)} /{" "}
                      {faPercent(link.firstCloseChangePercent)}
                    </div>
                  </TableCell>
                  <TableCell className={opsCell}>
                    {EVIDENCE_LABELS[link.evidence] ?? link.evidence}
                  </TableCell>
                  <TableCell className={opsCell}>
                    <ToneBadge tone={status.tone}>{status.label}</ToneBadge>
                    {link.decidedBy && (
                      <div className="mt-1 text-xs text-slate-400">
                        {link.decidedBy} · <DateTimeText value={link.decidedAt} />
                      </div>
                    )}
                  </TableCell>
                  <TableCell className={opsCell}>
                    <div className="flex flex-wrap items-center gap-1.5">
                      <Input
                        aria-label={`یادداشت ${link.symbol}`}
                        placeholder="یادداشت"
                        value={notes[link.id] ?? ""}
                        maxLength={500}
                        onChange={(event) =>
                          setNotes((current) => ({ ...current, [link.id]: event.target.value }))
                        }
                        className="h-8 w-32"
                      />
                      {link.status !== "Confirmed" && (
                        <ActionButton
                          icon={Check}
                          busy={busyId === link.id}
                          onRun={() => void decide(link, true)}
                        >
                          تأیید
                        </ActionButton>
                      )}
                      {link.status !== "Rejected" && (
                        <ActionButton
                          icon={X}
                          tone="danger"
                          busy={busyId === link.id}
                          onRun={() => void decide(link, false)}
                        >
                          رد
                        </ActionButton>
                      )}
                    </div>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
    </SectionCard>
  );
}
