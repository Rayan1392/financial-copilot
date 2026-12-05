import { useContext, useState } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  CauseTag,
  FundPortfolioChanges,
  UnresolvedTag,
} from "@/components/app/fund-portfolio-changes";
import { FundPortfolioMonthLoaderContext } from "@/components/app/fund-portfolio-month-context";
import {
  FUND_CAUSE_WORD,
  FUND_CHANGE_WORD,
  equityLabel,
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
  type FundPortfolioClosedTrades,
  type FundPortfolioHolding,
} from "@/lib/chat/fund-portfolio";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 179: the monthly portfolio card of one fund. Sections in the order of the story: header with month chips,
 * summary tiles, asset mix, changes (`FundPortfolioChanges`: counters that filter, entries and exits board, purchases
 * and sales on one scale, details on click), top holdings, source line. The server owns every
 * figure. Nothing scrolls sideways: rows wrap and names truncate within the card's width (360 px phones included).
 * Changes carry a sign, a colour and a word for screen readers, so nothing relies on colour alone. No advice wording.
 * The answer picture keeps the top part and the change boxes and leaves out the holdings list (`picture-top-part`).
 * Change portfolio-accuracy (BUG-107): amounts take their unit from the size, concentration is shown per instrument
 * and per issuer, round trips have a block of their own, and a holding moved by a capital increase or an identifier
 * transfer says so instead of looking bought or sold.
 */

const TOP_HOLDINGS = 10;

const MIX: ReadonlyArray<{
  key: Exclude<keyof FundPortfolioCardData["mix"], "equityIncludesRights">;
  label: string;
  color: string;
}> = [
  { key: "equity", label: "سهام", color: "bg-emerald" },
  { key: "options", label: "اختیار معامله", color: "bg-gold" },
  { key: "fundUnits", label: "واحد صندوق", color: "bg-sky-500" },
  { key: "fixedIncome", label: "درآمد ثابت", color: "bg-violet-500" },
  { key: "commodityCertificates", label: "گواهی سپرده کالایی", color: "bg-amber-500" },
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

  const holdings = showAll ? data.holdings : data.holdings.slice(0, TOP_HOLDINGS);
  const instruments = data.instrumentConcentration ?? {
    count: data.holdingsCount,
    topTenWeight: data.topTenWeight,
  };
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

      {data.completenessIssues && data.completenessIssues.length > 0 && (
        <p
          role="note"
          className="rounded-lg border border-gold/40 bg-gold/10 px-3 py-2 text-xs leading-5 text-foreground"
        >
          این گزارش با جمع کل فایل کدال نمی‌خواند؛ ارقام ممکن است ناقص باشد.
        </p>
      )}

      <dl className="grid grid-cols-2 gap-2">
        <Tile label="کل دارایی‌ها" value={fundAmount(data.totalAssets)} />
        <Tile
          label="خرید / فروش ماه"
          value={fundAmount(data.purchases)}
          detail={`فروش ${fundAmount(data.sales)}`}
        />
        <Tile
          label="تمرکز بر اساس نماد"
          value={`${persianCount(instruments.count)} نماد`}
          detail={`ده نماد اول ${fundWeight(instruments.topTenWeight)}`}
        />
        {data.issuerConcentration ? (
          <Tile
            label="تمرکز بر اساس شرکت ناشر"
            value={`${persianCount(data.issuerConcentration.count)} ناشر`}
            detail={`ده ناشر اول ${fundWeight(data.issuerConcentration.topTenWeight)}`}
          />
        ) : null}
      </dl>
      {data.issuerConcentration && (
        <p className="text-[11px] leading-5 text-muted-foreground">
          در تمرکز بر اساس نماد، سهم عادی و حق تقدم یک شرکت جدا شمرده می‌شوند؛ در تمرکز بر اساس شرکت
          ناشر با هم. وزن‌ها سهم از کل دارایی‌های صندوق‌اند.
        </p>
      )}

      <AssetMix mix={data.mix} equity={equityLabel(data)} />
      {data.commodityCertificates && data.commodityCertificates.length > 0 && (
        <CommodityList items={data.commodityCertificates} />
      )}

      {/* A new month (another report) starts the changes section afresh: no filter, no open details. */}
      <FundPortfolioChanges key={data.reportId} data={data} picture={picture} />

      {data.closedWithinPeriod && data.closedWithinPeriod.count > 0 && (
        <ClosedTrades closed={data.closedWithinPeriod} />
      )}

      {/* The picture ends with the change boxes; the holdings list is on screen only (change `picture-top-part`). */}
      {!picture && (
        <div className="space-y-2">
          <h4 className="text-xs font-semibold text-foreground">
            {showAll ? `همهٔ نمادها (${persianCount(data.holdings.length)})` : "ده نماد اول"}
          </h4>
          <ul className="divide-y divide-hairline">
            {holdings.map((holding) => (
              <HoldingRow key={holding.key} holding={holding} />
            ))}
          </ul>
          {data.holdings.length > TOP_HOLDINGS && (
            <button
              type="button"
              onClick={() => setShowAll((value) => !value)}
              className="min-h-10 text-xs font-medium text-emerald focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
            >
              {showAll
                ? "فقط ده نماد اول"
                : `نمایش همهٔ ${persianCount(data.holdings.length)} نماد`}
            </button>
          )}
        </div>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{fundSourceLine(data)}</p>
        {data.unresolvedCount > 0 && (
          <p>
            {persianCount(data.unresolvedCount)} ردیف هنوز نماد ندارد و با نامی که در گزارش آمده
            نشان داده شده است.
          </p>
        )}
        {data.dataQuality && data.dataQuality.length > 0 && (
          <p>
            اعداد {persianCount(data.dataQuality.length)} ردیف در خود گزارش با هم نمی‌خواند؛ علت
            تغییر آن‌ها «نامشخص» نشان داده شده است.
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

function Tile({ label, value, detail }: { label: string; value: string; detail?: string }) {
  return (
    <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className="text-sm font-semibold tabular-nums font-fanum text-foreground">
        {value}
        {detail && (
          <span className="block text-[11px] font-normal text-muted-foreground">{detail}</span>
        )}
      </dd>
    </div>
  );
}

/** Change portfolio-accuracy: holdings bought and sold within the month, held at neither end. */
function ClosedTrades({ closed }: { closed: FundPortfolioClosedTrades }) {
  const net = closed.sales - closed.purchases;
  return (
    <div className="space-y-1.5" data-testid="fund-portfolio-closed-trades">
      <h4 className="text-xs font-semibold text-foreground">
        معاملات بسته‌شده طی دوره ({persianCount(closed.count)} نماد)
      </h4>
      <p className="text-[11px] leading-5 text-muted-foreground">
        در ابتدا و پایان ماه در پرتفوی نبودند و طی ماه خرید و فروش شدند؛ در شمار نمادهای پایان ماه
        نیستند. خرید {fundAmount(closed.purchases)} و فروش {fundAmount(closed.sales)}؛ خالص جریان
        معاملاتی {net < 0 ? "−" : ""}
        {fundAmount(Math.abs(net))} (سود قطعی نیست).
      </p>
      <ul className="divide-y divide-hairline">
        {closed.items.map((holding) => (
          <li key={holding.key} className="flex min-w-0 items-center gap-2 py-1.5 text-xs">
            <span className="min-w-0 flex-1 truncate font-medium text-foreground">
              {holdingName(holding)}
            </span>
            <span className="shrink-0 tabular-nums font-fanum text-muted-foreground">
              خرید {fundAmount(holding.purchaseAmount)} · فروش {fundAmount(holding.saleAmount)}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** BUG-110: commodity certificates are their own asset class; listed apart from the equity holdings. */
function CommodityList({ items }: { items: FundPortfolioHolding[] }) {
  return (
    <div className="space-y-1.5">
      <h4 className="text-xs font-semibold text-foreground">گواهی سپرده کالایی</h4>
      <ul className="space-y-1 text-[11px] text-muted-foreground">
        {items.map((item) => (
          <li key={item.key} className="flex items-center justify-between gap-2">
            <span className="truncate">{item.symbol ?? item.name}</span>
            <span className="tabular-nums font-fanum text-foreground">
              {fundWeight(item.endingWeight)}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

function AssetMix({ mix, equity }: { mix: FundPortfolioCardData["mix"]; equity: string }) {
  const parts = MIX.filter((part) => (mix[part.key] ?? 0) > 0.0005);
  return (
    <div className="space-y-1.5">
      <h4 className="text-xs font-semibold text-foreground">ترکیب دارایی‌ها</h4>
      <div className="flex h-2.5 w-full overflow-hidden rounded-full bg-muted" aria-hidden="true">
        {parts.map((part) => (
          <div
            key={part.key}
            className={part.color}
            style={{ width: `${(mix[part.key] ?? 0) * 100}%` }}
          />
        ))}
      </div>
      <ul className="flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted-foreground">
        {parts.map((part) => (
          <li key={part.key} className="inline-flex items-center gap-1">
            <span className={cn("size-2 shrink-0 rounded-sm", part.color)} aria-hidden="true" />
            {part.key === "equity" ? equity : part.label}{" "}
            <span className="tabular-nums font-fanum text-foreground">
              {fundWeight(mix[part.key] ?? 0)}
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
  const cause = holding.cause ? FUND_CAUSE_WORD[holding.cause] : undefined;
  // A change that no trade made (capital increase, identifier transfer) is not coloured as buying or selling.
  const traded = holding.cause !== "CorporateAction" && holding.cause !== "Transfer";
  return (
    <li className="flex min-w-0 items-center gap-2 py-1.5 text-xs">
      <div className="min-w-0 flex-1">
        <div className="flex min-w-0 items-center gap-1">
          <span className="truncate font-medium text-foreground">{holdingName(holding)}</span>
          {!holding.isResolved && <UnresolvedTag />}
          {cause && <CauseTag text={cause} />}
        </div>
        <p className="truncate text-[11px] tabular-nums font-fanum text-muted-foreground">
          {fundShares(holding.endingQuantity)} سهم · {fundAmount(holding.endingValue)}
        </p>
      </div>
      {change && holding.change !== "Unchanged" && (
        <span
          className={cn(
            "shrink-0 tabular-nums font-fanum",
            traded ? CHANGE_TONE[holding.change] : "text-muted-foreground",
          )}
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
