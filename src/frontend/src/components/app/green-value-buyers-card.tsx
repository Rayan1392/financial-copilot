import { ChevronDown, Gauge, Landmark, TrendingDown } from "lucide-react";
import { useId, useState, type KeyboardEvent } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  GREEN_VALUE_DEFINITION,
  GREEN_VALUE_HOLDER_TIMING_NOTE,
  GREEN_VALUE_NOT_ADVICE,
  GREEN_VALUE_TIMING_NOTE,
  HOLDER_ENTRY_NOTE,
  coverageLine,
  fundPortfolioQuestion,
  gaugesQuestion,
  buyAmountText,
  holderChangeText,
  majorShareholdersQuestion,
  windowLabel,
  priceText,
  ratioText,
  valuedOnText,
  type GreenValueBuyerRow,
  type GreenValueBuyersCard as GreenValueBuyersCardData,
  type GreenValueShareRow,
  type GreenValueView,
} from "@/lib/chat/green-value-buyers";
import { jalaliDayText } from "@/lib/chat/major-shareholders";
import { fundWeightText, jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 184: funds that bought today's all-green shares in the latest report month. Header with the two dates (the
 * valuation is today's, the purchases are the month's), the definition chips, four tiles, two tabs («به تفکیک سهم»,
 * «به تفکیک صندوق»), rows that open their details, the coverage and no-advice lines. Large bold symbols; colour always
 * comes with a word. Nothing scrolls sideways (rows wrap, names truncate; 360 px phones included). The answer picture
 * shows the by-share view without controls or details.
 */

const focusRing = "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";
const PICTURE_ROWS = 10;

export function GreenValueBuyersCard({
  data,
  view: controlledView,
  onViewChange,
  onAsk,
}: {
  data: GreenValueBuyersCardData;
  /** The tab shown; without it the card keeps its own, starting with «به تفکیک سهم». */
  view?: GreenValueView;
  onViewChange?: (view: GreenValueView) => void;
  /** Sends a follow-up question (a share's gauges, a fund's portfolio); without it there are no question buttons. */
  onAsk?: (question: string) => void;
}) {
  const picture = useIsAnswerPicture();
  const [ownView, setOwnView] = useState<GreenValueView>("shares");
  const view = picture ? "shares" : (controlledView ?? ownView);
  const tabsId = useId();
  const month = jalaliMonthLabel(data.periodEndJalali);
  const choose = (next: GreenValueView) => {
    setOwnView(next);
    onViewChange?.(next);
  };
  const coverage = coverageLine(data.coverage);
  const ask = picture ? undefined : onAsk;
  const holders = data.buyerKind === "major_holders";
  const title = holders ? "سهامداران عمدهٔ خریدار سهام سه‌سبز" : "صندوق‌های خریدار سهام سه‌سبز";

  return (
    <section
      className="min-w-0 space-y-4 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="green-value-buyers-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="text-sm font-semibold text-foreground">{title}</h3>
        <p className="text-[11px] leading-5 text-muted-foreground" data-testid="green-value-dates">
          ارزش‌گذاری: <span className="whitespace-nowrap">امروز، {valuedOnText(data)}</span> ·{" "}
          {holders ? (
            <>
              تغییر سهامداران:{" "}
              <span className="whitespace-nowrap">
                {windowLabel(data.window)}
                {data.periodEndJalali ? ` تا ${jalaliDayText(data.periodEndJalali)}` : ""}
              </span>{" "}
              ({persianCount(data.buyersInPeriod)} سهم با فهرست)
            </>
          ) : (
            <>
              خرید و فروش: <span className="whitespace-nowrap">گزارش {month}</span> (
              {persianCount(data.buyersInPeriod)} صندوق)
            </>
          )}
        </p>
        <ul className="flex flex-wrap gap-1.5 pt-1" aria-label="شرط سه‌سبز">
          {["P/E زیر میانگین", "P/S زیر میانگین", "قیمت زیر میانهٔ بازهٔ تعادلی"].map((label) => (
            <li
              key={label}
              className="inline-flex items-center gap-1 rounded-full bg-emerald/10 px-2 py-0.5 text-[11px] leading-5 text-emerald ring-1 ring-emerald/30"
            >
              <TrendingDown className="size-3" aria-hidden />
              {label}
            </li>
          ))}
        </ul>
      </header>

      <dl className="grid grid-cols-2 gap-2 sm:grid-cols-4" data-testid="green-value-tiles">
        <Tile label="سهم سه‌سبز امروز" value={persianCount(data.tiles.greenShares)} unit="سهم" />
        <Tile
          label={holders ? "خریده‌شده در بازه" : "خریده‌شده در ماه"}
          value={persianCount(data.tiles.greenSharesBought)}
          unit="سهم"
        />
        <Tile
          label={holders ? "سهامدار خریدار" : "صندوق خریدار"}
          value={persianCount(data.tiles.buyers)}
          unit={holders ? "سهامدار" : "صندوق"}
        />
        <Tile
          label={holders ? "ارزش خریدهای محاسبه‌پذیر" : "خرید خالص"}
          value={buyAmountText(data.tiles.netAmount)}
          unit="میلیارد تومان"
          tone="up"
        />
      </dl>

      {!picture && <ViewTabs id={tabsId} view={view} onChange={choose} data={data} />}

      <div
        role={picture ? undefined : "tabpanel"}
        id={`${tabsId}-panel`}
        aria-labelledby={picture ? undefined : `${tabsId}-${view}`}
        className="min-w-0"
      >
        {view === "shares" ? (
          <ShareRows data={data} picture={picture} onAsk={ask} holders={holders} />
        ) : (
          <BuyerRows data={data} onAsk={ask} holders={holders} />
        )}
      </div>

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{GREEN_VALUE_DEFINITION}</p>
        <p>{holders ? GREEN_VALUE_HOLDER_TIMING_NOTE : GREEN_VALUE_TIMING_NOTE}</p>
        {coverage && <p data-testid="green-value-coverage">{coverage}</p>}
        {holders && data.sharesWithoutLists > 0 && (
          <p data-testid="green-value-without-lists">
            {persianCount(data.sharesWithoutLists)} سهم سه‌سبز دو فهرست سهامداران برای مقایسه ندارد.
          </p>
        )}
        {holders && data.partialShares > 0 && (
          <p>
            {persianCount(data.partialShares)} سهم کمتر از این بازه پیگیری شده و از قدیمی‌ترین
            فهرستش مقایسه شد.
          </p>
        )}
        {holders && <p>{HOLDER_ENTRY_NOTE}</p>}
        {data.unresolvedNotCounted > 0 && (
          <p>
            {persianCount(data.unresolvedNotCounted)} ردیف گزارش صندوق‌ها بدون نماد است و شمرده نشد.
          </p>
        )}
        <p>{GREEN_VALUE_NOT_ADVICE}</p>
      </footer>
    </section>
  );
}

function Tile({
  label,
  value,
  unit,
  tone,
}: {
  label: string;
  value: string;
  unit: string;
  tone?: "up";
}) {
  return (
    <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd
        className={cn(
          "text-base font-semibold tabular-nums font-fanum",
          tone === "up" ? "text-emerald" : "text-foreground",
        )}
      >
        {value}
        <span className="ms-1 text-[10px] font-normal text-muted-foreground">{unit}</span>
      </dd>
    </div>
  );
}

function ViewTabs({
  id,
  view,
  onChange,
  data,
}: {
  id: string;
  view: GreenValueView;
  onChange: (view: GreenValueView) => void;
  data: GreenValueBuyersCardData;
}) {
  const tabs: { id: GreenValueView; label: string; count: number }[] = [
    { id: "shares", label: "به تفکیک سهم", count: data.tiles.greenSharesBought },
    {
      id: "buyers",
      label: data.buyerKind === "major_holders" ? "به تفکیک سهامدار" : "به تفکیک صندوق",
      count: data.tiles.buyers,
    },
  ];
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (!["ArrowLeft", "ArrowRight"].includes(event.key)) return;
    event.preventDefault();
    const next = view === "shares" ? "buyers" : "shares";
    onChange(next);
    document.getElementById(`${id}-${next}`)?.focus();
  };
  return (
    <div role="tablist" aria-label="نمای فهرست" className="flex gap-1.5">
      {tabs.map((tab) => {
        const active = tab.id === view;
        return (
          <button
            key={tab.id}
            id={`${id}-${tab.id}`}
            type="button"
            role="tab"
            aria-selected={active}
            aria-controls={`${id}-panel`}
            tabIndex={active ? 0 : -1}
            onClick={() => onChange(tab.id)}
            onKeyDown={onKeyDown}
            className={cn(
              "min-h-11 flex-1 rounded-lg px-3 py-1.5 text-xs leading-5 ring-1",
              active
                ? "bg-emerald/10 text-foreground ring-emerald/40"
                : "text-muted-foreground ring-hairline hover:text-foreground",
              focusRing,
            )}
          >
            {tab.label}
            <span className="ms-1 tabular-nums font-fanum text-muted-foreground">
              ({persianCount(tab.count)})
            </span>
          </button>
        );
      })}
    </div>
  );
}

function More({ count, noun }: { count: number; noun: string }) {
  if (count <= 0) return null;
  return (
    <p className="pt-1 text-[11px] leading-5 text-muted-foreground" data-testid="green-value-more">
      و {persianCount(count)} {noun} دیگر
    </p>
  );
}

function Bar({ value, max }: { value: number; max: number }) {
  const width = max > 0 ? Math.max(4, Math.round((value / max) * 100)) : 0;
  return (
    <div className="h-1 w-full rounded-full bg-emerald/15" aria-hidden>
      <div className="h-1 rounded-full bg-emerald" style={{ width: `${width}%` }} />
    </div>
  );
}

function GaugeChips({ row }: { row: GreenValueShareRow }) {
  const items = [
    { label: "P/E", now: ratioText(row.gauges.pe), middle: ratioText(row.gauges.peMean) },
    { label: "P/S", now: ratioText(row.gauges.ps), middle: ratioText(row.gauges.psMean) },
    {
      label: "قیمت",
      now: priceText(row.gauges.price),
      middle: priceText(row.gauges.equilibriumMedian),
    },
  ];
  return (
    <ul className="flex flex-wrap gap-1" aria-label={`عقربه‌های ${row.symbol}`}>
      {items.map((item) => (
        <li
          key={item.label}
          className="rounded-md bg-emerald/5 px-1.5 py-0.5 text-[10px] leading-4 text-muted-foreground ring-1 ring-emerald/20"
        >
          <span className="text-foreground">{item.label}</span>{" "}
          <span className="tabular-nums font-fanum text-emerald">{item.now}</span>
          <span className="mx-0.5">زیر</span>
          <span className="tabular-nums font-fanum">{item.middle}</span>
        </li>
      ))}
    </ul>
  );
}

function ShareRows({
  data,
  picture,
  onAsk,
  holders,
}: {
  data: GreenValueBuyersCardData;
  picture: boolean;
  onAsk?: (question: string) => void;
  holders: boolean;
}) {
  const buyerNoun = holders ? "سهامدار" : "صندوق";
  const [open, setOpen] = useState<string | null>(null);
  const rows = picture ? data.shares.slice(0, PICTURE_ROWS) : data.shares;
  const max = Math.max(...rows.map((row) => row.netAmount), 0);
  const more = data.moreShares + (data.shares.length - rows.length);
  return (
    <div>
      <ul className="divide-y divide-hairline" data-testid="green-value-shares">
        {rows.map((row) => {
          const expanded = !picture && open === row.isin;
          const detailsId = `green-share-${row.isin}`;
          return (
            <li key={row.isin} className="min-w-0 py-2">
              <div className="flex min-w-0 items-start gap-2">
                <div className="min-w-0 flex-1 space-y-1">
                  <div className="flex min-w-0 flex-wrap items-baseline gap-x-2">
                    <span className="text-[17px] font-bold leading-6 text-foreground">
                      {row.symbol}
                    </span>
                    <span className="truncate text-[11px] text-muted-foreground">
                      {row.companyName}
                    </span>
                  </div>
                  <GaugeChips row={row} />
                </div>
                <div className="shrink-0 text-end">
                  <div className="text-sm font-semibold tabular-nums font-fanum text-emerald">
                    {buyAmountText(row.netAmount)}
                    <span className="ms-1 text-[10px] font-normal text-muted-foreground">
                      میلیارد تومان
                    </span>
                  </div>
                  <div className="text-[11px] text-muted-foreground">
                    {persianCount(row.buyerCount)} {buyerNoun} خریدار
                  </div>
                </div>
              </div>
              <div className="mt-1.5">
                <Bar value={row.netAmount} max={max} />
              </div>
              {!picture && (
                <button
                  type="button"
                  aria-expanded={expanded}
                  aria-controls={detailsId}
                  onClick={() => setOpen(expanded ? null : row.isin)}
                  className={cn(
                    "mt-1 inline-flex min-h-9 items-center gap-1 rounded-md px-1.5 text-[11px] text-muted-foreground hover:text-foreground",
                    focusRing,
                  )}
                >
                  <ChevronDown
                    className={cn("size-3.5 transition-transform", expanded && "rotate-180")}
                    aria-hidden
                  />
                  {expanded ? "بستن" : holders ? "سهامداران خریدار" : "صندوق‌های خریدار"}
                </button>
              )}
              {expanded && (
                <div
                  id={detailsId}
                  className="mt-1 space-y-1 rounded-lg bg-emerald/5 p-2 ring-1 ring-emerald/30"
                >
                  <ul className="space-y-1">
                    {row.buyers.map((buyer) => (
                      <li key={buyer.key} className="flex min-w-0 items-center gap-2 text-xs">
                        <Landmark className="size-3.5 shrink-0 text-muted-foreground" aria-hidden />
                        <span className="min-w-0 flex-1 truncate font-semibold text-foreground">
                          {buyer.name}
                        </span>
                        <span className="shrink-0 tabular-nums font-fanum text-emerald">
                          {buyer.netAmount !== null
                            ? buyAmountText(buyer.netAmount)
                            : holderChangeText(buyer.change, buyer.percentDelta)}
                        </span>
                        <span className="w-14 shrink-0 text-end tabular-nums font-fanum text-muted-foreground">
                          {fundWeightText(buyer.endingWeight)}
                        </span>
                      </li>
                    ))}
                  </ul>
                  <p className="text-[10px] text-muted-foreground">
                    {holders
                      ? "ارزش خرید به میلیارد تومان یا نوع تغییر · درصد مالکیت اکنون"
                      : "خرید خالص به میلیارد تومان · وزن در پایان ماه"}
                  </p>
                  {onAsk && (
                    <button
                      type="button"
                      onClick={() => onAsk(gaugesQuestion(row.symbol))}
                      className={cn(
                        "inline-flex min-h-9 items-center gap-1 rounded-md px-2 text-xs text-emerald ring-1 ring-emerald/30",
                        focusRing,
                      )}
                    >
                      <Gauge className="size-3.5" aria-hidden />
                      گیج‌های ارزش‌گذاری {row.symbol}
                    </button>
                  )}
                  {onAsk && holders && (
                    <button
                      type="button"
                      onClick={() => onAsk(majorShareholdersQuestion(row.symbol))}
                      className={cn(
                        "ms-1.5 inline-flex min-h-9 items-center gap-1 rounded-md px-2 text-xs text-emerald ring-1 ring-emerald/30",
                        focusRing,
                      )}
                    >
                      <Landmark className="size-3.5" aria-hidden />
                      سهامداران عمده {row.symbol}
                    </button>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ul>
      <More count={more} noun="سهم" />
    </div>
  );
}

function BuyerRows({
  data,
  onAsk,
  holders,
}: {
  data: GreenValueBuyersCardData;
  onAsk?: (question: string) => void;
  holders: boolean;
}) {
  const [open, setOpen] = useState<string | null>(null);
  const max = Math.max(...data.buyers.map((row) => row.netAmount), 0);
  return (
    <div>
      <ul className="divide-y divide-hairline" data-testid="green-value-buyers">
        {data.buyers.map((row: GreenValueBuyerRow) => {
          const expanded = open === row.key;
          const detailsId = `green-buyer-${row.key}`;
          return (
            <li key={row.key} className="min-w-0 py-2">
              <button
                type="button"
                aria-expanded={expanded}
                aria-controls={detailsId}
                onClick={() => setOpen(expanded ? null : row.key)}
                className={cn(
                  "flex w-full min-w-0 items-start gap-2 rounded-md text-start",
                  focusRing,
                )}
              >
                <div className="min-w-0 flex-1">
                  <div className="truncate text-[17px] font-bold leading-6 text-foreground">
                    {row.name}
                  </div>
                  <div className="text-[11px] text-muted-foreground">
                    {persianCount(row.shareCount)} سهم سه‌سبز خرید
                  </div>
                </div>
                <div className="shrink-0 text-end text-sm font-semibold tabular-nums font-fanum text-emerald">
                  {buyAmountText(row.netAmount)}
                  <span className="ms-1 text-[10px] font-normal text-muted-foreground">
                    میلیارد تومان
                  </span>
                </div>
                <ChevronDown
                  className={cn(
                    "mt-1 size-4 shrink-0 text-muted-foreground transition-transform",
                    expanded && "rotate-180",
                  )}
                  aria-hidden
                />
              </button>
              <div className="mt-1.5">
                <Bar value={row.netAmount} max={max} />
              </div>
              {expanded && (
                <div
                  id={detailsId}
                  className="mt-2 space-y-1 rounded-lg bg-emerald/5 p-2 ring-1 ring-emerald/30"
                >
                  <ul className="flex flex-wrap gap-1.5">
                    {row.shares.map((share) => (
                      <li
                        key={share.symbol}
                        className="rounded-md bg-surface px-2 py-1 text-xs ring-1 ring-hairline"
                      >
                        <span className="font-bold text-foreground">{share.symbol}</span>{" "}
                        <span className="tabular-nums font-fanum text-emerald">
                          {share.netAmount !== null
                            ? buyAmountText(share.netAmount)
                            : holderChangeText(share.change, share.percentDelta)}
                        </span>
                      </li>
                    ))}
                  </ul>
                  <p className="text-[10px] text-muted-foreground">
                    {holders
                      ? "ارزش خرید به میلیارد تومان یا نوع تغییر"
                      : "خرید خالص به میلیارد تومان"}
                  </p>
                  {onAsk && row.symbol && (
                    <button
                      type="button"
                      onClick={() => onAsk(fundPortfolioQuestion(row.symbol!))}
                      className={cn(
                        "inline-flex min-h-9 items-center gap-1 rounded-md px-2 text-xs text-emerald ring-1 ring-emerald/30",
                        focusRing,
                      )}
                    >
                      <Landmark className="size-3.5" aria-hidden />
                      پرتفوی کامل این صندوق
                    </button>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ul>
      <More count={data.moreBuyers} noun={holders ? "سهامدار" : "صندوق"} />
    </div>
  );
}
