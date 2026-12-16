import { BookOpen, ChevronDown, Layers } from "lucide-react";
import { useState } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  FUND_CATEGORY_NO_ADVICE,
  fundCategoryQuestion,
  fundChangeText,
  fundCountText,
  fundShareText,
  fundUnitPrice,
  isAssetsView,
  type FundCategoryListCard as FundCategoryListCardData,
  type FundCategoryListRow,
} from "@/lib/chat/fund-category-list";
import { fundAmountText, jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";
import { FundTypesComparisonCard, FundTypesListCard } from "@/components/app/fund-types-card";

/*
 * Feature 187: the funds of one category, largest market value first. One page of rows at a time with a «نمایش بیشتر»
 * button (no chat round trip), the other categories of the same family as chips that ask the next question, and a link
 * to the category's section of «راهنمای انواع صندوق‌ها». Nothing scrolls sideways: names truncate within the card
 * (360 px phones included). The answer picture shows the first page without buttons. No advice wording.
 * Feature 209: in the assets view a summary bar gives the sum of the funds' latest Codal total assets, how many funds it
 * covers and the report month; rows show each fund's total assets and share of the sum.
 */

interface Props {
  data: FundCategoryListCardData;
  /** Asks another category in the chat; absent in history, read-only views and the picture. */
  onAsk?: (question: string) => void;
}

export function FundCategoryListCard({ data, onAsk }: Props) {
  // Feature 211: the types list and the comparison of the types' total assets.
  if (data.view === "types") return <FundTypesListCard data={data} onAsk={onAsk} />;
  if (data.view === "comparison") return <FundTypesComparisonCard data={data} onAsk={onAsk} />;
  return <FundCategoryFundsCard data={data} onAsk={onAsk} />;
}

function FundCategoryFundsCard({ data, onAsk }: Props) {
  const picture = useIsAnswerPicture();
  const [shown, setShown] = useState(data.pageSize);
  const visible = data.rows.slice(0, picture ? data.pageSize : shown);
  const remaining = data.rows.length - visible.length;
  const ask = picture ? undefined : onAsk;
  const assets = isAssetsView(data) ? data.assets! : null;
  const title = assets
    ? `جمع دارایی صندوق‌های ${data.categoryLabel}`
    : `صندوق‌های ${data.categoryLabel}`;
  const newest = assets ? jalaliMonthLabel(assets.newestPeriodEndJalali) : "";
  const oldest = assets ? jalaliMonthLabel(assets.oldestIncludedPeriodEndJalali) : "";

  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="fund-category-list-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="flex items-center gap-1.5 text-sm font-semibold text-foreground">
          <Layers className="size-4 text-muted-foreground" aria-hidden />
          {title}
          <span className="text-xs font-normal text-muted-foreground">
            ({fundCountText(data.total)})
          </span>
        </h3>
        <p
          className="text-[11px] leading-5 text-muted-foreground"
          data-testid="fund-category-dates"
        >
          {assets
            ? `آخرین گزارش ماهانهٔ هر صندوق در کدال · ${oldest === newest ? newest : `${oldest} تا ${newest}`}`
            : "به ترتیب ارزش بازار واحدهای صندوق"}
          {!assets && data.pricesAsOfJalali
            ? ` · قیمت‌ها: ${toPersianNumerals(data.pricesAsOfJalali)}`
            : ""}
        </p>
      </header>

      {assets && (
        <div
          className="flex min-w-0 items-end justify-between gap-3 rounded-lg bg-muted/60 px-3 py-2"
          data-testid="fund-category-assets"
        >
          <div className="min-w-0">
            <p className="text-[11px] text-muted-foreground">جمع دارایی‌ها</p>
            <p className="text-base font-semibold tabular-nums text-foreground font-fanum">
              {fundAmountText(assets.totalAssets)}
            </p>
          </div>
          <p className="shrink-0 text-[11px] tabular-nums text-muted-foreground font-fanum">
            {persianCount(assets.includedCount)} از {fundCountText(assets.fundCount)}
          </p>
        </div>
      )}

      <ol className="min-w-0 divide-y divide-hairline" data-testid="fund-category-rows">
        {visible.map((row, index) => (
          <Row
            key={`${row.symbol ?? row.name}-${index}`}
            row={row}
            rank={index + 1}
            assetsView={assets !== null}
          />
        ))}
      </ol>

      {!picture && remaining > 0 && (
        <button
          type="button"
          className="inline-flex w-full items-center justify-center gap-1 rounded-lg py-1.5 text-xs text-foreground ring-1 ring-hairline hover:bg-muted"
          onClick={() => setShown((count) => count + data.pageSize)}
          data-testid="fund-category-more"
        >
          <ChevronDown className="size-3.5" aria-hidden />
          نمایش {persianCount(Math.min(remaining, data.pageSize))} صندوق دیگر (
          {persianCount(remaining)} باقی‌مانده)
        </button>
      )}

      {data.relatedCategories.length > 0 && (
        <div className="space-y-1.5" data-testid="fund-category-related">
          <p className="text-[11px] text-muted-foreground">دسته‌های هم‌خانواده:</p>
          <ul className="flex flex-wrap gap-1.5">
            {data.relatedCategories.map((related) => {
              const label = `${related.label} (${persianCount(related.count)})`;
              return (
                <li key={related.code}>
                  {ask ? (
                    <button
                      type="button"
                      className="rounded-full px-2.5 py-0.5 text-[11px] leading-5 text-foreground ring-1 ring-hairline hover:bg-muted"
                      onClick={() => ask(fundCategoryQuestion(related.label))}
                    >
                      {label}
                    </button>
                  ) : (
                    <span className="rounded-full px-2.5 py-0.5 text-[11px] leading-5 text-muted-foreground ring-1 ring-hairline">
                      {label}
                    </span>
                  )}
                </li>
              );
            })}
          </ul>
        </div>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        {!picture && (
          <a
            href={data.guideUrl}
            className="inline-flex items-center gap-1 text-foreground underline-offset-2 hover:underline"
            data-testid="fund-category-guide"
          >
            <BookOpen className="size-3.5" aria-hidden />«{data.categoryLabel}» یعنی چه؟ راهنمای
            انواع صندوق‌ها
          </a>
        )}
        <p>{FUND_CATEGORY_NO_ADVICE}</p>
      </footer>
    </section>
  );
}

function Row({
  row,
  rank,
  assetsView,
}: {
  row: FundCategoryListRow;
  rank: number;
  assetsView: boolean;
}) {
  const change = row.changePercent;
  if (assetsView)
    return (
      <li
        className="flex min-w-0 items-center gap-2 py-1.5"
        data-in-sum={row.inSum ? "true" : "false"}
      >
        <span className="w-6 shrink-0 text-center text-[11px] tabular-nums text-muted-foreground font-fanum">
          {persianCount(rank)}
        </span>
        <div className="min-w-0 flex-1">
          <p className="truncate text-sm font-medium text-foreground">{row.symbol ?? row.name}</p>
          {row.symbol && (
            <p className="truncate text-[11px] text-muted-foreground" title={row.name}>
              {row.name}
            </p>
          )}
        </div>
        <div className="shrink-0 text-end">
          <p className="text-xs tabular-nums text-foreground font-fanum">
            {row.totalAssets != null ? fundAmountText(row.totalAssets) : "—"}
          </p>
          <p className="text-[11px] tabular-nums text-muted-foreground font-fanum">
            {row.inSum
              ? `سهم از جمع ${fundShareText(row.shareOfSum)}`
              : row.totalAssets != null
                ? `خارج از جمع (گزارش ${jalaliMonthLabel(row.totalAssetsPeriodEndJalali)})`
                : "خارج از جمع (گزارش ندارد)"}
          </p>
        </div>
      </li>
    );
  return (
    <li className="flex min-w-0 items-center gap-2 py-1.5">
      <span className="w-6 shrink-0 text-center text-[11px] tabular-nums text-muted-foreground font-fanum">
        {persianCount(rank)}
      </span>
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-medium text-foreground">{row.symbol ?? row.name}</p>
        {row.symbol && (
          <p className="truncate text-[11px] text-muted-foreground" title={row.name}>
            {row.name}
          </p>
        )}
      </div>
      <div className="shrink-0 text-end">
        <p className="text-xs tabular-nums text-foreground font-fanum">
          {fundAmountText(row.marketValue)}
        </p>
        <p className="text-[11px] tabular-nums text-muted-foreground font-fanum">
          {fundUnitPrice(row.lastPrice)}{" "}
          <span
            dir="ltr"
            className={cn(
              change !== null && change > 0 && "text-emerald",
              change !== null && change < 0 && "text-rose",
            )}
          >
            {fundChangeText(change)}
          </span>
        </p>
      </div>
    </li>
  );
}
