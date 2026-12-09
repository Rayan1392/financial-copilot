import { useId, useState, type ReactNode } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  OptionAnswerRefreshBoundary,
  OptionAnswerRefreshControl,
  OptionAnswerRefreshStatus,
  type OptionAnswerRefreshView,
} from "@/components/app/option-answer-refresh";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import {
  OPTION_ADVICE_NOTE,
  OPTION_IMPLAUSIBLE_NOTE,
  OPTION_BOOK_NOT_CURRENT_NOTE,
  OPTION_HIDE_EMPTY_ROWS,
  OPTION_HIGHLIGHT_TEXT,
  OPTION_NO_FILLABLE_ROWS,
  OPTION_ROW_STATE_TEXT,
  OPTION_SHOW_EMPTY_ROWS,
  OPTION_THEORETICAL_NOTE,
  OPTION_TOP_VOLUME_HEADER,
  OPTION_TOTAL_VOLUME_HEADER,
  OPTION_TRADED_VOLUME_HEADER,
  OPTION_UNKNOWN_CLASS_NOTE,
  OPTION_VIEW_NOTE,
  OPTION_VIEW_TAB,
  OPTION_VIEW_TITLE,
  OPTION_VOLUME_NOTE,
  OPTION_VOLUME_NOTE_VERSION_1,
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
  formatOptionDistance,
  formatOptionMoney,
  formatOptionPercent,
  formatOptionRatio,
  initialOptionExpiry,
  initialOptionView,
  isEmptyOptionRow,
  optionComparisonDataTime,
  optionFeesText,
  optionViewsWithRows,
  type OptionComparison,
  type OptionComparisonRow,
  type OptionComparisonView,
} from "@/lib/chat/option-comparison";
import { toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 168 option comparison card: calls bought for exercise, puts, and covered calls of one underlying, per
 * expiry. The server owns every figure; this file lays them out. Highlights are text labels, so nothing relies on
 * colour alone, and the card compares without ordering contracts by "quality".
 *
 * Change «option-card-no-sideways-scroll»: nothing scrolls sideways. The layout follows the card's own width (CSS
 * container queries), not the viewport, as in the Feature 125 industry comparison:
 *   ≥ 46rem  the table (its 12 columns fit up to seven-digit strikes; a desktop chat gives it 46.6rem)
 *   narrower one small card per contract (also the only layout in the phone workspace, compact density)
 * The stale-book view has four columns only and keeps its table at every width.
 */

interface Column {
  key: string;
  header: string;
  cell: (row: OptionComparisonRow) => ReactNode;
}

const symbolColumn: Column = {
  key: "symbol",
  header: "نماد",
  cell: (row) => <span className="font-medium text-foreground">{toPersianDigits(row.symbol)}</span>,
};
const strikeColumn: Column = {
  key: "strike",
  header: "قیمت اعمال",
  cell: (row) => formatOptionMoney(row.strikePrice),
};
/** A version 1 answer carries only the sum of its order levels; it keeps that figure under its true name. */
const volumeColumns = (view: OptionComparisonView, version: number): Column[] =>
  version < 2
    ? [
        {
          key: "total-volume",
          header: OPTION_TOTAL_VOLUME_HEADER[view],
          cell: (row) => formatOptionCount(row.availableVolume),
        },
      ]
    : [
        {
          key: "top-volume",
          header: OPTION_TOP_VOLUME_HEADER[view],
          cell: (row) => formatOptionCount(row.topVolume),
        },
        {
          key: "traded-volume",
          header: OPTION_TRADED_VOLUME_HEADER,
          cell: (row) => formatOptionCount(row.tradedVolume),
        },
      ];
const theoreticalColumn: Column = {
  key: "theoretical",
  header: "قیمت تئوریک",
  cell: (row) => formatOptionMoney(row.theoreticalPrice),
};
const impliedVolatilityColumn: Column = {
  key: "implied-volatility",
  header: "نوسان ضمنی",
  cell: (row) => formatOptionPercent(row.impliedVolatility, 0),
};

const VIEW_COLUMNS: Record<OptionComparisonView, Column[]> = {
  Call: [
    symbolColumn,
    strikeColumn,
    { key: "ask", header: "عرضه", cell: (row) => formatOptionMoney(row.fillPrice) },
    {
      key: "cost",
      header: "هزینهٔ مؤثر",
      cell: (row) => formatOptionMoney(row.effectivePurchaseCost),
    },
    {
      key: "break-even",
      header: "نسبت به قیمت سهم",
      cell: (row) => formatOptionDistance(row.breakEvenDistance),
    },
    { key: "time-value", header: "ارزش زمانی", cell: (row) => formatOptionMoney(row.timeValue) },
    {
      key: "implied-rate",
      header: "نرخ ضمنی سالانه",
      cell: (row) => formatOptionPercent(row.impliedAnnualRate, 0),
    },
    { key: "leverage", header: "اهرم ساده", cell: (row) => formatOptionRatio(row.leverage) },
  ],
  Put: [
    symbolColumn,
    strikeColumn,
    { key: "ask", header: "عرضه", cell: (row) => formatOptionMoney(row.fillPrice) },
    {
      key: "sale",
      header: "قیمت فروش مؤثر",
      cell: (row) => formatOptionMoney(row.effectiveSalePrice),
    },
    {
      key: "distance",
      header: "نسبت به قیمت سهم",
      cell: (row) => formatOptionDistance(row.distanceFromMarket),
    },
    {
      key: "protection",
      header: "هزینهٔ پوشش",
      cell: (row) => formatOptionPercent(row.protectionCost),
    },
  ],
  CoveredCall: [
    symbolColumn,
    strikeColumn,
    { key: "bid", header: "تقاضا", cell: (row) => formatOptionMoney(row.fillPrice) },
    {
      key: "yield-exercised",
      header: "بازده در صورت اعمال",
      cell: (row) => formatOptionPercent(row.yieldIfExercised),
    },
    {
      key: "yield-exercised-annual",
      header: "سالانه",
      cell: (row) => formatOptionPercent(row.yieldIfExercisedAnnualized, 0),
    },
    {
      key: "yield-not-exercised",
      header: "بازده بدون اعمال",
      cell: (row) => formatOptionPercent(row.yieldIfNotExercised),
    },
  ],
};

/** The figures each view compares on; a contract card shows them as large tiles and the rest as detail lines. */
const MAIN_COLUMN_KEYS: Record<OptionComparisonView, readonly string[]> = {
  Call: ["ask", "cost", "break-even"],
  Put: ["ask", "sale", "distance"],
  CoveredCall: ["bid", "yield-exercised", "yield-exercised-annual"],
};
const HEAD_COLUMN_KEYS: readonly string[] = [symbolColumn.key, strikeColumn.key];

const NOT_CURRENT_COLUMNS: Column[] = [
  symbolColumn,
  strikeColumn,
  { key: "last", header: "آخرین معامله", cell: (row) => formatOptionMoney(row.lastPrice) },
  {
    key: "open-interest",
    header: "موقعیت باز",
    cell: (row) => formatOptionCount(row.openInterest),
  },
];

function Tabs<T extends string>({
  label,
  items,
  selected,
  onSelect,
}: {
  label: string;
  items: { value: T; text: string }[];
  selected: T;
  onSelect: (value: T) => void;
}) {
  return (
    <div role="tablist" aria-label={label} className="flex flex-wrap gap-1.5">
      {items.map((item) => (
        <button
          key={item.value}
          type="button"
          role="tab"
          aria-selected={item.value === selected}
          onClick={() => onSelect(item.value)}
          className={cn(
            "rounded-full border px-3 py-1 text-xs transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
            item.value === selected
              ? "border-foreground/30 bg-foreground/10 font-medium text-foreground"
              : "border-border text-muted-foreground hover:text-foreground",
          )}
        >
          {item.text}
        </button>
      ))}
    </div>
  );
}

function rowStateText(row: OptionComparisonRow, bookIsCurrent: boolean): string {
  return bookIsCurrent ? OPTION_ROW_STATE_TEXT[row.state] : "";
}

/** Text labels of a contract: nearest to the share price, server highlights, and why it cannot be filled. */
function RowBadges({ row, bookIsCurrent }: { row: OptionComparisonRow; bookIsCurrent: boolean }) {
  const stateText = rowStateText(row, bookIsCurrent);
  if (!row.isNearestToMoney && row.highlights.length === 0 && !stateText) return null;
  return (
    <span className="inline-flex flex-wrap gap-1 align-middle">
      {row.isNearestToMoney && (
        <span className="rounded border border-border px-1 text-[10px] text-muted-foreground">
          نزدیک به قیمت سهم
        </span>
      )}
      {row.highlights.map((code) => (
        <span
          key={code}
          className="rounded border border-foreground/30 px-1 text-[10px] font-medium text-foreground"
        >
          {OPTION_HIGHLIGHT_TEXT[code] ?? code}
        </span>
      ))}
      {stateText && (
        <span className="rounded border border-border px-1 text-[10px]">
          {stateText}
          {row.state === "NotFillable" && ` (${formatOptionCount(row.availableVolume)})`}
        </span>
      )}
    </span>
  );
}

function OptionTable({
  columns,
  rows,
  bookIsCurrent,
}: {
  columns: Column[];
  rows: OptionComparisonRow[];
  bookIsCurrent: boolean;
}) {
  return (
    <table className="w-full border-collapse text-start text-xs" data-layout="table">
      <thead>
        <tr className="border-b border-border text-muted-foreground">
          {columns.map((column) => (
            <th
              key={column.key}
              scope="col"
              className="px-1 py-2 text-start align-bottom font-medium"
            >
              {column.header}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr
            key={row.symbol}
            data-nearest-to-money={row.isNearestToMoney || undefined}
            data-requested={row.isRequestedContract || undefined}
            className={cn(
              "border-b border-border/60 text-foreground/90 last:border-b-0",
              row.isNearestToMoney && "bg-foreground/[0.04]",
              row.isRequestedContract &&
                "outline outline-1 -outline-offset-1 outline-foreground/40",
              rowStateText(row, bookIsCurrent) && "text-muted-foreground",
            )}
          >
            {columns.map((column, index) => (
              <td key={column.key} className="px-1 py-2 align-top tabular-nums">
                {column.cell(row)}
                {index === 0 && (
                  <span className="mt-1 block empty:hidden">
                    <RowBadges row={row} bookIsCurrent={bookIsCurrent} />
                  </span>
                )}
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function ContractCards({
  columns,
  view,
  rows,
}: {
  columns: Column[];
  view: OptionComparisonView;
  rows: OptionComparisonRow[];
}) {
  const main = columns.filter((column) => MAIN_COLUMN_KEYS[view].includes(column.key));
  const details = columns.filter(
    (column) => !HEAD_COLUMN_KEYS.includes(column.key) && !main.includes(column),
  );
  return (
    <ul className="space-y-2" data-layout="cards" aria-label="قراردادها">
      {rows.map((row) => {
        const unfillable = rowStateText(row, true) !== "";
        return (
          <li
            key={row.symbol}
            data-testid="option-contract"
            data-nearest-to-money={row.isNearestToMoney || undefined}
            data-requested={row.isRequestedContract || undefined}
            className={cn(
              "rounded-lg border border-border p-3",
              row.isNearestToMoney ? "bg-foreground/[0.04]" : "bg-card",
              row.isRequestedContract && "border-foreground/50 ring-1 ring-foreground/40",
            )}
          >
            <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
              <span className="text-sm font-semibold text-foreground">
                {symbolColumn.cell(row)}
              </span>
              <span className="text-xs text-muted-foreground">
                {strikeColumn.header}{" "}
                <span className="tabular-nums text-foreground">{strikeColumn.cell(row)}</span>
              </span>
            </div>
            <div className="mt-1.5 empty:hidden">
              <RowBadges row={row} bookIsCurrent />
            </div>
            <dl className="mt-2 grid grid-cols-3 gap-1.5">
              {main.map((column) => (
                <div key={column.key} className="min-w-0 rounded-md bg-muted/50 px-2 py-1.5">
                  <dt className="text-[11px] leading-5 text-foreground/75">{column.header}</dt>
                  <dd
                    className={cn(
                      "text-sm font-medium tabular-nums",
                      unfillable ? "text-muted-foreground" : "text-foreground",
                    )}
                  >
                    {column.cell(row)}
                  </dd>
                </div>
              ))}
            </dl>
            {details.length > 0 && (
              <dl className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs">
                {details.map((column) => (
                  <div key={column.key} className="flex min-w-0 gap-1">
                    <dt className="text-muted-foreground">{column.header}:</dt>
                    <dd className="tabular-nums text-foreground">{column.cell(row)}</dd>
                  </div>
                ))}
              </dl>
            )}
          </li>
        );
      })}
    </ul>
  );
}

/**
 * Change «option-answer-refresh»: in a conversation of the viewer the card can be brought up to date without a charge.
 * It then draws the refreshed payload; the tabs and the «بدون سفارش» choice are the card's own state and stay.
 */
export function OptionComparisonCard({ data }: { data: OptionComparison }) {
  return (
    <OptionAnswerRefreshBoundary
      saved={data}
      capability="optionComparison"
      pick={(payload) => payload.optionComparison}
      dataTimeOf={optionComparisonDataTime}
    >
      {(shown, refresh) => <OptionComparisonCardView data={shown} refresh={refresh} />}
    </OptionAnswerRefreshBoundary>
  );
}

function OptionComparisonCardView({
  data,
  refresh: offeredRefresh,
}: {
  data: OptionComparison;
  refresh: OptionAnswerRefreshView | null;
}) {
  const compact = useAnswerDensity() === "compact";
  // A picture of the answer is a record of what is on screen; it carries no control.
  const picture = useIsAnswerPicture();
  const refresh = picture ? null : offeredRefresh;
  const titleId = useId();
  const views = optionViewsWithRows(data);
  const [viewChoice, setViewChoice] = useState<OptionComparisonView | null>(() =>
    initialOptionView(data),
  );
  const [expiryChoice, setExpiryChoice] = useState<string | null>(null);
  const [showEmpty, setShowEmpty] = useState(false);

  const view = views.find((item) => item.view === viewChoice) ?? views[0];
  if (!view) return null;

  const expiries = view.expiries.filter((expiry) => expiry.rows.length > 0);
  const expiry =
    expiries.find((item) => item.expiryDate === expiryChoice) ??
    expiries.find((item) => item.expiryDate === initialOptionExpiry(view)) ??
    expiries[0];
  if (!expiry) return null;

  const bookIsCurrent = data.orderBookIsCurrent;
  const hasTheoretical = bookIsCurrent && expiry.rows.some((row) => row.theoreticalPrice != null);
  const columns = bookIsCurrent
    ? [
        ...VIEW_COLUMNS[view.view],
        ...volumeColumns(view.view, data.version),
        ...(hasTheoretical ? [theoreticalColumn, impliedVolatilityColumn] : []),
      ]
    : NOT_CURRENT_COLUMNS;
  const visibleRows = expiry.rows.filter((row) => !isEmptyOptionRow(row, bookIsCurrent));
  const emptyRows = expiry.rows.filter((row) => isEmptyOptionRow(row, bookIsCurrent));
  const rows = showEmpty ? expiry.rows : visibleRows;
  const dataTime = formatOptionDateTime(data.orderBookObservedAt);
  const oneContractAtExpiry =
    view.view === "Call" && visibleRows[0]?.cashAtExpiry != null
      ? visibleRows[0].cashAtExpiry / data.quantityInContracts
      : null;

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-comparison-card"
      className="w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-wrap items-baseline justify-between gap-2">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {OPTION_VIEW_TITLE[view.view]} — {data.underlyingSymbol}
        </h3>
        <p className="text-xs text-muted-foreground">
          قیمت سهم:{" "}
          <span className="text-foreground">{formatOptionMoney(data.underlyingPrice)}</span> ریال (
          {formatOptionDate(data.underlyingTradingDate)})
        </p>
      </header>

      {refresh && (
        <div className="mt-2">
          <OptionAnswerRefreshControl refresh={refresh} dataTime={dataTime} />
          <OptionAnswerRefreshStatus refresh={refresh} />
        </div>
      )}

      <div className="mt-3 flex flex-col gap-2">
        {views.length > 1 && (
          <Tabs
            label="نوع مقایسه"
            items={views.map((item) => ({ value: item.view, text: OPTION_VIEW_TAB[item.view] }))}
            selected={view.view}
            onSelect={(value) => {
              setViewChoice(value);
              setExpiryChoice(null);
              setShowEmpty(false);
            }}
          />
        )}
        {expiries.length > 1 && (
          <Tabs
            label="سررسید"
            items={expiries.map((item) => ({
              value: item.expiryDate,
              text: `${formatOptionDate(item.expiryDate)} (${toPersianDigits(item.daysToExpiry)} روز)`,
            }))}
            selected={expiry.expiryDate}
            onSelect={(value) => {
              setExpiryChoice(value);
              setShowEmpty(false);
            }}
          />
        )}
        <p className="text-xs text-muted-foreground">
          سررسید {formatOptionDate(expiry.expiryDate)} ({toPersianDigits(expiry.daysToExpiry)} روز)،
          برای {toPersianDigits(data.quantityInContracts)} قرارداد
        </p>
      </div>

      {!bookIsCurrent && (
        <p
          role="status"
          className="mt-3 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs text-foreground"
        >
          {OPTION_BOOK_NOT_CURRENT_NOTE}
        </p>
      )}

      {rows.length === 0 ? (
        <p className="mt-3 text-sm text-muted-foreground">{OPTION_NO_FILLABLE_ROWS}</p>
      ) : (
        <div className="@container mt-3 min-w-0">
          {!bookIsCurrent ? (
            <OptionTable columns={columns} rows={rows} bookIsCurrent={false} />
          ) : compact ? (
            <ContractCards columns={columns} view={view.view} rows={rows} />
          ) : (
            <>
              <div className="@min-[46rem]:hidden">
                <ContractCards columns={columns} view={view.view} rows={rows} />
              </div>
              <div className="hidden @min-[46rem]:block">
                <OptionTable columns={columns} rows={rows} bookIsCurrent />
              </div>
            </>
          )}
        </div>
      )}

      {emptyRows.length > 0 && (
        <button
          type="button"
          aria-expanded={showEmpty}
          onClick={() => setShowEmpty((value) => !value)}
          className="mt-2 text-xs text-muted-foreground underline underline-offset-4 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        >
          {showEmpty ? OPTION_HIDE_EMPTY_ROWS : OPTION_SHOW_EMPTY_ROWS} (
          {toPersianDigits(emptyRows.length)})
        </button>
      )}

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>{OPTION_VIEW_NOTE[view.view]}</p>
        {oneContractAtExpiry != null && (
          <p>
            مبلغ لازم در سررسید برای اعمال فیزیکی یک قرارداد{" "}
            {toPersianDigits(visibleRows[0].symbol)}، با کارمزد اعمال:{" "}
            <span className="text-foreground">{formatOptionMoney(oneContractAtExpiry)}</span> ریال
          </p>
        )}
        <p>{data.version < 2 ? OPTION_VOLUME_NOTE_VERSION_1 : OPTION_VOLUME_NOTE}</p>
        {bookIsCurrent && expiry.rows.some((row) => row.state === "ImplausibleOrder") && (
          <p>{OPTION_IMPLAUSIBLE_NOTE}</p>
        )}
        {data.underlyingClass === "Unknown" && view.view !== "Call" && (
          <p>{OPTION_UNKNOWN_CLASS_NOTE}</p>
        )}
        {hasTheoretical && data.theoreticalInputs && (
          <p>
            {OPTION_THEORETICAL_NOTE} نرخ بدون ریسک{" "}
            {formatOptionPercent(data.theoreticalInputs.riskFreeAnnualRate)}، نوسان تاریخی{" "}
            {formatOptionPercent(data.theoreticalInputs.historicalVolatility)}.
          </p>
        )}
        <p>{optionFeesText(data, view.view)}</p>
        {/* With the refresh control the time of the data stands beside the button. */}
        {dataTime && !refresh && <p>زمان عمق سفارش: {dataTime}</p>}
        <p>{OPTION_ADVICE_NOTE}</p>
        <OptionGuideLink kind="comparison" />
      </footer>
    </section>
  );
}
