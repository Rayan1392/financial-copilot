import type { ReactElement, ReactNode } from "react";
import { ArrowDown, ArrowUp } from "lucide-react";
import { GaugeDial, LABEL_INDEX, SECTOR_COLORS } from "@/components/app/technical-overview-card";
import { LABEL_FA, type TechnicalGauge } from "@/lib/chat/technical-overview";
import {
  EPS_ITEM,
  NET_PROFIT_ITEM,
  type SymbolComparisonCard as SymbolComparisonData,
  type SymbolComparisonColumn,
} from "@/lib/chat/symbol-comparison";
import { marketValueBillionToman } from "@/lib/chat/symbol-snapshot";
import {
  availableValuation,
  distanceToAverage,
  equilibriumLine,
  ratioText,
} from "@/lib/chat/symbol-valuation";
import { formatNumber, formatPercent, toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

// Literal class names so Tailwind keeps them: narrow = one column per symbol (the row label spans the row above the
// values); from 560 px of card width a label column sits on the right. No horizontal scroll at any width.
const GRID: Record<number, string> = {
  2: "grid-cols-2 @[560px]:grid-cols-[8rem_repeat(2,minmax(0,1fr))]",
  3: "grid-cols-3 @[560px]:grid-cols-[8rem_repeat(3,minmax(0,1fr))]",
};

function Change({ value, label }: { value?: number | null; label?: string }) {
  if (value === undefined || value === null) return null;
  const Icon = value > 0 ? ArrowUp : value < 0 ? ArrowDown : null;
  return (
    <span className="inline-flex flex-wrap items-center gap-x-1 text-[11px] text-muted-foreground">
      {label && <span>{label}</span>}
      <span
        className={cn(
          "inline-flex items-center gap-0.5 font-medium tabular-nums font-fanum",
          value > 0 && "text-emerald-600 dark:text-emerald-400",
          value < 0 && "text-rose-600 dark:text-rose-400",
        )}
      >
        {Icon && <Icon aria-hidden className="size-3" />}
        <bdi dir="ltr">{formatPercent(value)}</bdi>
      </span>
    </span>
  );
}

function Missing({ children }: { children: ReactNode }) {
  return <span className="text-[11px] leading-5 text-muted-foreground">{children}</span>;
}

function Big({ value, unit }: { value: string; unit?: string | null }) {
  return (
    <span className="block text-sm font-semibold tabular-nums font-fanum break-words @[560px]:text-base">
      <bdi dir="ltr">{value}</bdi>
      {unit && <span className="text-[10px] font-normal text-muted-foreground"> {unit}</span>}
    </span>
  );
}

function gaugeLabel(gauge?: TechnicalGauge | null) {
  return gauge?.showNeedle && gauge.label && gauge.label in LABEL_INDEX ? gauge.label : null;
}

function Row({
  title,
  period,
  count,
  testId,
  children,
}: {
  title: string;
  period?: string | null;
  count: number;
  testId: string;
  children: ReactNode;
}) {
  return (
    <div className={cn("grid gap-x-2 gap-y-1.5 p-3", GRID[count])} data-testid={testId}>
      <h3 className="col-span-full text-xs font-medium text-muted-foreground @[560px]:col-span-1 @[560px]:self-center">
        {title}
        {period && <span className="font-normal"> {toPersianDigits(period)}</span>}
      </h3>
      {children}
    </div>
  );
}

function Cell({ children }: { children: ReactNode }) {
  return <div className="min-w-0 space-y-0.5 text-xs leading-5">{children}</div>;
}

function PriceCell({ column }: { column: SymbolComparisonColumn }) {
  const price = column.snapshot.price;
  // A read that failed or ran out of time is not "no price": say so, as the symbol card does.
  if (price.status === "Unavailable") return <Missing>فعلاً در دسترس نیست</Missing>;
  if (price.status !== "Available" || price.latestPrice === undefined || price.latestPrice === null)
    return <Missing>قیمتی ثبت نشده</Missing>;
  return (
    <>
      <Big value={formatNumber(price.latestPrice)} unit="ریال" />
      <Change value={price.dailyChangePercent} />
    </>
  );
}

function TechnicalCell({ column, narrow }: { column: SymbolComparisonColumn; narrow: boolean }) {
  const technical = column.snapshot.technical;
  if (technical?.status !== "Available" || !technical.summary) return <Missing>تحلیل تکنیکال ثبت نشده</Missing>;
  const summary = gaugeLabel(technical.summary);
  const oscillators = gaugeLabel(technical.oscillators);
  const averages = gaugeLabel(technical.movingAverages);
  return (
    <>
      <div className="flex justify-start [&_svg]:m-0">
        <GaugeDial gauge={technical.summary} size={narrow ? 92 : 120} />
      </div>
      <p
        className="-mt-1 text-xs font-semibold"
        style={summary ? { color: SECTOR_COLORS[LABEL_INDEX[summary]] } : undefined}
        data-testid="comparison-technical-label"
      >
        {summary ? LABEL_FA[summary] : "پوشش ناکافی"}
      </p>
      <p className="text-[11px] text-muted-foreground">اسیلاتور: {oscillators ? LABEL_FA[oscillators] : "—"}</p>
      <p className="text-[11px] text-muted-foreground">میانگین: {averages ? LABEL_FA[averages] : "—"}</p>
    </>
  );
}

/** The P/E (stored on the column) or, since change «card-v2», the P/S from the card's valuation section. */
function RatioCell({ column, kind }: { column: SymbolComparisonColumn; kind: "pe" | "ps" }) {
  const ratio =
    kind === "pe"
      ? column.pe.status === "Available" && column.pe.current
        ? { current: column.pe.current, distanceToAveragePercent: column.pe.distanceToAveragePercent }
        : null
      : (availableValuation(column.snapshot)?.ps ?? null);
  const status = kind === "pe" ? column.pe.status : column.snapshot.valuation?.status;
  const value = ratioText(ratio);
  if (value === null)
    return status === "Unavailable" ? (
      <Missing>فعلاً در دسترس نیست</Missing>
    ) : (
      <Missing>{kind === "pe" ? "دادهٔ P/E ثبت نشده" : "دادهٔ P/S ثبت نشده"}</Missing>
    );
  const distance = distanceToAverage(ratio);
  return (
    <>
      <Big value={value} />
      {distance && (
        <span
          className={cn(
            "block text-[11px]",
            distance.below ? "text-emerald-600 dark:text-emerald-400" : "text-rose-600 dark:text-rose-400",
          )}
        >
          {distance.text}
        </span>
      )}
    </>
  );
}

function EquilibriumCell({ column }: { column: SymbolComparisonColumn }) {
  const line = equilibriumLine(column.snapshot);
  if (!line)
    return column.snapshot.valuation?.status === "Unavailable" ? (
      <Missing>فعلاً در دسترس نیست</Missing>
    ) : (
      <Missing>قیمت تعادلی ثبت نشده</Missing>
    );
  return (
    <>
      {/* Right to left, so a narrow column wraps it as «۴٬۱۰۰ تا» over «۵٬۴۰۰ ریال» in reading order. */}
      <span className="block text-sm font-semibold tabular-nums font-fanum break-words @[560px]:text-base">
        {line.range}
        <span className="text-[10px] font-normal text-muted-foreground"> ریال</span>
      </span>
      <span className="block text-[11px] text-muted-foreground">
        میانه <bdi className="tabular-nums font-fanum">{line.midpoint}</bdi>
      </span>
      {line.position && <span className="block text-[11px] text-muted-foreground">{line.position}</span>}
    </>
  );
}

function MonthlyCell({ column }: { column: SymbolComparisonColumn }) {
  const monthly = column.snapshot.monthlySales;
  if (monthly.status === "Unavailable") return <Missing>فعلاً در دسترس نیست</Missing>;
  if (monthly.status !== "Available" || monthly.salesAmount === undefined || monthly.salesAmount === null)
    return <Missing>گزارش ماهانه ثبت نشده</Missing>;
  return (
    <>
      <Big value={formatNumber(monthly.salesAmount)} unit={monthly.unitLabelFa} />
      {monthly.periodLabelFa && (
        <span className="block text-[11px] text-muted-foreground">{toPersianDigits(monthly.periodLabelFa)}</span>
      )}
      <Change label="نسبت به سال قبل" value={monthly.yearOverYearPercent} />
    </>
  );
}

function QuarterlyCell({ column }: { column: SymbolComparisonColumn }) {
  const quarterly = column.snapshot.quarterlyReport;
  const rows = quarterly.rows ?? [];
  const netProfit = rows.find((row) => row.itemId === NET_PROFIT_ITEM);
  const eps = rows.find((row) => row.itemId === EPS_ITEM);
  if (quarterly.status === "Unavailable") return <Missing>فعلاً در دسترس نیست</Missing>;
  if (quarterly.status !== "Available" || (!netProfit?.value && netProfit?.value !== 0))
    return <Missing>گزارش فصلی ثبت نشده</Missing>;
  return (
    <>
      <Big value={formatNumber(netProfit.value)} unit={netProfit.unitLabelFa} />
      {quarterly.periodLabelFa && (
        <span className="block text-[11px] text-muted-foreground">{toPersianDigits(quarterly.periodLabelFa)}</span>
      )}
      <Change label="نسبت به سال قبل" value={netProfit.yearOverYearPercent} />
      {eps?.value !== undefined && eps?.value !== null && (
        <span className="block text-[11px] text-muted-foreground">
          EPS: <bdi dir="ltr">{formatNumber(eps.value)}</bdi> {eps.unitLabelFa}
        </span>
      )}
    </>
  );
}

/**
 * Feature 212: two or three symbols side by side (price, equilibrium range, market value, daily technical summary, P/E,
 * P/S, monthly sales, quarterly net profit). A row no column has data for is left out. Change «card-v2» added the
 * equilibrium row under the price and the P/S row under the P/E.
 */
export function SymbolComparisonCard({
  data,
  picture = false,
  symbolMenu,
}: {
  data: SymbolComparisonData;
  /** The share picture: no intro sentence. */
  picture?: boolean;
  /**
   * Wraps a symbol name (a button) in the symbol menu. The chat passes it; the card itself does not import the menu,
   * so the share picture and the browser fixture stay free of router and query hooks.
   */
  symbolMenu?: (symbol: string, companyName: string | null | undefined, trigger: ReactElement) => ReactNode;
}) {
  const columns = data.columns;
  const count = columns.length;
  if (count < 2 || count > 3) return null;
  const narrow = count === 3;
  const has = (test: (column: SymbolComparisonColumn) => boolean) => columns.some(test);
  const priceDate = columns.find((column) => column.snapshot.price.tradingDateJalali)?.snapshot.price.tradingDateJalali;

  return (
    <div className="@container min-w-0 space-y-3" dir="rtl">
      {!picture && <p className="text-sm leading-7">{data.introFa}</p>}
      <section
        aria-label={`مقایسهٔ ${data.symbols.join("، ")}`}
        data-testid="symbol-comparison-card"
        className="min-w-0 divide-y divide-hairline overflow-hidden rounded-xl bg-surface/60 ring-1 ring-hairline"
      >
        <header className={cn("grid gap-x-2 bg-muted/40 p-3", GRID[count])}>
          <span className="hidden @[560px]:block" aria-hidden />
          {columns.map((column) => (
            <div key={column.snapshot.symbol} className="min-w-0">
              <h2 className="text-sm font-semibold leading-6 text-emerald break-words @[560px]:text-base">
                {symbolMenu && !picture
                  ? symbolMenu(
                      column.snapshot.symbol,
                      column.snapshot.companyName,
                      <button
                        type="button"
                        className="rounded-sm text-start underline decoration-emerald/40 decoration-dotted underline-offset-4 hover:decoration-emerald focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50"
                        aria-label={`گزینه‌های ${column.snapshot.symbol}`}
                      >
                        {column.snapshot.symbol}
                      </button>,
                    )
                  : column.snapshot.symbol}
              </h2>
              <p className="truncate text-[11px] leading-5 text-muted-foreground">{column.snapshot.companyName}</p>
              {column.snapshot.groupName && (
                <p className="truncate text-[11px] leading-5 text-muted-foreground">{column.snapshot.groupName}</p>
              )}
            </div>
          ))}
        </header>

        <Row title="آخرین قیمت" period={priceDate} count={count} testId="comparison-price">
          {columns.map((column) => (
            <Cell key={column.snapshot.symbol}>
              <PriceCell column={column} />
            </Cell>
          ))}
        </Row>

        {has((column) => equilibriumLine(column.snapshot) !== null) && (
          <Row title="قیمت تعادلی" count={count} testId="comparison-equilibrium">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <EquilibriumCell column={column} />
              </Cell>
            ))}
          </Row>
        )}

        {has((column) => marketValueBillionToman(column.snapshot.price) !== null) && (
          <Row title="ارزش بازار" count={count} testId="comparison-market-value">
            {columns.map((column) => {
              const value = marketValueBillionToman(column.snapshot.price);
              return (
                <Cell key={column.snapshot.symbol}>
                  {value === null ? (
                    <Missing>ارزش بازار ثبت نشده</Missing>
                  ) : (
                    <Big value={formatNumber(value)} unit="میلیارد تومان" />
                  )}
                </Cell>
              );
            })}
          </Row>
        )}

        {has((column) => column.snapshot.technical?.status === "Available") && (
          <Row title="تحلیل تکنیکال روزانه" count={count} testId="comparison-technical">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <TechnicalCell column={column} narrow={narrow} />
              </Cell>
            ))}
          </Row>
        )}

        {has((column) => column.pe.status === "Available") && (
          <Row title="P/E" count={count} testId="comparison-pe">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <RatioCell column={column} kind="pe" />
              </Cell>
            ))}
          </Row>
        )}

        {has((column) => ratioText(availableValuation(column.snapshot)?.ps) !== null) && (
          <Row title="P/S" count={count} testId="comparison-ps">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <RatioCell column={column} kind="ps" />
              </Cell>
            ))}
          </Row>
        )}

        {has((column) => column.snapshot.monthlySales.status === "Available") && (
          <Row title="فروش ماهانه" count={count} testId="comparison-monthly">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <MonthlyCell column={column} />
              </Cell>
            ))}
          </Row>
        )}

        {has((column) => column.snapshot.quarterlyReport.status === "Available") && (
          <Row title="سود خالص فصلی" count={count} testId="comparison-quarterly">
            {columns.map((column) => (
              <Cell key={column.snapshot.symbol}>
                <QuarterlyCell column={column} />
              </Cell>
            ))}
          </Row>
        )}
      </section>
    </div>
  );
}
