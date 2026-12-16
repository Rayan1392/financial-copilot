import {
  CartesianGrid,
  ComposedChart,
  Line,
  ResponsiveContainer,
  Scatter,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { Tags } from "lucide-react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { ImeCompanyProductsCard } from "@/components/app/ime-company-products-card";
import { signedPercentText } from "@/lib/chat/ime-sales-preview";
import {
  BUCKET_LABEL_FA,
  chartRows,
  monthOfLabel,
  priceText,
  trendQuestion,
  type ImeProductPriceCard as ImePriceCardData,
  type ImeProductPriceSeries,
} from "@/lib/chat/ime-product-price";
import { formatNumber, toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 208 Slice B (B4): a company's product price on the commodity exchange. Header with the product and the
 * window, headline tiles (last trade, month average and change, competition, demand ÷ supply), a daily chart of the
 * cash price with the base price (dashed) and the Codal monthly rate (dots) when it matches, the last months, other
 * lines (credit, forward, export) apart, grade chips, and the disclaimer. The product list mode shows the company's
 * products as chips. Everything wraps at 360 px; the server owns every number.
 */

const COLORS = { price: "#059669", base: "#64748b", codal: "#d97706" };
/** The share picture is 560 px wide; the card pads 12 px on each side. */
const PICTURE_CHART_WIDTH = 536;

type AskHandler = (question: string) => void;

export function ImeProductPriceCard({
  data,
  onAsk,
}: {
  data: ImePriceCardData;
  onAsk?: AskHandler;
}) {
  if (data.mode === "CompanyProducts" && data.companyProducts)
    return <ImeCompanyProductsCard data={data} onAsk={onAsk} />;
  return data.mode === "ProductList" ? (
    <ProductList data={data} onAsk={onAsk} />
  ) : (
    <Trend data={data} onAsk={onAsk} />
  );
}

function Shell({
  title,
  data,
  children,
}: {
  title: string;
  data: ImePriceCardData;
  children: React.ReactNode;
}) {
  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="ime-product-price-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="flex flex-wrap items-center gap-1 text-sm font-semibold text-foreground">
          <Tags className="size-4 text-emerald" aria-hidden />
          {title}
          <span className="text-xs font-normal text-muted-foreground">({data.companyName})</span>
        </h3>
        <p className="text-[11px] leading-5 text-muted-foreground">
          {data.fromLabelFa} تا {data.toLabelFa}
        </p>
      </header>
      {data.noteFa && <p className="text-xs leading-5 text-foreground">{data.noteFa}</p>}
      {children}
      <p className="text-[11px] leading-5 text-muted-foreground">{data.disclaimerFa}</p>
    </section>
  );
}

function Chip({ label, question, onAsk }: { label: string; question: string; onAsk?: AskHandler }) {
  return onAsk ? (
    <button
      type="button"
      className="rounded-full bg-background/60 px-2.5 py-1 text-[11px] text-foreground ring-1 ring-hairline hover:bg-emerald/10"
      onClick={() => onAsk(question)}
    >
      {label}
    </button>
  ) : (
    <span className="rounded-full bg-background/60 px-2.5 py-1 text-[11px] text-foreground ring-1 ring-hairline">
      {label}
    </span>
  );
}

function Tile({ label, value, hint }: { label: string; value: string; hint?: string | null }) {
  return (
    <div className="min-w-0 rounded-lg bg-background/60 p-2 ring-1 ring-hairline">
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className="text-sm font-semibold text-foreground">{value}</dd>
      {hint && <dd className="text-[11px] leading-5 text-muted-foreground">{hint}</dd>}
    </div>
  );
}

function Trend({ data, onAsk }: { data: ImePriceCardData; onAsk?: AskHandler }) {
  const picture = useIsAnswerPicture();
  const main = data.mainSeries!;
  const summary = data.summary;
  const unit = main.priceUnit;
  const rows = chartRows(data);
  const months = main.months.filter((point) => point.price !== null).slice(-6);
  const codal = new Map(data.codalRates.map((point) => [point.yearMonth, point.rateToman]));
  const title = `قیمت ${data.productLabel ?? "محصول"} ${data.symbol} در بورس کالا`;
  // A picture is drawn off screen at a fixed width, where a measuring container would still be empty.
  const chart = (size: { width?: number; height?: number }) => (
    <ComposedChart data={rows} {...size} margin={{ top: 8, right: 8, bottom: 0, left: 8 }}>
      <CartesianGrid strokeDasharray="3 3" className="stroke-hairline" vertical={false} />
      <XAxis
        dataKey="key"
        tickFormatter={(_, index) => rows[index]?.label ?? ""}
        minTickGap={24}
        fontSize={10}
      />
      <YAxis
        width={64}
        fontSize={10}
        domain={["auto", "auto"]}
        tickFormatter={(value: number) =>
          formatNumber(value / 1_000_000, { maximumFractionDigits: 1 }) + "M"
        }
      />
      <Tooltip
        formatter={(value: number, name: string) => [priceText(value), name]}
        labelFormatter={(label: string) => label}
      />
      <Line
        type="monotone"
        dataKey="price"
        name="قیمت فروش"
        stroke={COLORS.price}
        dot={false}
        strokeWidth={2}
        connectNulls
        isAnimationActive={!picture}
      />
      <Line
        type="monotone"
        dataKey="basePrice"
        name="قیمت پایه"
        stroke={COLORS.base}
        strokeDasharray="4 3"
        dot={false}
        connectNulls
        isAnimationActive={!picture}
      />
      {data.codalRates.length > 0 && (
        <Scatter dataKey="codal" name="نرخ کدال" fill={COLORS.codal} isAnimationActive={!picture} />
      )}
    </ComposedChart>
  );

  return (
    <Shell title={title} data={data}>
      {summary && (
        <dl className="grid grid-cols-2 gap-2 sm:grid-cols-4" data-testid="ime-price-summary">
          <Tile
            label={`آخرین معامله (${summary.lastTradeDateFa})`}
            value={priceText(summary.lastPrice)}
            hint={unit}
          />
          <Tile
            label={`میانگین ${summary.lastMonthLabelFa}`}
            value={summary.lastMonthPrice === null ? "—" : priceText(summary.lastMonthPrice)}
            hint={
              summary.monthChangePercent !== null && summary.previousMonthLabelFa
                ? `${signedPercentText(summary.monthChangePercent)} نسبت به ${summary.previousMonthLabelFa}`
                : null
            }
          />
          <Tile
            label="رقابت (بالاتر از پایه)"
            value={
              summary.lastMonthCompetitionPercent === null
                ? "—"
                : signedPercentText(summary.lastMonthCompetitionPercent)
            }
            hint={
              summary.lastMonthDemandToSupply === null
                ? null
                : `تقاضا به عرضه: ${formatNumber(summary.lastMonthDemandToSupply, { maximumFractionDigits: 2 })} برابر`
            }
          />
          <Tile
            label={`تغییر از ${summary.firstMonthLabelFa}`}
            value={
              summary.windowChangePercent === null
                ? "—"
                : signedPercentText(summary.windowChangePercent)
            }
            hint={
              summary.lastMonthSoldQuantity > 0
                ? `فروش ${summary.lastMonthLabelFa}: ${formatNumber(Math.round(summary.lastMonthSoldQuantity))} ${main.quantityUnit}`
                : null
            }
          />
        </dl>
      )}

      {rows.length > 1 && (
        <div className="h-56 w-full min-w-0" dir="ltr" data-testid="ime-price-chart">
          {picture ? (
            <>{chart({ width: PICTURE_CHART_WIDTH, height: 224 })}</>
          ) : (
            <ResponsiveContainer width="100%" height="100%">
              {chart({})}
            </ResponsiveContainer>
          )}
        </div>
      )}
      <p className="flex flex-wrap gap-3 text-[11px] text-muted-foreground">
        <span style={{ color: COLORS.price }}>● قیمت فروش {BUCKET_LABEL_FA[main.bucket]}</span>
        <span style={{ color: COLORS.base }}>┄ قیمت پایه</span>
        {data.codalRates.length > 0 && <span style={{ color: COLORS.codal }}>● نرخ فروش کدال</span>}
        <span>({unit})</span>
      </p>

      {months.length > 1 && (
        <table className="w-full text-xs" data-testid="ime-price-months">
          <thead>
            <tr className="text-[11px] text-muted-foreground">
              <th className="py-1 text-start font-normal">ماه</th>
              <th className="py-1 text-start font-normal">میانگین</th>
              <th className="py-1 text-start font-normal">رقابت</th>
              {codal.size > 0 && <th className="py-1 text-start font-normal">کدال</th>}
            </tr>
          </thead>
          <tbody>
            {months.map((point) => (
              <tr key={point.yearMonth} className="border-t border-hairline">
                <td className="py-1">{monthLabel(point.yearMonth, data)}</td>
                <td className="py-1 tabular-nums">
                  {point.price === null ? "—" : priceText(point.price)}
                </td>
                <td className="py-1">
                  {point.competitionPercent === null
                    ? "—"
                    : signedPercentText(point.competitionPercent)}
                </td>
                {codal.size > 0 && (
                  <td className="py-1 tabular-nums">
                    {codal.has(point.yearMonth) ? priceText(codal.get(point.yearMonth)!) : "—"}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {data.otherSeries.length > 0 && (
        <ul
          className="space-y-0.5 text-xs leading-5 text-foreground"
          data-testid="ime-price-others"
        >
          {data.otherSeries.map((series) => (
            <OtherLine
              key={`${series.bucket}-${series.currency ?? ""}-${series.quantityUnit}`}
              series={series}
            />
          ))}
        </ul>
      )}

      {data.grades.length > 1 && (
        <div className="flex flex-wrap gap-1.5" data-testid="ime-price-grades">
          {data.grades.map((grade) => (
            <Chip
              key={grade}
              label={grade}
              question={trendQuestion(grade, data.symbol)}
              onAsk={onAsk}
            />
          ))}
        </div>
      )}

      {data.codalNoteFa && (
        <p className="text-[11px] leading-5 text-muted-foreground">{data.codalNoteFa}</p>
      )}
    </Shell>
  );
}

function OtherLine({ series }: { series: ImeProductPriceSeries }) {
  const last = [...series.months].reverse().find((point) => point.price !== null);
  if (!last || last.price === null) return null;
  const currency = series.bucket === "Export" && series.currency ? `، ${series.currency}` : "";
  return (
    <li>
      {BUCKET_LABEL_FA[series.bucket]}
      {currency}: {priceText(last.price)} {series.priceUnit}
    </li>
  );
}

function ProductList({ data, onAsk }: { data: ImePriceCardData; onAsk?: AskHandler }) {
  return (
    <Shell title={`محصولات ${data.symbol} در بورس کالا`} data={data}>
      <ul className="space-y-1.5" data-testid="ime-product-list">
        {data.products.map((item) => (
          <li key={item.key} className="flex flex-wrap items-center justify-between gap-2 text-xs">
            <Chip
              label={item.label}
              question={trendQuestion(item.label, data.symbol)}
              onAsk={onAsk}
            />
            <span className="text-[11px] text-muted-foreground">
              {item.lastPrice !== null && item.priceUnit
                ? `${priceText(item.lastPrice)} ${item.priceUnit}`
                : ""}
              {item.lastTradeDateFa ? ` · ${item.lastTradeDateFa}` : ""}
            </span>
          </li>
        ))}
      </ul>
    </Shell>
  );
}

function monthLabel(yearMonth: number, data: ImePriceCardData): string {
  const codal = data.codalRates.find((point) => point.yearMonth === yearMonth);
  return codal
    ? codal.monthLabelFa
    : `${monthOfLabel(yearMonth)} ${toPersianNumerals(Math.floor(yearMonth / 100))}`;
}
