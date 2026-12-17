import { useMemo, useState } from "react";
import { ChevronDown, Factory } from "lucide-react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { signedPercentText } from "@/lib/chat/ime-sales-preview";
import {
  PRODUCTS_WINDOWS,
  SEGMENT_LABEL_FA,
  companyProductsQuestion,
  compactPriceText,
  figuresFor,
  trendQuestion,
  type ImeCompanyProductFigures,
  type ImeCompanyProductRow,
  type ImeCompanyProductsSegment,
  type ImeProductPriceCard as ImePriceCardData,
} from "@/lib/chat/ime-product-price";
import { formatNumber } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 214 Slice A: every product a company sold or offered on the commodity exchange, as one table (the admin
 * producer drawer, for investors). KPI strip, segment filter (نقدی/نسیه/سلف/صادراتی, client-side over one payload),
 * window switch (30/90 days, 12 months: a new question), rows with value, share bar, quantity, last price, month change,
 * competition and demand ÷ supply; grades under a product; offer-only products last. Phone: two-line rows; from `sm`:
 * a table. The server owns every number.
 */

type AskHandler = (question: string) => void;

/** Rows shown before «نمایش همه». */
const COLLAPSED_ROWS = 10;
/** Rows in the share picture. */
const PICTURE_ROWS = 15;

const billion = (value: number) =>
  formatNumber(value, { maximumFractionDigits: Math.abs(value) >= 100 ? 0 : 1 });
const percent = (value: number) => `${formatNumber(value, { maximumFractionDigits: 1 })}٪`;
const ratio = (value: number) => formatNumber(value, { maximumFractionDigits: 2 });
const quantity = (value: number) => formatNumber(Math.round(value));

function changeClass(value: number | null): string {
  if (value === null || Math.round(value * 10) === 0) return "text-muted-foreground";
  return value > 0 ? "text-market-up" : "text-market-down";
}

export function ImeCompanyProductsCard({
  data,
  onAsk,
}: {
  data: ImePriceCardData;
  onAsk?: AskHandler;
}) {
  const picture = useIsAnswerPicture();
  const view = data.companyProducts!;
  const [segment, setSegment] = useState<ImeCompanyProductsSegment>("All");
  const [showAll, setShowAll] = useState(false);
  const [openGrades, setOpenGrades] = useState<Set<string>>(new Set());
  const active: ImeCompanyProductsSegment = picture ? "All" : segment;
  const ask = picture ? undefined : onAsk;

  const totals = view.totals.find((total) => total.segment === active) ?? view.totals[0];
  const segments = view.totals.filter((total) => total.segment !== "All" && total.products > 0);
  const rows = useMemo(
    () =>
      view.products
        .map((row) => ({ row, figures: figuresFor(row, active) }))
        .filter(
          (item): item is { row: ImeCompanyProductRow; figures: ImeCompanyProductFigures } =>
            item.figures !== null,
        )
        .sort((a, b) => b.figures.valueBillionToman - a.figures.valueBillionToman),
    [view.products, active],
  );
  const limit = picture ? PICTURE_ROWS : showAll ? rows.length : COLLAPSED_ROWS;
  const shown = rows.slice(0, limit);
  const title = `محصولات ${data.symbol} در بورس کالا`;

  const toggleGrades = (key: string) =>
    setOpenGrades((current) => {
      const next = new Set(current);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });

  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="ime-company-products-card"
    >
      <header className="flex min-w-0 flex-wrap items-start justify-between gap-2">
        <div className="min-w-0 space-y-1">
          <h3 className="flex flex-wrap items-center gap-1 text-sm font-semibold text-foreground">
            <Factory className="size-4 text-emerald" aria-hidden />
            {title}
            <span className="text-xs font-normal text-muted-foreground">({data.companyName})</span>
          </h3>
          <p className="text-[11px] leading-5 text-muted-foreground">
            {data.fromLabelFa} تا {data.toLabelFa}
          </p>
        </div>
        {ask && (
          <div
            className="flex gap-1"
            role="group"
            aria-label="بازه"
            data-testid="ime-products-window"
          >
            {PRODUCTS_WINDOWS.map((window) => {
              const current = window.days === view.days;
              return (
                <button
                  key={window.days}
                  type="button"
                  aria-pressed={current}
                  disabled={current}
                  className={cn(
                    "rounded-full px-2.5 py-1 text-[11px] ring-1 ring-hairline",
                    current
                      ? "bg-emerald text-white ring-emerald"
                      : "bg-background/60 text-foreground hover:bg-emerald/10",
                  )}
                  onClick={() => ask(companyProductsQuestion(data.symbol, window.words))}
                >
                  {window.label}
                </button>
              );
            })}
          </div>
        )}
      </header>

      {data.noteFa && <p className="text-xs leading-5 text-foreground">{data.noteFa}</p>}

      <dl className="grid grid-cols-3 gap-2 sm:grid-cols-4" data-testid="ime-products-totals">
        <Tile label="ارزش فروش" value={billion(totals.valueBillionToman)} hint="میلیارد تومان" />
        {active === "All" ? (
          <Tile
            label="نسبت به دورهٔ قبل"
            value={view.changePercent === null ? "—" : signedPercentText(view.changePercent)}
            valueClass={changeClass(view.changePercent)}
            hint={`${billion(view.previousValueBillionToman)} میلیارد`}
          />
        ) : (
          <Tile label="محصول" value={formatNumber(totals.products)} />
        )}
        <Tile
          label="فروش رفته از عرضه"
          value={totals.soldOfOfferedPercent === null ? "—" : percent(totals.soldOfOfferedPercent)}
        />
        <Tile
          className="hidden sm:block"
          label="سهم سلف"
          value={percent(view.forwardSharePercent ?? 0)}
          hint={`صادراتی ${percent(view.exportSharePercent ?? 0)}`}
        />
      </dl>

      {!picture && segments.length > 1 && (
        <div
          className="flex flex-wrap gap-1"
          role="group"
          aria-label="نوع معامله"
          data-testid="ime-products-segments"
        >
          {(["All", ...segments.map((total) => total.segment)] as ImeCompanyProductsSegment[]).map(
            (item) => (
              <button
                key={item}
                type="button"
                aria-pressed={item === segment}
                className={cn(
                  "rounded-full px-2.5 py-1 text-[11px] ring-1 ring-hairline",
                  item === segment
                    ? "bg-emerald text-white ring-emerald"
                    : "bg-background/60 text-muted-foreground hover:bg-emerald/10",
                )}
                onClick={() => {
                  setSegment(item);
                  setShowAll(false);
                }}
              >
                {SEGMENT_LABEL_FA[item]}
                {item === "All" ? ` (${formatNumber(view.products.length)})` : ""}
              </button>
            ),
          )}
        </div>
      )}

      {/* Phone: two-line rows. */}
      <ul
        className={cn("divide-y divide-hairline", !picture && "sm:hidden")}
        data-testid="ime-products-list"
      >
        {shown.map(({ row, figures }) => (
          <li key={row.key} className="space-y-1 py-2">
            <div className="flex items-baseline justify-between gap-2">
              <ProductName row={row} symbol={data.symbol} onAsk={ask} />
              <span className="shrink-0 text-sm font-semibold text-foreground">
                {figures.valueBillionToman > 0 ? (
                  <>
                    {billion(figures.valueBillionToman)}{" "}
                    <span className="text-[11px] font-normal text-muted-foreground">
                      میلیارد
                      {figures.sharePercent !== null ? ` · ${percent(figures.sharePercent)}` : ""}
                    </span>
                  </>
                ) : (
                  <span className="text-[11px] font-normal text-muted-foreground">فروش نرفت</span>
                )}
              </span>
            </div>
            {figures.valueBillionToman > 0 && <ShareBar value={figures.sharePercent} />}
            <FigureLine figures={figures} />
            {row.grades.length > 0 && (
              <GradeToggle
                row={row}
                open={openGrades.has(row.key) || picture}
                onToggle={picture ? undefined : () => toggleGrades(row.key)}
              />
            )}
          </li>
        ))}
      </ul>

      {/* From sm: a table. */}
      {!picture && (
        <div className="hidden overflow-x-auto sm:block">
          <table className="w-full min-w-[640px] text-xs" data-testid="ime-products-table">
            <thead className="text-[11px] text-muted-foreground">
              <tr className="border-b border-hairline text-right">
                <th className="py-1.5 font-normal">کالا</th>
                <th className="py-1.5 font-normal">ارزش (میلیارد تومان)</th>
                <th className="py-1.5 font-normal">مقدار</th>
                <th className="py-1.5 font-normal">آخرین نرخ</th>
                <th className="py-1.5 font-normal">تغییر ماه</th>
                <th className="py-1.5 font-normal">رقابت</th>
                <th className="py-1.5 font-normal">تقاضا ÷ عرضه</th>
                <th className="py-1.5 font-normal">آخرین معامله</th>
              </tr>
            </thead>
            <tbody>
              {shown.map(({ row, figures }) => (
                <TableRows
                  key={row.key}
                  row={row}
                  figures={figures}
                  symbol={data.symbol}
                  onAsk={ask}
                  open={openGrades.has(row.key) && active === "All"}
                  onToggle={
                    active === "All" && row.grades.length > 0
                      ? () => toggleGrades(row.key)
                      : undefined
                  }
                />
              ))}
            </tbody>
          </table>
        </div>
      )}

      {!picture && rows.length > COLLAPSED_ROWS && !showAll && (
        <button
          type="button"
          className="text-xs text-emerald hover:underline"
          onClick={() => setShowAll(true)}
        >
          نمایش همه ({formatNumber(rows.length)})
        </button>
      )}
      {picture && rows.length > PICTURE_ROWS && (
        <p className="text-[11px] text-muted-foreground">
          و {formatNumber(rows.length - PICTURE_ROWS)} محصول دیگر
        </p>
      )}

      <p className="text-[11px] leading-5 text-muted-foreground">
        قیمت‌ها نقدی داخلی و وزنی با حجم‌اند؛ رقابت یعنی نرخ معامله نسبت به قیمت پایه.{" "}
        {data.disclaimerFa}
      </p>
    </section>
  );
}

function Tile({
  label,
  value,
  hint,
  valueClass,
  className,
}: {
  label: string;
  value: string;
  hint?: string | null;
  valueClass?: string;
  className?: string;
}) {
  return (
    <div className={cn("min-w-0 rounded-lg bg-background/60 p-2 ring-1 ring-hairline", className)}>
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className={cn("text-sm font-semibold text-foreground", valueClass)}>{value}</dd>
      {hint && <dd className="text-[11px] leading-5 text-muted-foreground">{hint}</dd>}
    </div>
  );
}

function ProductName({
  row,
  symbol,
  onAsk,
}: {
  row: ImeCompanyProductRow;
  symbol: string;
  onAsk?: AskHandler;
}) {
  const grades = row.grades.length > 0 && (
    <span className="ms-1 text-[11px] font-normal text-muted-foreground">
      {formatNumber(row.grades.length)} گرید
    </span>
  );
  return onAsk ? (
    <button
      type="button"
      className="min-w-0 text-start text-sm font-semibold text-emerald hover:underline"
      onClick={() => onAsk(trendQuestion(row.label, symbol))}
    >
      {row.label}
      {grades}
    </button>
  ) : (
    <span className="min-w-0 text-sm font-semibold text-emerald">
      {row.label}
      {grades}
    </span>
  );
}

function ShareBar({ value }: { value: number | null }) {
  return (
    <div className="h-1 rounded-full bg-muted" aria-hidden>
      <div
        className="h-1 rounded-full bg-emerald/80"
        style={{ width: `${Math.max(1, Math.min(100, value ?? 0))}%` }}
      />
    </div>
  );
}

function FigureLine({ figures }: { figures: ImeCompanyProductFigures }) {
  if (figures.valueBillionToman <= 0) {
    return (
      <p className="text-[11px] text-muted-foreground">
        {figures.unsoldOffers > 0
          ? `${formatNumber(figures.unsoldOffers)} عرضهٔ بی‌خریدار`
          : "بدون فروش"}
        {figures.lastOfferDateFa ? ` · آخرین عرضه ${figures.lastOfferDateFa}` : ""}
      </p>
    );
  }
  return (
    <p className="flex flex-wrap gap-x-3 gap-y-0.5 text-[11px] text-muted-foreground">
      {figures.lastPrice !== null && (
        <span>
          آخرین نرخ{" "}
          <span className="font-semibold text-foreground">
            {compactPriceText(figures.lastPrice, figures.priceUnit)}
          </span>
        </span>
      )}
      {figures.monthChangePercent !== null && (
        <span className={changeClass(figures.monthChangePercent)}>
          ماه: {signedPercentText(figures.monthChangePercent)}
        </span>
      )}
      {figures.soldQuantity > 0 && figures.quantityUnit && (
        <span>
          {quantity(figures.soldQuantity)} {figures.quantityUnit}
        </span>
      )}
      {figures.competitionPercent !== null && (
        <span>رقابت {signedPercentText(figures.competitionPercent)}</span>
      )}
      {figures.demandToSupply !== null && <span>تقاضا ÷ عرضه {ratio(figures.demandToSupply)}</span>}
      {figures.lastTradeDateFa && <span>{figures.lastTradeDateFa}</span>}
    </p>
  );
}

function GradeToggle({
  row,
  open,
  onToggle,
}: {
  row: ImeCompanyProductRow;
  open: boolean;
  onToggle?: () => void;
}) {
  return (
    <div className="space-y-1">
      {onToggle && (
        <button
          type="button"
          className="flex items-center gap-1 text-[11px] text-muted-foreground hover:text-foreground"
          aria-expanded={open}
          onClick={onToggle}
        >
          <ChevronDown
            className={cn("size-3 transition-transform", open && "rotate-180")}
            aria-hidden
          />
          گریدها
        </button>
      )}
      {open && (
        <ul className="space-y-0.5 border-s border-hairline ps-2" data-testid="ime-product-grades">
          {row.grades.map((grade) => (
            <li key={grade.name} className="text-[11px] text-muted-foreground">
              <span className="text-foreground">{grade.name}</span>
              {" · "}
              {grade.figures.valueBillionToman > 0
                ? `${billion(grade.figures.valueBillionToman)} میلیارد`
                : "فروش نرفت"}
              {grade.figures.lastPrice !== null
                ? ` · ${compactPriceText(grade.figures.lastPrice, grade.figures.priceUnit)}`
                : ""}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function TableRows({
  row,
  figures,
  symbol,
  onAsk,
  open,
  onToggle,
}: {
  row: ImeCompanyProductRow;
  figures: ImeCompanyProductFigures;
  symbol: string;
  onAsk?: AskHandler;
  open: boolean;
  onToggle?: () => void;
}) {
  return (
    <>
      <tr className="border-b border-hairline align-top">
        <td className="py-1.5">
          <div className="flex items-center gap-1">
            {onToggle && (
              <button type="button" aria-expanded={open} aria-label="گریدها" onClick={onToggle}>
                <ChevronDown
                  className={cn(
                    "size-3 text-muted-foreground transition-transform",
                    open && "rotate-180",
                  )}
                  aria-hidden
                />
              </button>
            )}
            <ProductName row={row} symbol={symbol} onAsk={onAsk} />
          </div>
        </td>
        <FigureCells figures={figures} withBar />
      </tr>
      {open &&
        row.grades.map((grade) => (
          <tr
            key={grade.name}
            className="border-b border-hairline bg-muted/30 text-muted-foreground"
          >
            <td className="py-1 ps-5 text-[11px]">{grade.name}</td>
            <FigureCells figures={grade.figures} />
          </tr>
        ))}
    </>
  );
}

function FigureCells({
  figures,
  withBar,
}: {
  figures: ImeCompanyProductFigures;
  withBar?: boolean;
}) {
  const sold = figures.valueBillionToman > 0;
  return (
    <>
      <td className="py-1.5">
        {sold ? (
          <div className="space-y-1">
            <span className="font-semibold text-foreground">
              {billion(figures.valueBillionToman)}
            </span>
            {figures.sharePercent !== null && (
              <span className="ms-1 text-[11px] text-muted-foreground">
                {percent(figures.sharePercent)}
              </span>
            )}
            {withBar && <ShareBar value={figures.sharePercent} />}
          </div>
        ) : (
          <span className="text-[11px] text-muted-foreground">
            فروش نرفت
            {figures.unsoldOffers > 0 ? ` · ${formatNumber(figures.unsoldOffers)} عرضه` : ""}
          </span>
        )}
      </td>
      <td className="py-1.5">
        {figures.soldQuantity > 0 && figures.quantityUnit
          ? `${quantity(figures.soldQuantity)} ${figures.quantityUnit}`
          : "—"}
      </td>
      <td className="py-1.5 text-foreground">
        {figures.lastPrice !== null ? compactPriceText(figures.lastPrice, figures.priceUnit) : "—"}
      </td>
      <td className={cn("py-1.5", changeClass(figures.monthChangePercent))}>
        {figures.monthChangePercent !== null ? signedPercentText(figures.monthChangePercent) : "—"}
      </td>
      <td className="py-1.5">
        {figures.competitionPercent !== null ? signedPercentText(figures.competitionPercent) : "—"}
      </td>
      <td className="py-1.5">
        {figures.demandToSupply !== null ? ratio(figures.demandToSupply) : "—"}
      </td>
      <td className="py-1.5">{figures.lastTradeDateFa ?? figures.lastOfferDateFa ?? "—"}</td>
    </>
  );
}
