import { useContext, useState } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { FundPortfolioMonthLoaderContext } from "@/components/app/fund-portfolio-month-context";
import {
  FUND_CHANGE_WORD,
  fundAmount,
  fundDisplayName,
  fundMonth,
  fundShareChange,
  fundShares,
  fundSourceLine,
  fundWeight,
  holdingName,
  type FundHoldingChange,
  type FundPortfolioCard as FundPortfolioCardData,
  type FundPortfolioHolding,
} from "@/lib/chat/fund-portfolio";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 179: the monthly portfolio card of one fund. Sections in the order of the story: header with month chips,
 * summary tiles, asset mix, changes (four counters that filter), top holdings, source line. The server owns every
 * figure. Nothing scrolls sideways: rows wrap and names truncate within the card's width (360 px phones included).
 * Changes carry a sign, a colour and a word for screen readers, so nothing relies on colour alone. No advice wording.
 */

const TOP_HOLDINGS = 10;

type ChangeFilter = "NewEntry" | "FullExit" | "Increase" | "Decrease";

const FILTERS: ReadonlyArray<{
  id: ChangeFilter;
  label: string;
  count: (card: FundPortfolioCardData) => number;
}> = [
  { id: "NewEntry", label: "ورود", count: (card) => card.counts.newEntries },
  { id: "FullExit", label: "خروج", count: (card) => card.counts.fullExits },
  { id: "Increase", label: "افزایش", count: (card) => card.counts.increases },
  { id: "Decrease", label: "کاهش", count: (card) => card.counts.decreases },
];

const MIX: ReadonlyArray<{
  key: keyof FundPortfolioCardData["mix"];
  label: string;
  color: string;
}> = [
  { key: "equity", label: "سهام", color: "bg-emerald" },
  { key: "options", label: "اختیار معامله", color: "bg-gold" },
  { key: "fundUnits", label: "واحد صندوق", color: "bg-sky-500" },
  { key: "fixedIncome", label: "درآمد ثابت", color: "bg-violet-500" },
  { key: "deposits", label: "سپرده بانکی", color: "bg-slate-400" },
  { key: "other", label: "سایر", color: "bg-muted-foreground/40" },
];

export function FundPortfolioCard({
  data,
  onDataChange,
}: {
  data: FundPortfolioCardData;
  /** Called with the card of another month; the message keeps it so a shared picture shows the month on screen. */
  onDataChange?: (card: FundPortfolioCardData) => void;
}) {
  const picture = useIsAnswerPicture();
  const loadMonth = useContext(FundPortfolioMonthLoaderContext);
  const [filter, setFilter] = useState<ChangeFilter | null>(null);
  const [showAll, setShowAll] = useState(false);
  const [loading, setLoading] = useState<string | null>(null);
  const [monthError, setMonthError] = useState<string | null>(null);
  const name = fundDisplayName(data);
  const canSwitch = !picture && loadMonth !== null && onDataChange !== undefined;

  async function selectMonth(periodEnd: string) {
    if (!loadMonth || !onDataChange || periodEnd === data.periodEndDate || loading) return;
    setLoading(periodEnd);
    setMonthError(null);
    const result = await loadMonth(data.fundId, periodEnd);
    setLoading(null);
    if (result.ok) {
      setFilter(null);
      setShowAll(false);
      onDataChange(result.card);
    } else {
      setMonthError(
        result.code === "not_found"
          ? "گزارش این ماه دیگر در دسترس نیست."
          : "بارگذاری این ماه انجام نشد. دوباره امتحان کنید.",
      );
    }
  }

  const holdings = showAll || picture ? data.holdings : data.holdings.slice(0, TOP_HOLDINGS);
  return (
    <section
      className="min-w-0 space-y-4 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={`پرتفوی صندوق ${name}`}
      data-testid="fund-portfolio-card"
    >
      <header className="space-y-2">
        <div className="min-w-0">
          <h3 className="text-sm font-semibold text-foreground">
            پرتفوی صندوق {name} — {fundMonth(data.periodEndJalali)}
          </h3>
          {data.officialName || data.fundName !== name ? (
            <p className="truncate text-[11px] text-muted-foreground">{data.fundName}</p>
          ) : null}
        </div>
        {data.months.length > 1 && (
          <div className="flex flex-wrap gap-1.5" role="group" aria-label="ماه گزارش">
            {data.months.map((month) => {
              const selected = month.periodEndDate === data.periodEndDate;
              const label = fundMonth(month.periodEndJalali);
              return canSwitch ? (
                <button
                  key={month.periodEndDate}
                  type="button"
                  aria-pressed={selected}
                  disabled={loading !== null}
                  onClick={() => void selectMonth(month.periodEndDate)}
                  className={cn(
                    "min-h-8 rounded-full px-3 text-xs ring-1 transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
                    selected
                      ? "bg-emerald/15 font-semibold text-foreground ring-emerald/40"
                      : "text-muted-foreground ring-hairline hover:text-foreground",
                  )}
                >
                  {loading === month.periodEndDate ? `${label}…` : label}
                </button>
              ) : (
                <span
                  key={month.periodEndDate}
                  className={cn(
                    "rounded-full px-3 py-1 text-xs ring-1",
                    selected
                      ? "font-semibold text-foreground ring-emerald/40"
                      : "text-muted-foreground ring-hairline",
                  )}
                >
                  {label}
                </span>
              );
            })}
          </div>
        )}
        {monthError && (
          <p role="alert" className="text-xs text-rose">
            {monthError}
          </p>
        )}
      </header>

      <dl className="grid grid-cols-2 gap-2">
        <Tile label="کل دارایی‌ها" value={fundAmount(data.totalAssets)} unit="میلیارد تومان" />
        <Tile label="نمادها در پایان ماه" value={persianCount(data.holdingsCount)} />
        <Tile label="وزن ده نماد اول" value={fundWeight(data.topTenWeight)} />
        <Tile
          label="خرید / فروش ماه"
          value={`${fundAmount(data.purchases)} / ${fundAmount(data.sales)}`}
          unit="میلیارد تومان"
        />
      </dl>

      <AssetMix mix={data.mix} />

      <div className="space-y-2">
        <h4 className="text-xs font-semibold text-foreground">تغییرات نسبت به ابتدای ماه</h4>
        <div className="grid grid-cols-4 gap-1.5" role="group" aria-label="فیلتر تغییرات">
          {FILTERS.map((item) => {
            const active = filter === item.id;
            const content = (
              <>
                <span className="block text-sm font-semibold tabular-nums font-fanum text-foreground">
                  {persianCount(item.count(data))}
                </span>
                <span className="block text-[11px] text-muted-foreground">{item.label}</span>
              </>
            );
            return picture ? (
              <div key={item.id} className="rounded-lg py-1.5 text-center ring-1 ring-hairline">
                {content}
              </div>
            ) : (
              <button
                key={item.id}
                type="button"
                aria-pressed={active}
                onClick={() => setFilter(active ? null : item.id)}
                className={cn(
                  "min-h-11 rounded-lg py-1.5 text-center ring-1 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
                  active ? "bg-emerald/10 ring-emerald/40" : "ring-hairline",
                )}
              >
                {content}
              </button>
            );
          })}
        </div>
        {filter ? (
          <HoldingList
            title={`${FUND_CHANGE_WORD[filter]} (${persianCount(filtered(data, filter).length)})`}
            items={filtered(data, filter)}
            figure={filter === "FullExit" ? "sale" : "weight"}
          />
        ) : (
          <div className="space-y-3">
            <HoldingList title="ورود به پرتفوی" items={data.newEntries} figure="weight" />
            <HoldingList title="خروج کامل" items={data.fullExits} figure="sale" />
            <HoldingList title="بیشترین خرید ماه" items={data.topPurchases} figure="purchase" />
            <HoldingList title="بیشترین فروش ماه" items={data.topSales} figure="sale" />
          </div>
        )}
        {data.bonusShareLines > 0 && (
          <p className="text-[11px] leading-5 text-muted-foreground">
            سهام جایزهٔ افزایش سرمایه (خرید با بهای صفر) در خرید ماه شمرده نشده است.
          </p>
        )}
      </div>

      <div className="space-y-2">
        <h4 className="text-xs font-semibold text-foreground">
          {showAll || picture
            ? `همهٔ نمادها (${persianCount(data.holdings.length)})`
            : "ده نماد اول"}
        </h4>
        <ul className="divide-y divide-hairline">
          {holdings.map((holding) => (
            <HoldingRow key={holding.key} holding={holding} />
          ))}
        </ul>
        {!picture && data.holdings.length > TOP_HOLDINGS && (
          <button
            type="button"
            onClick={() => setShowAll((value) => !value)}
            className="min-h-10 text-xs font-medium text-emerald focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
          >
            {showAll ? "فقط ده نماد اول" : `نمایش همهٔ ${persianCount(data.holdings.length)} نماد`}
          </button>
        )}
      </div>

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{fundSourceLine(data)}</p>
        {data.unresolvedCount > 0 && (
          <p>
            {persianCount(data.unresolvedCount)} ردیف هنوز نماد ندارد و با نامی که در گزارش آمده
            نشان داده شده است.
          </p>
        )}
        {data.previousMonth.status === "mismatch" && (
          <p>
            ابتدای این گزارش برای {persianCount(data.previousMonth.mismatches)} نماد با پایان گزارش
            ماه قبل یکی نیست.
          </p>
        )}
      </footer>
    </section>
  );
}

function filtered(card: FundPortfolioCardData, change: ChangeFilter): FundPortfolioHolding[] {
  if (change === "FullExit") return card.fullExits;
  if (change === "NewEntry") return card.newEntries;
  return card.holdings.filter((holding) => holding.change === change);
}

function Tile({ label, value, unit }: { label: string; value: string; unit?: string }) {
  return (
    <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className="text-sm font-semibold tabular-nums font-fanum text-foreground">
        {value}
        {unit && <span className="ms-1 text-[10px] font-normal text-muted-foreground">{unit}</span>}
      </dd>
    </div>
  );
}

function AssetMix({ mix }: { mix: FundPortfolioCardData["mix"] }) {
  const parts = MIX.filter((part) => mix[part.key] > 0.0005);
  return (
    <div className="space-y-1.5">
      <h4 className="text-xs font-semibold text-foreground">ترکیب دارایی‌ها</h4>
      <div className="flex h-2.5 w-full overflow-hidden rounded-full bg-muted" aria-hidden="true">
        {parts.map((part) => (
          <div key={part.key} className={part.color} style={{ width: `${mix[part.key] * 100}%` }} />
        ))}
      </div>
      <ul className="flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted-foreground">
        {parts.map((part) => (
          <li key={part.key} className="inline-flex items-center gap-1">
            <span className={cn("size-2 shrink-0 rounded-sm", part.color)} aria-hidden="true" />
            {part.label}{" "}
            <span className="tabular-nums font-fanum text-foreground">
              {fundWeight(mix[part.key])}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

function HoldingList({
  title,
  items,
  figure,
}: {
  title: string;
  items: FundPortfolioHolding[];
  figure: "weight" | "sale" | "purchase";
}) {
  if (items.length === 0) return null;
  return (
    <div className="space-y-1">
      <p className="text-[11px] font-medium text-muted-foreground">{title}</p>
      <ul className="flex flex-wrap gap-1.5">
        {items.map((item) => (
          <li
            key={item.key}
            className="inline-flex max-w-full items-center gap-1 rounded-md bg-muted/50 px-2 py-1 text-xs"
          >
            <span className="truncate text-foreground">{holdingName(item)}</span>
            {!item.isResolved && <UnresolvedTag />}
            <span className="shrink-0 tabular-nums font-fanum text-muted-foreground">
              {figure === "weight"
                ? fundWeight(item.endingWeight)
                : `${fundAmount(figure === "sale" ? item.saleAmount : item.purchaseAmount)} میلیارد تومان`}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

const CHANGE_TONE: Partial<Record<FundHoldingChange, string>> = {
  NewEntry: "text-emerald",
  Increase: "text-emerald",
  Decrease: "text-rose",
  FullExit: "text-rose",
};

function HoldingRow({ holding }: { holding: FundPortfolioHolding }) {
  const change =
    holding.change === "NewEntry" ? "جدید" : fundShareChange(holding.quantityChangePercent);
  return (
    <li className="flex min-w-0 items-center gap-2 py-1.5 text-xs">
      <div className="min-w-0 flex-1">
        <div className="flex min-w-0 items-center gap-1">
          <span className="truncate font-medium text-foreground">{holdingName(holding)}</span>
          {!holding.isResolved && <UnresolvedTag />}
        </div>
        <p className="truncate text-[11px] tabular-nums font-fanum text-muted-foreground">
          {fundShares(holding.endingQuantity)} سهم · {fundAmount(holding.endingValue)} میلیارد تومان
        </p>
      </div>
      {change && holding.change !== "Unchanged" && (
        <span
          className={cn("shrink-0 tabular-nums font-fanum", CHANGE_TONE[holding.change])}
          dir="ltr"
        >
          {change}
          <span className="sr-only"> {FUND_CHANGE_WORD[holding.change]} تعداد سهم</span>
        </span>
      )}
      <span className="w-12 shrink-0 text-end font-semibold tabular-nums font-fanum text-foreground">
        {fundWeight(holding.endingWeight)}
      </span>
    </li>
  );
}

function UnresolvedTag() {
  return (
    <span className="shrink-0 rounded bg-gold/15 px-1 text-[10px] text-muted-foreground">
      نام گزارش
    </span>
  );
}
