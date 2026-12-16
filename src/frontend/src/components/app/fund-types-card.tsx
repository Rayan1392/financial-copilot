import { BarChart3, BookOpen, Layers } from "lucide-react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  FUND_CATEGORY_NO_ADVICE,
  FUND_TYPES_COMPARISON_QUESTION,
  fundCategoryAssetsQuestion,
  fundCategoryQuestion,
  fundTypeShareText,
  type FundCategoryListCard as FundCategoryListCardData,
  type FundTypesComparison,
} from "@/lib/chat/fund-category-list";
import { fundAmountText, jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { formatNumber } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 211: «انواع صندوق‌ها» (type titles by group; each title asks that type's list) and «مقایسه جمع دارایی انواع
 * صندوق‌ها» (one horizontal bar per type, largest first, scaled to the largest; amount, share of the total and coverage
 * per row; each row asks the one-type sum of Feature 209). Plain elements, no chart library: right-to-left, nothing
 * scrolls sideways at 320 px, and the Telegram picture is the same card without buttons.
 */

interface Props {
  data: FundCategoryListCardData;
  onAsk?: (question: string) => void;
}

const SOURCE_LINE = "منبع: آخرین گزارش ماهانهٔ پرتفوی هر صندوق در کدال؛ وضعیت لحظه‌ای نیست.";

export function FundTypesListCard({ data, onAsk }: Props) {
  const picture = useIsAnswerPicture();
  const ask = picture ? undefined : onAsk;
  const groups = data.types ?? [];
  const title = data.categoryLabel ? `انواع صندوق‌های ${data.categoryLabel}` : "انواع صندوق‌ها";
  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="fund-types-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="flex items-center gap-1.5 text-sm font-semibold text-foreground">
          <Layers className="size-4 text-muted-foreground" aria-hidden />
          {title}
          <span className="text-xs font-normal text-muted-foreground">
            ({persianCount(data.total)} نوع)
          </span>
        </h3>
        {ask && (
          <p className="text-[11px] leading-5 text-muted-foreground">
            روی هر نوع بزنید تا فهرست صندوق‌های آن را ببینید.
          </p>
        )}
      </header>

      <div className="space-y-2.5">
        {groups.map((group) => (
          <div key={group.code} className="space-y-1.5" data-testid="fund-types-group">
            {groups.length > 1 && (
              <p className="text-[11px] text-muted-foreground">{group.title}</p>
            )}
            <ul className="flex flex-wrap gap-1.5">
              {group.types.map((type) => (
                <li key={type.code}>
                  {ask ? (
                    <button
                      type="button"
                      className="rounded-full px-3 py-1 text-xs leading-5 text-foreground ring-1 ring-hairline hover:bg-muted"
                      onClick={() => ask(fundCategoryQuestion(type.label))}
                    >
                      {type.label}
                    </button>
                  ) : (
                    <span className="inline-block rounded-full px-3 py-1 text-xs leading-5 text-foreground ring-1 ring-hairline">
                      {type.label}
                    </span>
                  )}
                </li>
              ))}
            </ul>
          </div>
        ))}
      </div>

      {ask && (
        <button
          type="button"
          className="inline-flex w-full items-center justify-center gap-1.5 rounded-lg py-2 text-xs font-medium text-foreground ring-1 ring-hairline hover:bg-muted"
          onClick={() => ask(FUND_TYPES_COMPARISON_QUESTION)}
          data-testid="fund-types-compare"
        >
          <BarChart3 className="size-3.5" aria-hidden />
          مقایسهٔ جمع دارایی انواع صندوق‌ها
          <span className="text-muted-foreground">({persianCount(1)} اعتبار)</span>
        </button>
      )}

      {!picture && (
        <footer className="text-[11px] leading-5 text-muted-foreground">
          <a
            href={data.guideUrl}
            className="inline-flex items-center gap-1 text-foreground underline-offset-2 hover:underline"
          >
            <BookOpen className="size-3.5" aria-hidden />
            هر نوع یعنی چه؟ راهنمای انواع صندوق‌ها
          </a>
        </footer>
      )}
    </section>
  );
}

/** Rial → billion toman with Persian digits («۷۵۱٬۵۱۷»); the unit is in the subtitle. */
function billionToman(rial: number): string {
  return formatNumber(rial / 10_000_000_000, { maximumFractionDigits: 0 });
}

function period(comparison: FundTypesComparison): string {
  const newest = jalaliMonthLabel(comparison.newestPeriodEndJalali);
  const oldest = jalaliMonthLabel(comparison.oldestIncludedPeriodEndJalali);
  return oldest === newest ? newest : `${oldest} تا ${newest}`;
}

export function FundTypesComparisonCard({ data, onAsk }: Props) {
  const picture = useIsAnswerPicture();
  const ask = picture ? undefined : onAsk;
  const comparison = data.comparison!;
  const max = Math.max(...comparison.rows.map((row) => row.totalAssets));
  const title = comparison.allTypes
    ? "مقایسهٔ جمع دارایی انواع صندوق‌ها"
    : `مقایسهٔ جمع دارایی صندوق‌های ${data.categoryLabel}`;
  return (
    <section
      className="min-w-0 space-y-3 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={title}
      data-testid="fund-types-comparison-card"
    >
      <header className="min-w-0 space-y-1">
        <h3 className="flex items-start gap-1.5 text-sm font-semibold text-foreground">
          <BarChart3 className="mt-0.5 size-4 shrink-0 text-muted-foreground" aria-hidden />
          <span className="min-w-0">{title}</span>
        </h3>
        <p className="text-[11px] leading-5 text-muted-foreground" data-testid="fund-types-period">
          آخرین گزارش ماهانهٔ هر صندوق در کدال، {period(comparison)}؛ مبالغ به میلیارد تومان
        </p>
      </header>

      <div
        className="flex min-w-0 items-end justify-between gap-3 rounded-lg bg-muted/60 px-3 py-2"
        data-testid="fund-types-total"
      >
        <div className="min-w-0">
          <p className="text-[11px] text-muted-foreground">
            {comparison.allTypes ? "جمع همهٔ انواع" : "جمع این انواع"}
          </p>
          <p className="text-base font-semibold tabular-nums text-foreground font-fanum">
            {fundAmountText(comparison.totalAssets)}
          </p>
        </div>
        <p className="shrink-0 text-[11px] tabular-nums text-muted-foreground font-fanum">
          {persianCount(comparison.includedCount)} از {persianCount(comparison.fundCount)} صندوق
        </p>
      </div>

      <ol className="min-w-0 space-y-1" data-testid="fund-types-rows">
        {comparison.rows.map((row) => {
          const width = max > 0 ? Math.max((row.totalAssets / max) * 100, 0.8) : 0;
          const body = (
            <>
              <div className="flex min-w-0 items-baseline justify-between gap-2">
                <span className="truncate text-xs font-medium text-foreground">{row.label}</span>
                <span className="shrink-0 text-xs tabular-nums text-foreground font-fanum">
                  {billionToman(row.totalAssets)}{" "}
                  <span className="text-muted-foreground">({fundTypeShareText(row.share)})</span>
                </span>
              </div>
              <div className="mt-1 flex min-w-0 items-center gap-2">
                <div className="h-2 min-w-0 flex-1 rounded-full bg-muted" aria-hidden>
                  <div className="h-2 rounded-full bg-primary" style={{ width: `${width}%` }} />
                </div>
                <span
                  className={cn(
                    "w-14 shrink-0 text-end text-[10px] tabular-nums font-fanum",
                    row.includedCount < row.fundCount ? "text-gold" : "text-muted-foreground",
                  )}
                  title="صندوق‌های در جمع از همهٔ صندوق‌های این نوع"
                >
                  {persianCount(row.includedCount)} از {persianCount(row.fundCount)}
                </span>
              </div>
            </>
          );
          return (
            <li key={row.code} data-testid="fund-types-row">
              {ask ? (
                <button
                  type="button"
                  className="block w-full min-w-0 rounded-md px-1 py-1 text-start hover:bg-muted/60"
                  onClick={() => ask(fundCategoryAssetsQuestion(row.label))}
                >
                  {body}
                </button>
              ) : (
                <div className="min-w-0 px-1 py-1">{body}</div>
              )}
            </li>
          );
        })}
      </ol>

      {ask && (
        <p className="text-[11px] text-muted-foreground">
          روی هر نوع بزنید تا صندوق‌ها و سهم هر کدام را ببینید ({persianCount(1)} اعتبار).
        </p>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        {comparison.withoutReports.length > 0 && (
          <p data-testid="fund-types-without-reports">
            بدون گزارش ماهانه در ساپیو:{" "}
            {comparison.withoutReports
              .map((item) => `${item.label} (${persianCount(item.count)} صندوق)`)
              .join("، ")}
          </p>
        )}
        <p>
          {SOURCE_LINE} {FUND_CATEGORY_NO_ADVICE}
        </p>
        {!picture && (
          <a
            href={data.guideUrl}
            className="inline-flex items-center gap-1 text-foreground underline-offset-2 hover:underline"
          >
            <BookOpen className="size-3.5" aria-hidden />
            راهنمای انواع صندوق‌ها
          </a>
        )}
      </footer>
    </section>
  );
}
