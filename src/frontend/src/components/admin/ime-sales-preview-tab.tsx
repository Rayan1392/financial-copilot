import { useCallback, useEffect, useMemo, useState } from "react";
import { Calculator, RefreshCw, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type ImeSalesPreviewDetail,
  type ImeSalesPreviewPage,
  type ImeSalesPreviewRow,
  getImeCompanyPreview,
  getImeSalesPreview,
  rebuildImeMonthlySales,
} from "@/integrations/financial-copilot/ime-admin-client";
import { faNumber } from "./data-ops-labels";
import { describeTechnicalDataError } from "./technical-data-format";
import {
  ESTIMATE_BLOCK,
  faBillionToman,
  faChange,
  faShare,
  parseYearMonth,
  yearMonthLabel,
} from "./ime-data-format";
import {
  ActionButton,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  LoadingBlocks,
  Notice,
  OpsHead,
  SectionCard,
  StatTile,
  ToneBadge,
  opsCell,
  opsNumericCell,
} from "./data-ops-ui";

// Feature 205 Slice B (B4): admin check of the monthly sales preview. For each mapped company: IME value of the month
// (domestic spot incl. matching, export; forward shown apart), the projection by trading days, the company's share of
// Codal sales over its recent months, the estimate range, and the Codal figure once published. Thousand rial in,
// billion toman shown.

function estimateText(row: ImeSalesPreviewRow) {
  const estimate = row.preview.estimate;
  if (!estimate) return null;
  return `${faBillionToman(estimate.low)} تا ${faBillionToman(estimate.high)}`;
}

export function ImeSalesPreviewTab() {
  const [monthText, setMonthText] = useState("");
  const [yearMonth, setYearMonth] = useState<number | undefined>(undefined);
  const [data, setData] = useState<ImeSalesPreviewPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [search, setSearch] = useState("");
  const [onlyEstimated, setOnlyEstimated] = useState(false);
  const [selected, setSelected] = useState<ImeSalesPreviewRow | null>(null);

  const load = useCallback(async (month?: number) => {
    setError(null);
    try {
      setData(await getImeSalesPreview(month));
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load(yearMonth);
  }, [load, yearMonth]);

  const rows = useMemo(() => {
    if (!data) return [];
    const text = search.trim();
    return data.rows.filter(
      (row) =>
        (!onlyEstimated || row.preview.estimate) &&
        (!text ||
          row.company.name.includes(text) ||
          (row.company.companySymbol ?? "").includes(text)),
    );
  }, [data, search, onlyEstimated]);

  const rebuild = async () => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const result = await rebuildImeMonthlySales();
      setNotice(`جمع ماهانه برای ${faNumber(result.months)} ماه از نو حساب شد.`);
      await load(yearMonth);
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
    }
  };

  const estimated = data?.rows.filter((row) => row.preview.estimate).length ?? 0;
  const withCodal = data?.rows.filter((row) => row.estimateErrorPercent != null) ?? [];
  const meanAbsError =
    withCodal.length === 0
      ? null
      : withCodal.reduce((sum, row) => sum + Math.abs(row.estimateErrorPercent ?? 0), 0) /
        withCodal.length;

  return (
    <div className="space-y-4">
      {notice && <Notice tone="success">{notice}</Notice>}
      {error && <ErrorText>{error}</ErrorText>}

      {!data ? (
        error ? null : (
          <LoadingBlocks count={3} />
        )
      ) : (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <StatTile
              label="ماه"
              value={yearMonthLabel(data.yearMonth)}
              hint={data.monthClosed ? "ماه بسته‌شده" : "ماه جاری"}
            />
            <StatTile
              label="روز معاملاتی"
              value={faNumber(data.elapsedTradingDays)}
              hint={`ماه قبل: ${faNumber(data.previousMonthTradingDays)} روز`}
            />
            <StatTile
              label="شرکت با فروش"
              value={faNumber(data.rows.length)}
              hint={`${faNumber(estimated)} با تخمین`}
            />
            <StatTile
              label="خطای میانگین تخمین"
              value={meanAbsError == null ? "—" : `${faNumber(Math.round(meanAbsError))}٪`}
              hint={
                withCodal.length === 0
                  ? "گزارش کدال این ماه هنوز نیامده"
                  : `${faNumber(withCodal.length)} شرکت با گزارش کدال`
              }
            />
          </div>

          <SectionCard
            title="پیش‌نمایش فروش ماهانه"
            description="ارزش فروش بورس کالا (داخلی نقدی و نسیه با مچینگ، به‌اضافهٔ صادراتی) و تخمین فروش گزارش کدال از روی سهم تاریخی هر شرکت. سلف جدا نشان داده می‌شود و در تخمین نیست."
            flush
            actions={
              <div className="flex flex-wrap items-center gap-2">
                <form
                  className="flex items-center gap-2"
                  onSubmit={(event) => {
                    event.preventDefault();
                    const parsed = parseYearMonth(monthText);
                    if (monthText.trim() && !parsed) {
                      setError("ماه را مثل ۱۴۰۵/۰۹ بنویسید.");
                      return;
                    }
                    setYearMonth(parsed ?? undefined);
                  }}
                >
                  <Input
                    aria-label="ماه"
                    placeholder="ماه ۱۴۰۵/۰۹"
                    value={monthText}
                    onChange={(event) => setMonthText(event.target.value)}
                    className="h-8 w-28"
                    dir="ltr"
                  />
                  <Button type="submit" size="sm" variant="outline" className="h-8">
                    نمایش
                  </Button>
                </form>
                <div className="relative">
                  <Search
                    aria-hidden="true"
                    className="pointer-events-none absolute end-2 top-2 size-4 text-slate-400"
                  />
                  <Input
                    aria-label="جستجوی شرکت"
                    placeholder="نماد یا نام"
                    value={search}
                    onChange={(event) => setSearch(event.target.value)}
                    className="h-8 w-40 pe-8"
                  />
                </div>
                <label className="flex items-center gap-1 text-sm text-slate-700">
                  <input
                    type="checkbox"
                    checked={onlyEstimated}
                    onChange={(event) => setOnlyEstimated(event.target.checked)}
                  />
                  فقط با تخمین
                </label>
                <ActionButton icon={RefreshCw} busy={busy} onRun={() => void rebuild()}>
                  بازسازی جمع ماهانه
                </ActionButton>
              </div>
            }
          >
            {rows.length === 0 ? (
              <EmptyState icon={Calculator} title="شرکتی با فروش در این ماه نیست">
                اگر تازه منتشر شده، «بازسازی جمع ماهانه» را بزنید.
              </EmptyState>
            ) : (
              <div className="overflow-x-auto">
                <Table>
                  <TableHeader>
                    <TableRow>
                      <OpsHead>شرکت</OpsHead>
                      <OpsHead numeric>فروش داخلی</OpsHead>
                      <OpsHead numeric>صادراتی</OpsHead>
                      <OpsHead numeric>سلف</OpsHead>
                      <OpsHead numeric>برآورد ماه</OpsHead>
                      <OpsHead numeric>سهم میانه</OpsHead>
                      <OpsHead>تخمین فروش کدال</OpsHead>
                      <OpsHead numeric>کدال</OpsHead>
                      <OpsHead numeric>خطا</OpsHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.map((row) => (
                      <TableRow
                        key={row.company.companyId}
                        className="cursor-pointer"
                        onClick={() => setSelected(row)}
                      >
                        <TableCell className={opsCell}>
                          <button type="button" className="text-start font-medium text-slate-900">
                            {row.company.companySymbol ?? row.company.name}
                          </button>
                          <div className="text-xs text-slate-500">{row.company.name}</div>
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faBillionToman(row.spotValue)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {row.exportValue > 0 ? faBillionToman(row.exportValue) : "—"}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {row.forwardValue > 0 ? faBillionToman(row.forwardValue) : "—"}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faBillionToman(row.preview.projectedValue)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faShare(row.preview.medianShare)}
                        </TableCell>
                        <TableCell className={opsCell}>
                          {estimateText(row) ?? (
                            <ToneBadge tone="neutral" title={row.preview.block}>
                              {ESTIMATE_BLOCK[row.preview.block] ?? row.preview.block}
                            </ToneBadge>
                          )}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faBillionToman(row.codalSales)}
                        </TableCell>
                        <TableCell className={opsNumericCell}>
                          {faChange(row.estimateErrorPercent)}
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            )}
          </SectionCard>
        </>
      )}

      {selected && data && (
        <CompanyPreviewSheet
          row={selected}
          yearMonth={data.yearMonth}
          onClose={() => setSelected(null)}
        />
      )}
    </div>
  );
}

function CompanyPreviewSheet({
  row,
  yearMonth,
  onClose,
}: {
  row: ImeSalesPreviewRow;
  yearMonth: number;
  onClose: () => void;
}) {
  const [detail, setDetail] = useState<ImeSalesPreviewDetail | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    getImeCompanyPreview(row.company.companyId, yearMonth)
      .then((value) => !cancelled && setDetail(value))
      .catch((caught) => !cancelled && setError(describeTechnicalDataError(caught)));
    return () => {
      cancelled = true;
    };
  }, [row.company.companyId, yearMonth]);

  const preview = row.preview;
  const months = useMemo(() => {
    if (!detail) return [];
    const byMonth = new Map<number, { spot: number; exportValue: number; forward: number }>();
    for (const item of detail.history) {
      const entry = byMonth.get(item.yearMonth) ?? { spot: 0, exportValue: 0, forward: 0 };
      if (item.group === "Spot") entry.spot += item.valueThousandRial;
      if (item.group === "Export") entry.exportValue += item.valueThousandRial;
      if (item.group === "Forward") entry.forward += item.valueThousandRial;
      byMonth.set(item.yearMonth, entry);
    }
    const used = new Set(preview.calibrationUsed.map((month) => month.yearMonth));
    return [...byMonth.entries()]
      .sort((a, b) => b[0] - a[0])
      .map(([month, values]) => {
        const codal = detail.codalHistory[String(month)] ?? null;
        const sales = values.spot + values.exportValue;
        return {
          month,
          ...values,
          codal,
          share: codal ? sales / codal : null,
          used: used.has(month),
        };
      });
  }, [detail, preview.calibrationUsed]);

  return (
    <DetailSheet
      open
      onOpenChange={(open) => !open && onClose()}
      title={`${row.company.companySymbol ?? row.company.name} — ${yearMonthLabel(yearMonth)}`}
      description={row.company.name}
    >
      <div className="space-y-4">
        <DetailList
          rows={[
            ["فروش داخلی (با مچینگ)", faBillionToman(row.spotValue)],
            ["از آن مچینگ", faBillionToman(row.matchingValue)],
            ["صادراتی", faBillionToman(row.exportValue)],
            ["سلف (در تخمین نیست)", faBillionToman(row.forwardValue)],
            ["برآورد کل ماه", faBillionToman(preview.projectedValue)],
            [
              "سهم بورس کالا از فروش کدال",
              preview.medianShare == null
                ? "—"
                : `${faShare(preview.medianShare)} (از ${faShare(preview.minShare)} تا ${faShare(preview.maxShare)}، ${faNumber(preview.calibrationUsed.length)} ماه)`,
            ],
            [
              "تخمین فروش گزارش کدال",
              preview.estimate
                ? `${faBillionToman(preview.estimate.mid)} (${faBillionToman(preview.estimate.low)} تا ${faBillionToman(preview.estimate.high)})`
                : (ESTIMATE_BLOCK[preview.block] ?? preview.block),
            ],
            ["گزارش کدال", faBillionToman(row.codalSales)],
          ]}
        />

        {error && <ErrorText>{error}</ErrorText>}
        {!detail && !error && <LoadingBlocks count={2} />}
        {detail && (
          <>
            <DetailList
              rows={[
                [
                  "نسبت به ماه قبل",
                  detail.versusPreviousMonth
                    ? `${faChange(detail.versusPreviousMonth.valueChangePercent)} در ${faNumber(detail.versusPreviousMonth.tradingDaysCompared)} روز اول${detail.versusPreviousMonth.wholeMonthUsed ? " (کل ماه)" : ""}`
                    : "—",
                ],
                [
                  "نسبت به همین ماه پارسال",
                  detail.versusSameMonthLastYear
                    ? `${faChange(detail.versusSameMonthLastYear.valueChangePercent)} در ${faNumber(detail.versusSameMonthLastYear.tradingDaysCompared)} روز اول${detail.versusSameMonthLastYear.wholeMonthUsed ? " (کل ماه)" : ""}`
                    : "—",
                ],
              ]}
            />
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>ماه</OpsHead>
                  <OpsHead numeric>بورس کالا</OpsHead>
                  <OpsHead numeric>کدال</OpsHead>
                  <OpsHead numeric>سهم</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {months.map((month) => (
                  <TableRow
                    key={month.month}
                    className={month.used ? "bg-emerald-50/60" : undefined}
                  >
                    <TableCell className={opsCell}>{yearMonthLabel(month.month)}</TableCell>
                    <TableCell className={opsNumericCell}>
                      {faBillionToman(month.spot + month.exportValue)}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faBillionToman(month.codal)}</TableCell>
                    <TableCell className={opsNumericCell}>{faShare(month.share)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            <p className="text-xs text-slate-500">
              ماه‌های رنگی همان‌هایی هستند که در محاسبهٔ سهم آمده‌اند (حداکثر ۶ ماه اخیر با گزارش
              کدال).
            </p>
          </>
        )}
      </div>
    </DetailSheet>
  );
}
