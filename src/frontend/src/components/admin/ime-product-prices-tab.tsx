import { useState } from "react";
import { CartesianGrid, Line, LineChart, Tooltip, XAxis, YAxis } from "recharts";
import { PackageSearch, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ChartContainer, type ChartConfig } from "@/components/ui/chart";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type ImePriceBucket,
  type ImePriceSeries,
  type ImeProductPriceResult,
  getImeProductPrices,
} from "@/integrations/financial-copilot/ime-admin-client";
import { faNumber } from "./data-ops-labels";
import { describeTechnicalDataError, faDate } from "./technical-data-format";
import { faBillionToman, faChange, yearMonthLabel } from "./ime-data-format";
import {
  EmptyState,
  ErrorText,
  LoadingBlocks,
  OpsHead,
  SectionCard,
  StatTile,
  opsCell,
  opsNumericCell,
} from "./data-ops-ui";

// Feature 208 Slice A (A5): admin check of a company's product prices on the commodity exchange before the chat answer
// is turned on. Symbol → the company's products (chips) → daily chart of the sale price and base price, and a monthly
// table with competition, demand ÷ supply and tonnage. Cash, credit, forward and export lines are kept apart.

const BUCKET_LABEL: Record<ImePriceBucket, string> = {
  Cash: "نقدی",
  Credit: "نسیه",
  Forward: "سلف",
  Export: "صادراتی",
  Other: "سایر",
};

const STATUS_TEXT: Record<string, string> = {
  CompanyNotFound: "این نماد به تولیدکننده‌ای در بورس کالا نگاشت نشده است.",
  NoGoods: "این شرکت در ۱۲ ماه گذشته معامله‌ای در بورس کالا ندارد.",
  ProductNotFound: "این محصول میان کالاهای شرکت پیدا نشد؛ یکی از محصولات زیر را انتخاب کنید.",
};

const chartConfig = {
  price: { label: "قیمت فروش", color: "#059669" },
  basePrice: { label: "قیمت پایه", color: "#64748b" },
} satisfies ChartConfig;

const faPrice = (value: number | null | undefined) =>
  value == null ? "—" : value.toLocaleString("fa-IR", { maximumFractionDigits: 0 });

export function ImeProductPricesTab() {
  const [symbol, setSymbol] = useState("");
  const [data, setData] = useState<ImeProductPriceResult | null>(null);
  const [product, setProduct] = useState<string | null>(null);
  const [bucket, setBucket] = useState<ImePriceBucket>("Cash");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = async (nextSymbol: string, nextProduct: string | null) => {
    if (!nextSymbol.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const result = await getImeProductPrices({
        symbol: nextSymbol.trim(),
        product: nextProduct ?? undefined,
      });
      setData(result);
      setProduct(nextProduct);
      setBucket(result.series[0]?.bucket ?? "Cash");
    } catch (caught) {
      setData(null);
      setError(
        String(caught).includes("404")
          ? STATUS_TEXT.CompanyNotFound
          : describeTechnicalDataError(caught),
      );
    } finally {
      setBusy(false);
    }
  };

  const series = data?.series.find((line) => line.bucket === bucket) ?? data?.series[0] ?? null;

  return (
    <div className="space-y-4">
      <form
        className="flex flex-wrap items-center gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          void load(symbol, null);
        }}
      >
        <div className="relative w-56">
          <Search className="pointer-events-none absolute start-2.5 top-2.5 size-4 text-slate-400" />
          <Input
            value={symbol}
            onChange={(event) => setSymbol(event.target.value)}
            placeholder="نماد، مثلاً کگهر"
            className="ps-8"
            aria-label="نماد شرکت"
          />
        </div>
        <Button type="submit" size="sm" variant="outline" disabled={busy || !symbol.trim()}>
          محصولات
        </Button>
      </form>

      {error && <ErrorText>{error}</ErrorText>}
      {busy && !data && <LoadingBlocks count={2} />}

      {data && (
        <>
          {data.status !== "Ok" && STATUS_TEXT[data.status] && (
            <p className="text-sm text-slate-600">{STATUS_TEXT[data.status]}</p>
          )}
          {data.products.length > 0 && (
            <ul className="flex flex-wrap gap-1.5" aria-label="محصولات شرکت">
              {data.products.map((item) => {
                const current = data.product?.key === item.key;
                return (
                  <li key={item.key}>
                    <button
                      type="button"
                      onClick={() => void load(symbol, item.key)}
                      aria-current={current || undefined}
                      title={item.names.join("، ")}
                      className={`rounded-full px-3 py-1 text-xs ring-1 ${current ? "bg-emerald-50 text-emerald-800 ring-emerald-300" : "text-slate-600 ring-slate-200 hover:bg-slate-50"}`}
                    >
                      {item.label}
                      <span className="ms-1 text-[10px] text-slate-400">
                        {faBillionToman(item.valueThousandRial)}
                      </span>
                    </button>
                  </li>
                );
              })}
            </ul>
          )}
          {product && data.product && data.product.names.length > 1 && (
            <ul className="flex flex-wrap gap-1.5" aria-label="گریدها">
              {data.product.names.map((name) => (
                <li key={name}>
                  <button
                    type="button"
                    onClick={() => void load(symbol, name)}
                    aria-current={
                      data.goodsNames.length === 1 && data.goodsNames[0] === name ? true : undefined
                    }
                    className="rounded-full px-2.5 py-0.5 text-[11px] text-slate-600 ring-1 ring-slate-200 hover:bg-slate-50"
                  >
                    {name}
                  </button>
                </li>
              ))}
            </ul>
          )}
          {product && data.series.length === 0 && data.status === "Ok" && (
            <EmptyState
              icon={PackageSearch}
              title="در این بازه فروشی برای این محصول ثبت نشده است."
            />
          )}
          {series && <SeriesView data={data} series={series} onBucket={setBucket} />}
        </>
      )}
    </div>
  );
}

function SeriesView({
  data,
  series,
  onBucket,
}: {
  data: ImeProductPriceResult;
  series: ImePriceSeries;
  onBucket: (bucket: ImePriceBucket) => void;
}) {
  const last = series.days.at(-1) ?? null;
  const lastMonth = series.months.at(-1) ?? null;
  const previousMonth = series.months.at(-2) ?? null;
  const monthChange =
    lastMonth?.price != null && previousMonth?.price
      ? ((lastMonth.price - previousMonth.price) / previousMonth.price) * 100
      : null;
  const rows = series.days.map((day) => ({
    date: faDate(day.from),
    price: day.price,
    basePrice: day.basePrice,
  }));

  return (
    <SectionCard
      title={`${data.product?.label ?? data.goodsNames.join("، ")} · ${data.company?.companySymbol ?? data.company?.name ?? ""}`}
      description={`${faDate(data.from)} تا ${faDate(data.to)} · قیمت به ${series.priceUnit}`}
      actions={
        data.series.length > 1 ? (
          <div className="flex gap-1" role="group" aria-label="نوع معامله">
            {data.series.map((line) => (
              <Button
                key={`${line.bucket}-${line.sourceUnit}-${line.currency}`}
                type="button"
                size="sm"
                variant={line === series ? "default" : "outline"}
                onClick={() => onBucket(line.bucket)}
              >
                {BUCKET_LABEL[line.bucket]}
              </Button>
            ))}
          </div>
        ) : undefined
      }
    >
      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
          <StatTile
            label="آخرین معامله"
            value={faPrice(last?.price)}
            hint={last ? faDate(last.from) : undefined}
          />
          <StatTile
            label="رقابت آخرین روز"
            value={last?.competitionPercent == null ? "—" : faChange(last.competitionPercent)}
            hint={last?.basePrice != null ? `پایه: ${faPrice(last.basePrice)}` : undefined}
          />
          <StatTile
            label="میانگین ماه آخر"
            value={faPrice(lastMonth?.price)}
            hint={monthChange == null ? undefined : `${faChange(monthChange)} نسبت به ماه قبل`}
          />
          <StatTile
            label={`فروش ماه آخر (${series.quantityUnit})`}
            value={faNumber(Math.round(lastMonth?.soldQuantity ?? 0))}
            hint={
              lastMonth?.demandToSupply != null
                ? `تقاضا ÷ عرضه: ${lastMonth.demandToSupply.toLocaleString("fa-IR")}`
                : undefined
            }
          />
        </div>

        {rows.length > 1 && (
          <div dir="ltr" aria-label="نمودار قیمت روزانه">
            <ChartContainer config={chartConfig} className="aspect-auto h-64 w-full">
              <LineChart data={rows} margin={{ top: 8, right: 8, bottom: 0, left: 8 }}>
                <CartesianGrid strokeDasharray="3 3" vertical={false} />
                <XAxis dataKey="date" tick={{ fontSize: 10 }} minTickGap={32} tickLine={false} />
                <YAxis
                  tick={{ fontSize: 10 }}
                  width={84}
                  tickLine={false}
                  axisLine={false}
                  tickFormatter={(value: number) => faPrice(value)}
                  domain={["auto", "auto"]}
                />
                <Tooltip formatter={(value: number) => faPrice(value)} />
                <Line
                  type="monotone"
                  dataKey="price"
                  name="قیمت فروش"
                  stroke="var(--color-price)"
                  dot={false}
                  strokeWidth={2}
                  connectNulls
                />
                <Line
                  type="monotone"
                  dataKey="basePrice"
                  name="قیمت پایه"
                  stroke="var(--color-basePrice)"
                  dot={false}
                  strokeDasharray="4 3"
                  connectNulls
                />
              </LineChart>
            </ChartContainer>
          </div>
        )}

        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead>ماه</OpsHead>
              <OpsHead numeric>میانگین قیمت</OpsHead>
              <OpsHead numeric>کمترین – بیشترین</OpsHead>
              <OpsHead numeric>قیمت پایه</OpsHead>
              <OpsHead numeric>رقابت</OpsHead>
              <OpsHead numeric>تقاضا ÷ عرضه</OpsHead>
              <OpsHead numeric>فروش ({series.quantityUnit})</OpsHead>
              <OpsHead numeric>ارزش</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {[...series.months].reverse().map((month) => (
              <TableRow key={month.yearMonth}>
                <TableCell className={opsCell}>{yearMonthLabel(month.yearMonth)}</TableCell>
                <TableCell className={opsNumericCell}>{faPrice(month.price)}</TableCell>
                <TableCell className={opsNumericCell}>
                  {faPrice(month.minPrice)} – {faPrice(month.maxPrice)}
                </TableCell>
                <TableCell className={opsNumericCell}>{faPrice(month.basePrice)}</TableCell>
                <TableCell className={opsNumericCell}>
                  {faChange(month.competitionPercent)}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {month.demandToSupply == null
                    ? "—"
                    : month.demandToSupply.toLocaleString("fa-IR")}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faNumber(Math.round(month.soldQuantity))}
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faBillionToman(month.valueThousandRial)}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
    </SectionCard>
  );
}
