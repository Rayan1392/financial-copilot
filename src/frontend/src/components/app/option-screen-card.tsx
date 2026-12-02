import { useId, useMemo, useState, type ReactNode } from "react";
import {
  AlertTriangle,
  ArrowDown,
  ArrowUp,
  ArrowUpDown,
  ChevronDown,
  CircleHelp,
} from "lucide-react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  OptionAnswerRefreshBoundary,
  OptionAnswerRefreshControl,
  OptionAnswerRefreshStatus,
  type OptionAnswerRefreshView,
} from "@/components/app/option-answer-refresh";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import { FigureText, Flags, TermHelp } from "@/components/app/option-analytics-parts";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import {
  OPTION_ANALYTICS_BASIS_TEXT,
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_MONEYNESS_TEXT,
  OPTION_ANALYTICS_SIDE_SHORT,
  OPTION_ANALYTICS_SIDE_TEXT,
  figureValue,
  fillWording,
  formatAnalyticsNumber,
  formatGreek,
  optionFigureReason,
  optionMissingText,
  optionScreenDataTime,
  type OptionGreeksValues,
  type OptionScreenAnalysis,
  type OptionScreenRow,
} from "@/lib/chat/option-analytics";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionMoney,
  formatOptionPercent,
} from "@/lib/chat/option-comparison";
import {
  OPTION_SCREEN,
  OPTION_SCREEN_BASIS_SHORT,
  OPTION_SCREEN_DIRECTIONS,
  OPTION_SCREEN_LABEL,
  OPTION_SCREEN_SORT_KEYS,
  OPTION_SCREEN_SORT_ORDER,
  OPTION_SCREEN_TERMS,
  OPTION_SCREEN_VISIBLE_ROWS,
  defaultScreenDirection,
  formatScreenRatio,
  isOptionScreenSortKey,
  screenBookText,
  screenCountsText,
  screenDataTimes,
  screenDifferenceParts,
  screenFilterText,
  screenSortText,
  sortScreenRows,
  type OptionScreenSortDirection,
  type OptionScreenSortKey,
  type OptionScreenTerm,
} from "@/lib/chat/option-screen";
import { toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 172 option screen card. The server filtered, ordered and limited the contracts and owns every figure; the
 * card lays them out. On a wide card (container query, never the viewport) the contracts are a nine-column table with
 * two-line cells and row expansion; on a narrow card, and always in the phone workspace, each contract is a card with
 * the nine figures of UX section 3 and an expandable rest. Nothing scrolls sideways. Sorting reorders only the rows
 * already in the answer, with the server's rule. Missing figures show their reason, never 0; the difference between
 * theoretical value and market price is written in words and neutral colour.
 */

type SortState = { key: OptionScreenSortKey; direction: OptionScreenSortDirection };

/** A numeric table cell; a value wider than its column (only the largest) wraps instead of sticking out. */
const CELL = "px-1 py-2 tabular-nums text-foreground [overflow-wrap:anywhere]";

const flip = (direction: OptionScreenSortDirection): OptionScreenSortDirection =>
  direction === "ascending" ? "descending" : "ascending";

const money = (value: number) => formatOptionMoney(value);
const percent = (value: number) => formatOptionPercent(value);
const termHelpLabel = (term: string) => fillWording(OPTION_SCREEN_LABEL.help, term);

function Term({ term, size = "touch" }: { term: OptionScreenTerm; size?: "touch" | "compact" }) {
  const { label, help } = OPTION_SCREEN_TERMS[term];
  return <TermHelp term={label} help={help} buttonLabel={termHelpLabel(label)} size={size} />;
}

/** A muted second line under a cell's main value. */
function Second({ children }: { children: ReactNode }) {
  return (
    <span className="block text-[11px] font-normal leading-5 text-muted-foreground">
      {children}
    </span>
  );
}

/** «—» and a reason, for a value the server sent as a bare null. */
function Missing({ reason }: { reason: string }) {
  return (
    <span>
      —
      {reason && (
        <span
          data-testid="figure-reason"
          className="block text-[11px] font-normal leading-5 text-muted-foreground"
        >
          {reason}
        </span>
      )}
    </span>
  );
}

/** Two book sides, «bid / ask»; it may break after the slash, never inside a number. */
function Pair({
  left,
  right,
}: {
  left: number | null | undefined;
  right: number | null | undefined;
}) {
  return (
    <>
      <span className="whitespace-nowrap">{formatOptionCount(left)} /</span>{" "}
      <span className="whitespace-nowrap">{formatOptionCount(right)}</span>
    </>
  );
}

const hasDepth = (row: OptionScreenRow) => row.bidDepth != null || row.askDepth != null;

function Signed({ children }: { children: ReactNode }) {
  return (
    <span dir="ltr" className="inline-block">
      {children}
    </span>
  );
}

function DifferenceValue({ row }: { row: OptionScreenRow }) {
  const parts = screenDifferenceParts(figureValue(row.differenceFromMarket));
  if (!parts) return <FigureText figure={row.differenceFromMarket} format={percent} />;
  return (
    <>
      {parts.amount}
      <Second>{parts.words}</Second>
    </>
  );
}

function ImpliedValue({ row }: { row: OptionScreenRow }) {
  const implied = figureValue(row.impliedVolatility);
  const ratio = figureValue(row.impliedToHistorical);
  return (
    <>
      <FigureText figure={row.impliedVolatility} format={percent} />
      {implied !== null && (
        <Second>
          {ratio !== null
            ? fillWording(OPTION_SCREEN_LABEL.timesRatio, formatScreenRatio(ratio))
            : optionFigureReason(row.impliedToHistorical)}
        </Second>
      )}
    </>
  );
}

function DeltaValue({ row }: { row: OptionScreenRow }) {
  if (row.greeks) return <Signed>{formatGreek("delta", row.greeks.delta, "share")}</Signed>;
  return <Missing reason={optionMissingText(row.greeksMissing)} />;
}

function SpreadValue({ row }: { row: OptionScreenRow }) {
  const spread = figureValue(row.relativeSpread);
  const depth = hasDepth(row);
  return (
    <>
      {spread !== null ? (
        percent(spread)
      ) : (
        <Missing reason={screenBookText(row.book) ?? optionFigureReason(row.relativeSpread)} />
      )}
      {depth && (
        <Second>
          <Pair left={row.bidDepth} right={row.askDepth} />
        </Second>
      )}
    </>
  );
}

function MarketValue({ row }: { row: OptionScreenRow }) {
  return (
    <>
      <FigureText figure={row.marketPrice} format={money} />
      {figureValue(row.marketPrice) !== null && (
        <Second>{OPTION_SCREEN_BASIS_SHORT[row.basisKind] ?? row.basisKind}</Second>
      )}
    </>
  );
}

const OpenInterestValue = ({ row }: { row: OptionScreenRow }) =>
  row.openInterest != null ? (
    <>{formatOptionCount(row.openInterest)}</>
  ) : (
    <Missing reason={OPTION_SCREEN_LABEL.notRecorded} />
  );

function greekText(greeks: OptionGreeksValues | null | undefined, key: keyof OptionGreeksValues) {
  return greeks ? <Signed>{formatGreek(key, greeks[key], "share")}</Signed> : "—";
}

function DetailItem({
  label,
  term,
  children,
}: {
  label: string;
  term?: OptionScreenTerm;
  children: ReactNode;
}) {
  return (
    <div className="min-w-0">
      <dt className="flex items-center gap-0.5 text-[11px] leading-5 text-muted-foreground">
        {label}
        {term && <Term term={term} />}
      </dt>
      <dd className="break-words text-xs tabular-nums text-foreground">{children}</dd>
    </div>
  );
}

/** Everything not in the table row or the phone card's main grid. */
function RowDetails({
  row,
  withOpenInterest,
}: {
  row: OptionScreenRow;
  withOpenInterest: boolean;
}) {
  const greeksMissing = row.greeks ? "" : optionMissingText(row.greeksMissing);
  return (
    <div className="min-w-0">
      <dl
        className="grid grid-cols-2 gap-x-4 gap-y-2 @min-[30rem]:grid-cols-3 @min-[44rem]:grid-cols-4"
        data-testid="screen-row-details"
      >
        {withOpenInterest && (
          <DetailItem label={OPTION_SCREEN_LABEL.openInterest} term="openInterest">
            <OpenInterestValue row={row} />
          </DetailItem>
        )}
        <DetailItem label={OPTION_SCREEN_LABEL.underlyingPrice}>
          {formatOptionMoney(row.underlyingPrice)} {OPTION_SCREEN_LABEL.rial}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.moneyness}>
          {OPTION_ANALYTICS_MONEYNESS_TEXT[row.moneyness] ?? row.moneyness}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.expiry}>
          {formatOptionDate(row.expiryDate)}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.contractSize}>
          {formatOptionCount(row.contractSize)}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.basis}>
          {OPTION_ANALYTICS_BASIS_TEXT[row.basisKind] ?? row.basisKind}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.historical90}>
          {row.historicalVolatility90 != null ? (
            percent(row.historicalVolatility90)
          ) : (
            <Missing reason={optionMissingText("no_historical_volatility")} />
          )}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.impliedToHistorical}>
          <FigureText
            figure={row.impliedToHistorical}
            format={(value) => formatScreenRatio(value)}
          />
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.effectiveLeverage} term="effectiveLeverage">
          <FigureText
            figure={row.effectiveLeverage}
            format={(value) => formatAnalyticsNumber(value, 1, 1)}
          />
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.thetaToPrice} term="thetaToPrice">
          <FigureText figure={row.thetaToPrice} format={(value) => formatOptionPercent(value, 2)} />
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.gamma}>{greekText(row.greeks, "gamma")}</DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.theta}>
          {greekText(row.greeks, "thetaPerDay")}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.vega}>
          {greekText(row.greeks, "vegaPerPoint")}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.rho}>
          {greekText(row.greeks, "rhoPerPoint")}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.bidAsk}>
          {row.bid == null && row.ask == null ? (
            <Missing reason={screenBookText(row.book) ?? ""} />
          ) : (
            <Pair left={row.bid} right={row.ask} />
          )}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.bidAskDepth}>
          {hasDepth(row) ? (
            <Pair left={row.bidDepth} right={row.askDepth} />
          ) : (
            <Missing reason={screenBookText(row.book) ?? ""} />
          )}
        </DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.volume}>{formatOptionCount(row.volume)}</DetailItem>
        <DetailItem label={OPTION_SCREEN_LABEL.tradeValue}>
          {row.tradeValue != null
            ? `${formatOptionMoney(row.tradeValue)} ${OPTION_SCREEN_LABEL.rial}`
            : "—"}
        </DetailItem>
      </dl>
      {greeksMissing && (
        <p className="mt-2 text-[11px] leading-5 text-muted-foreground">
          {OPTION_SCREEN_LABEL.delta}، {OPTION_SCREEN_LABEL.gamma}، {OPTION_SCREEN_LABEL.theta}،{" "}
          {OPTION_SCREEN_LABEL.vega} و {OPTION_SCREEN_LABEL.rho}: {greeksMissing}
        </p>
      )}
      <Flags flags={row.flags} className="mt-2 bg-background/60" />
    </div>
  );
}

// ── Wide layout: the table ───────────────────────────────────────────────────────────────────────────────────────

interface SortProps {
  activeKey: OptionScreenSortKey | null;
  direction: OptionScreenSortDirection;
  onSort: (key: OptionScreenSortKey) => void;
}

function SortButton({
  sortKey,
  label,
  sort,
}: {
  sortKey: OptionScreenSortKey;
  label: string;
  sort: SortProps;
}) {
  const active = sort.activeKey === sortKey;
  const Icon = !active ? ArrowUpDown : sort.direction === "ascending" ? ArrowUp : ArrowDown;
  return (
    <button
      type="button"
      onClick={() => sort.onSort(sortKey)}
      data-testid={`screen-sort-${sortKey}`}
      className={cn(
        "min-h-6 min-w-0 rounded-sm text-start break-words transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
        active && "font-semibold text-foreground",
      )}
    >
      {label}
      <Icon
        aria-hidden="true"
        className={cn("ms-0.5 inline-block size-3 align-[-2px]", !active && "opacity-60")}
      />
    </button>
  );
}

function HeaderCell({
  label,
  secondary,
  sortKey,
  sortOn = "label",
  term,
  sort,
}: {
  label: string;
  secondary?: string;
  sortKey?: OptionScreenSortKey;
  sortOn?: "label" | "secondary";
  term?: OptionScreenTerm;
  sort: SortProps;
}) {
  const ariaSort = !sortKey
    ? undefined
    : sort.activeKey === sortKey
      ? sort.direction
      : ("none" as const);
  const main =
    sortKey && sortOn === "label" ? (
      <SortButton sortKey={sortKey} label={label} sort={sort} />
    ) : (
      label
    );
  return (
    <th scope="col" aria-sort={ariaSort} className="px-1 py-2 text-start align-bottom font-medium">
      <span className="flex items-start gap-0.5">
        <span className="min-w-0 flex-1">
          <span className="block">{main}</span>
          {secondary && (
            <span className="block font-normal">
              {sortKey && sortOn === "secondary" ? (
                <SortButton sortKey={sortKey} label={secondary} sort={sort} />
              ) : (
                secondary
              )}
            </span>
          )}
        </span>
        {term && <Term term={term} size="compact" />}
      </span>
    </th>
  );
}

function TableRow({
  row,
  open,
  detailId,
  onToggle,
}: {
  row: OptionScreenRow;
  open: boolean;
  detailId: string;
  onToggle: () => void;
}) {
  return (
    <>
      <tr
        className={cn("border-b border-border/60 align-top", open && "border-b-0 bg-muted/30")}
        data-testid="screen-row"
        data-contract={row.contractSymbol}
      >
        <td className="px-1 py-2 [overflow-wrap:anywhere]">
          <button
            type="button"
            aria-expanded={open}
            aria-controls={detailId}
            onClick={onToggle}
            data-testid="screen-row-toggle"
            className="flex w-full items-start gap-1 rounded-sm text-start focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ChevronDown
              aria-hidden="true"
              className={cn(
                "mt-0.5 size-3.5 shrink-0 text-muted-foreground transition-transform",
                open && "rotate-180",
              )}
            />
            <span className="min-w-0">
              <span className="block break-words font-medium text-foreground">
                {toPersianDigits(row.contractSymbol)}
              </span>
              <Second>
                {OPTION_ANALYTICS_SIDE_SHORT[row.side] ?? row.side}{" "}
                {toPersianDigits(row.underlyingSymbol)}
              </Second>
              <Second>
                {OPTION_SCREEN_LABEL.strike}{" "}
                <span className="tabular-nums">{formatOptionMoney(row.strikePrice)}</span>
              </Second>
              <span className="sr-only">{OPTION_SCREEN_LABEL.details}</span>
            </span>
          </button>
        </td>
        <td className={CELL}>
          <MarketValue row={row} />
        </td>
        <td className={CELL}>
          <FigureText figure={row.theoreticalValue} format={money} />
        </td>
        <td className={cn(CELL, "font-medium")}>
          <DifferenceValue row={row} />
        </td>
        <td className={CELL}>
          <ImpliedValue row={row} />
        </td>
        <td className={CELL}>
          <DeltaValue row={row} />
        </td>
        <td className={CELL}>
          <SpreadValue row={row} />
        </td>
        <td className={CELL}>
          <OpenInterestValue row={row} />
        </td>
        <td className={CELL}>{toPersianDigits(row.daysToExpiry)}</td>
      </tr>
      <tr id={detailId} hidden={!open} className="border-b border-border/60 bg-muted/30">
        <td colSpan={9} className="px-3 pb-3 pt-1">
          <RowDetails row={row} withOpenInterest={false} />
        </td>
      </tr>
    </>
  );
}

// ── Narrow layout: one card per contract ─────────────────────────────────────────────────────────────────────────

function Figure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0 rounded-md bg-muted/50 px-1.5 py-1.5">
      <dt className="text-[11px] leading-5 text-foreground/75">{label}</dt>
      <dd className="text-[13px] font-medium tabular-nums text-foreground [overflow-wrap:anywhere]">
        {children}
      </dd>
    </div>
  );
}

function RowCard({
  row,
  open,
  detailId,
  headingId,
  onToggle,
}: {
  row: OptionScreenRow;
  open: boolean;
  detailId: string;
  headingId: string;
  onToggle: () => void;
}) {
  return (
    <article
      aria-labelledby={headingId}
      className="rounded-xl border border-border p-3"
      data-testid="screen-row-card"
      data-contract={row.contractSymbol}
    >
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <h4
            id={headingId}
            className="flex flex-wrap items-center gap-x-1.5 gap-y-0.5 text-sm font-semibold text-foreground"
          >
            <span className="break-all">{toPersianDigits(row.contractSymbol)}</span>
            <span className="rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium leading-5 text-foreground">
              {OPTION_ANALYTICS_SIDE_TEXT[row.side] ?? row.side}
            </span>
          </h4>
          <p className="text-xs leading-6 text-muted-foreground">
            {toPersianDigits(row.underlyingSymbol)}، {OPTION_SCREEN_LABEL.strike}{" "}
            <span className="tabular-nums text-foreground">
              {formatOptionMoney(row.strikePrice)}
            </span>
          </p>
        </div>
        <p className="shrink-0 text-end text-[11px] leading-5 text-muted-foreground">
          <span className="block text-sm font-semibold tabular-nums text-foreground">
            {toPersianDigits(row.daysToExpiry)} {OPTION_SCREEN_LABEL.days}
          </span>
          {OPTION_SCREEN_LABEL.daysToExpiry}
        </p>
      </div>
      <dl
        className="mt-2 grid grid-cols-2 gap-1.5 @min-[19rem]:grid-cols-3"
        data-testid="screen-card-figures"
      >
        <Figure label={OPTION_SCREEN_LABEL.marketPrice}>
          <MarketValue row={row} />
        </Figure>
        <Figure label={OPTION_SCREEN_LABEL.theoretical}>
          <FigureText figure={row.theoreticalValue} format={money} />
        </Figure>
        <Figure label={OPTION_SCREEN_LABEL.difference}>
          <DifferenceValue row={row} />
        </Figure>
        <Figure label={OPTION_SCREEN_LABEL.impliedVolatility}>
          <ImpliedValue row={row} />
        </Figure>
        <Figure label={OPTION_SCREEN_LABEL.delta}>
          <DeltaValue row={row} />
        </Figure>
        <Figure label={OPTION_SCREEN_LABEL.spread}>
          <SpreadValue row={row} />
        </Figure>
      </dl>
      <button
        type="button"
        aria-expanded={open}
        aria-controls={detailId}
        onClick={onToggle}
        data-testid="screen-card-toggle"
        className="mt-2 flex min-h-11 w-full items-center justify-center gap-1 rounded-lg border border-border text-xs font-medium text-foreground transition-colors hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
      >
        {open ? OPTION_SCREEN_LABEL.hideDetails : OPTION_SCREEN_LABEL.details}
        <span className="sr-only"> {toPersianDigits(row.contractSymbol)}</span>
        <ChevronDown
          aria-hidden="true"
          className={cn("size-4 transition-transform", open && "rotate-180")}
        />
      </button>
      <div id={detailId} hidden={!open} className="mt-2.5">
        <RowDetails row={row} withOpenInterest />
      </div>
    </article>
  );
}

function TermsGlossary() {
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button
          type="button"
          data-testid="screen-terms"
          className="inline-flex min-h-11 items-center gap-1 rounded-full px-1 text-xs text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        >
          <CircleHelp aria-hidden="true" className="size-4" />
          {OPTION_SCREEN_LABEL.termsHelp}
        </button>
      </PopoverTrigger>
      <PopoverContent
        side="bottom"
        align="start"
        collisionPadding={12}
        className="max-h-[60vh] w-72 max-w-[calc(100vw-1.5rem)] overflow-y-auto p-3 text-xs leading-6"
      >
        <dl className="space-y-2">
          {Object.values(OPTION_SCREEN_TERMS).map((term) => (
            <div key={term.label}>
              <dt className="font-medium text-popover-foreground">{term.label}</dt>
              <dd className="text-popover-foreground/80">{term.help}</dd>
            </div>
          ))}
        </dl>
      </PopoverContent>
    </Popover>
  );
}

// ── The card ─────────────────────────────────────────────────────────────────────────────────────────────────────

/**
 * Change «option-answer-refresh»: in a conversation of the viewer the screen can be run again without a charge, with
 * the filters, order and size it shows. The rows the person reordered, expanded or showed all of stay so; the times of
 * the data stand in the card's own group of data times, so the control names none.
 */
export function OptionScreenCard({ data }: { data: OptionScreenAnalysis }) {
  return (
    <OptionAnswerRefreshBoundary
      saved={data}
      capability="optionScreen"
      pick={(payload) =>
        payload.optionAnalytics?.kind === "Screen" ? payload.optionAnalytics.screen : null
      }
      dataTimeOf={optionScreenDataTime}
    >
      {(shown, refresh) => <OptionScreenCardView data={shown} refresh={refresh} />}
    </OptionAnswerRefreshBoundary>
  );
}

function OptionScreenCardView({
  data,
  refresh: offeredRefresh,
}: {
  data: OptionScreenAnalysis;
  refresh: OptionAnswerRefreshView | null;
}) {
  const compact = useAnswerDensity() === "compact";
  // A picture of the answer is a record of what is on screen; it carries no control.
  const refresh = useIsAnswerPicture() ? null : offeredRefresh;
  const titleId = useId();
  const baseId = useId();
  const [sort, setSort] = useState<SortState | null>(null);
  const [showAll, setShowAll] = useState(false);
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(() => new Set());

  const serverKey = isOptionScreenSortKey(data.sortKey) ? data.sortKey : null;
  const serverDirection: OptionScreenSortDirection =
    data.sortDirection === "ascending" ? "ascending" : "descending";
  const reordered = sort !== null && (sort.key !== serverKey || sort.direction !== serverDirection);
  const activeKey = sort?.key ?? serverKey;
  const activeDirection = sort?.direction ?? serverDirection;

  const rows = useMemo(
    () => (reordered && sort ? sortScreenRows(data.rows, sort.key, sort.direction) : data.rows),
    [data.rows, reordered, sort],
  );
  const position = useMemo(
    () => new Map(data.rows.map((row, index) => [row.contractSymbol, index])),
    [data.rows],
  );
  const visible = showAll ? rows : rows.slice(0, OPTION_SCREEN_VISIBLE_ROWS);
  const hiddenCount = rows.length - Math.min(rows.length, OPTION_SCREEN_VISIBLE_ROWS);
  const times = screenDataTimes(data);
  const idOf = (row: OptionScreenRow, part: string) =>
    `${baseId}-${part}-${position.get(row.contractSymbol)}`;

  const onSort = (key: OptionScreenSortKey) =>
    setSort(
      key === activeKey
        ? { key, direction: flip(activeDirection) }
        : { key, direction: defaultScreenDirection(key) },
    );
  const toggle = (symbol: string) =>
    setExpanded((current) => {
      const next = new Set(current);
      if (next.has(symbol)) next.delete(symbol);
      else next.add(symbol);
      return next;
    });
  const sortProps: SortProps = { activeKey, direction: activeDirection, onSort };
  const narrowOnly = compact ? undefined : "@min-[40rem]:hidden";

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-screen-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-0.5">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {OPTION_SCREEN.title} —{" "}
          {data.underlyingSymbol
            ? toPersianDigits(data.underlyingSymbol)
            : OPTION_SCREEN.wholeMarket}
        </h3>
        <p className="text-xs leading-6 text-muted-foreground" data-testid="screen-counts">
          {screenCountsText(data)}
        </p>
        <p className="text-xs leading-6 text-foreground" data-testid="screen-sort-line">
          {screenSortText(
            activeKey ?? data.sortKey,
            activeDirection,
            !reordered && data.sortIsDefault,
          )}
        </p>
      </header>

      {refresh && (
        <div className="mt-2">
          <OptionAnswerRefreshControl refresh={refresh} dataTime={null} />
          <OptionAnswerRefreshStatus refresh={refresh} />
        </div>
      )}

      <ul
        aria-label={OPTION_SCREEN_LABEL.filters}
        className="mt-2.5 flex flex-wrap gap-1.5"
        data-testid="screen-filters"
      >
        {(data.filters.length === 0
          ? [OPTION_SCREEN.noFilters]
          : data.filters.map(screenFilterText)
        ).map((text) => (
          <li
            key={text}
            className="max-w-full rounded-full border border-border bg-muted/50 px-2.5 py-0.5 text-xs leading-6 text-foreground"
          >
            {text}
          </li>
        ))}
      </ul>

      <div
        role="group"
        aria-label={OPTION_SCREEN_LABEL.dataTimes}
        className="mt-2.5 space-y-0.5 text-[11px] leading-5 text-muted-foreground"
        data-testid="screen-data-times"
      >
        <p data-time="snapshot">{times.snapshot}</p>
        <p data-time="book">{times.book}</p>
        {times.openInterest && <p data-time="open-interest">{times.openInterest}</p>}
      </div>

      {!times.bookIsCurrent && (
        <p
          role="status"
          className="mt-3 flex items-start gap-1.5 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs leading-6 text-foreground"
          data-testid="screen-book-stale"
        >
          <AlertTriangle
            aria-hidden="true"
            className="mt-1 size-3.5 shrink-0 text-muted-foreground"
          />
          <span>{OPTION_SCREEN_LABEL.bookStale}</span>
        </p>
      )}

      {data.rows.length === 0 ? (
        <div
          role="status"
          className="mt-3 rounded-lg border border-dashed border-border px-4 py-6 text-center"
          data-testid="screen-empty"
        >
          <p className="text-sm font-medium text-foreground">{OPTION_SCREEN_LABEL.emptyTitle}</p>
          <p className="mt-1 text-xs leading-6 text-muted-foreground">
            {OPTION_SCREEN_LABEL.emptyHint}
          </p>
        </div>
      ) : (
        <>
          <div className={cn("mt-3", narrowOnly)} data-testid="screen-sort-control">
            <div className="flex items-end gap-2">
              <label className="min-w-0 flex-1 text-xs text-muted-foreground">
                <span className="block leading-5">{OPTION_SCREEN_LABEL.sortControl}</span>
                <select
                  value={activeKey ?? ""}
                  onChange={(event) => {
                    const key = event.target.value;
                    if (isOptionScreenSortKey(key))
                      setSort({ key, direction: defaultScreenDirection(key) });
                  }}
                  className="mt-1 h-11 w-full min-w-0 rounded-md border border-input bg-background px-2 text-sm text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {activeKey === null && (
                    <option value="" disabled>
                      {data.sortKey}
                    </option>
                  )}
                  {OPTION_SCREEN_SORT_ORDER.map((key) => (
                    <option key={key} value={key}>
                      {OPTION_SCREEN_SORT_KEYS[key]}
                    </option>
                  ))}
                </select>
              </label>
              <button
                type="button"
                disabled={activeKey === null}
                onClick={() =>
                  activeKey && setSort({ key: activeKey, direction: flip(activeDirection) })
                }
                data-testid="screen-direction"
                className="inline-flex h-11 shrink-0 items-center gap-1 rounded-md border border-input bg-background px-3 text-xs font-medium text-foreground transition-colors hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50"
              >
                {activeDirection === "ascending" ? (
                  <ArrowUp aria-hidden="true" className="size-4" />
                ) : (
                  <ArrowDown aria-hidden="true" className="size-4" />
                )}
                <span className="sr-only">{OPTION_SCREEN_LABEL.direction}: </span>
                {OPTION_SCREEN_DIRECTIONS[activeDirection]}
              </button>
            </div>
            <TermsGlossary />
          </div>

          {reordered && (
            <div
              className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1"
              data-testid="screen-reordered"
            >
              {data.totalMatches > data.rows.length && (
                <p
                  aria-live="polite"
                  className="min-w-0 flex-1 text-xs leading-6 text-muted-foreground"
                >
                  {fillWording(
                    OPTION_SCREEN_LABEL.reorderedOnly,
                    formatOptionCount(data.rows.length),
                    formatOptionCount(data.totalMatches),
                  )}
                </p>
              )}
              <button
                type="button"
                onClick={() => setSort(null)}
                data-testid="screen-sort-reset"
                className={cn(
                  "min-h-11 shrink-0 rounded-full border border-border px-3 text-xs text-foreground transition-colors hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                  !compact && "@min-[40rem]:min-h-8",
                )}
              >
                {OPTION_SCREEN_LABEL.resetSort}
              </button>
            </div>
          )}

          {!compact && (
            <table
              className={
                "mt-3 hidden w-full table-fixed border-collapse text-xs @min-[40rem]:table"
              }
              data-testid="screen-table"
            >
              <caption className="sr-only">{OPTION_SCREEN.title}</caption>
              <colgroup>
                <col className="w-[14%]" />
                <col className="w-[12%]" />
                <col className="w-[12%]" />
                <col className="w-[10%]" />
                <col className="w-[11%]" />
                <col className="w-[8%]" />
                <col className="w-[12%]" />
                <col className="w-[13%]" />
                <col className="w-[8%]" />
              </colgroup>
              <thead>
                <tr className="border-b border-border text-[11px] leading-5 text-muted-foreground">
                  <HeaderCell label={OPTION_SCREEN_LABEL.contract} sort={sortProps} />
                  <HeaderCell label={OPTION_SCREEN_LABEL.marketPrice} sort={sortProps} />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.theoretical}
                    term="theoretical"
                    sort={sortProps}
                  />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.difference}
                    sortKey="difference"
                    term="difference"
                    sort={sortProps}
                  />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.impliedVolatility}
                    secondary={OPTION_SCREEN_LABEL.impliedToHistorical}
                    sortKey="implied_to_historical"
                    sortOn="secondary"
                    term="impliedVolatility"
                    sort={sortProps}
                  />
                  <HeaderCell label={OPTION_SCREEN_LABEL.delta} term="delta" sort={sortProps} />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.spread}
                    secondary={OPTION_SCREEN_LABEL.depth}
                    sortKey="relative_spread"
                    term="spread"
                    sort={sortProps}
                  />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.openInterest}
                    sortKey="open_interest"
                    term="openInterest"
                    sort={sortProps}
                  />
                  <HeaderCell
                    label={OPTION_SCREEN_LABEL.daysToExpiry}
                    sortKey="days_to_expiry"
                    sort={sortProps}
                  />
                </tr>
              </thead>
              <tbody>
                {visible.map((row) => (
                  <TableRow
                    key={row.contractSymbol}
                    row={row}
                    open={expanded.has(row.contractSymbol)}
                    detailId={idOf(row, "table")}
                    onToggle={() => toggle(row.contractSymbol)}
                  />
                ))}
              </tbody>
            </table>
          )}

          <ul className={cn("mt-3 space-y-2", narrowOnly)} data-testid="screen-cards">
            {visible.map((row) => (
              <li key={row.contractSymbol}>
                <RowCard
                  row={row}
                  open={expanded.has(row.contractSymbol)}
                  detailId={idOf(row, "card")}
                  headingId={idOf(row, "card-title")}
                  onToggle={() => toggle(row.contractSymbol)}
                />
              </li>
            ))}
          </ul>

          {hiddenCount > 0 && (
            <div className="mt-3 flex flex-wrap items-center justify-between gap-2">
              <p className="text-xs leading-6 text-muted-foreground" data-testid="screen-shown">
                {fillWording(
                  OPTION_SCREEN_LABEL.shownRows,
                  formatOptionCount(visible.length),
                  formatOptionCount(rows.length),
                )}
              </p>
              <button
                type="button"
                onClick={() => setShowAll((value) => !value)}
                aria-expanded={showAll}
                data-testid="screen-show-more"
                className={cn(
                  "min-h-11 rounded-full border border-border px-4 text-xs font-medium text-foreground transition-colors hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                  !compact && "@min-[40rem]:min-h-9",
                )}
              >
                {showAll
                  ? OPTION_SCREEN_LABEL.showFewer
                  : fillWording(OPTION_SCREEN_LABEL.showMore, formatOptionCount(hiddenCount))}
              </button>
            </div>
          )}
        </>
      )}

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>{OPTION_SCREEN.note}</p>
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
        <OptionGuideLink kind="screen" />
      </footer>
    </section>
  );
}
