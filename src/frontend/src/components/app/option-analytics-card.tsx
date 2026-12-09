import { useId, type ReactNode } from "react";
import { History } from "lucide-react";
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
import { OptionScenarioCard } from "@/components/app/option-scenario-card";
import { OptionHedgeCard } from "@/components/app/option-hedge-card";
import { OptionSelectionCard } from "@/components/app/option-selection-card";
import { OptionUnderlyingsCard } from "@/components/app/option-underlyings-card";
import { OptionScreenCard } from "@/components/app/option-screen-card";
import {
  OPTION_ANALYTICS_ATM_TITLE,
  OPTION_ANALYTICS_BASIS_TEXT,
  OPTION_ANALYTICS_CHART_TITLE,
  OPTION_ANALYTICS_CONTRACT_TITLE,
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_GREEK_LABEL,
  OPTION_ANALYTICS_GREEKS_TITLE,
  OPTION_ANALYTICS_HISTORICAL_TITLE,
  OPTION_ANALYTICS_LABEL,
  OPTION_ANALYTICS_LIMIT_HIT_NOTE,
  OPTION_ANALYTICS_MONEYNESS_TEXT,
  OPTION_ANALYTICS_SIDE_SHORT,
  OPTION_ANALYTICS_SIDE_TEXT,
  OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE,
  OPTION_ANALYTICS_VOLATILITY_TITLE,
  OPTION_IV_HISTORY,
  OPTION_IV_HISTORY_SIDE_TEXT,
  figureValue,
  fillWording,
  formatAnalyticsDate,
  formatAnalyticsDistance,
  formatAnalyticsMoney,
  formatAnalyticsNumber,
  formatAnalyticsPercent,
  formatGreek,
  optionAnalyticsFeesText,
  optionAnalyticsInputsText,
  optionContractAnalysisDataTime,
  optionMissingText,
  optionVolatilityDataTime,
  volatilityBars,
  volatilityChartSummary,
  type OptionAnalytics,
  type OptionContractAnalysis,
  type OptionGreeksValues,
  type OptionHistoricalVolatilityView,
  type OptionImpliedVolatilityHistoryView,
  type OptionVolatilityAnalysis,
} from "@/lib/chat/option-analytics";
import { formatOptionDateTime } from "@/lib/chat/option-comparison";
import { toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

/*
 * Feature 170 option analytics cards: one contract's figures, and an underlying's historical and at-the-money implied
 * volatility. The server owns and rounds every figure; these components lay them out. A figure the server left out is
 * shown as «—» with its reason, data-quality flags are text with an icon (never colour alone), and nothing scrolls
 * sideways: the layout follows the card's own width (container queries), as in the Feature 168 card.
 */

const GREEK_KEYS: (keyof OptionGreeksValues)[] = [
  "delta",
  "gamma",
  "thetaPerDay",
  "vegaPerPoint",
  "rhoPerPoint",
];

function Tile({ label, children, note }: { label: string; children: ReactNode; note?: ReactNode }) {
  return (
    <div className="min-w-0 rounded-md bg-muted/50 px-2.5 py-2">
      <dt className="text-[11px] leading-5 text-foreground/75">{label}</dt>
      <dd className="text-sm font-medium tabular-nums text-foreground">{children}</dd>
      {note && <dd className="text-[11px] leading-5 text-muted-foreground">{note}</dd>}
    </div>
  );
}

function Detail({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex min-w-0 flex-wrap gap-x-1">
      <dt className="text-muted-foreground">{label}:</dt>
      <dd className="tabular-nums text-foreground">{children}</dd>
    </div>
  );
}

function HistoricalWindows({ windows }: { windows: OptionHistoricalVolatilityView[] }) {
  return (
    <div className="mt-3">
      <h4 className="text-xs font-medium text-foreground">{OPTION_ANALYTICS_HISTORICAL_TITLE}</h4>
      <dl className="mt-1.5 grid grid-cols-3 gap-1.5" data-testid="historical-volatility">
        {windows.map((window) => (
          <Tile
            key={window.windowReturns}
            label={`${toPersianDigits(window.windowReturns)} ${OPTION_ANALYTICS_LABEL.days}`}
          >
            {window.volatility != null ? (
              formatAnalyticsPercent(window.volatility)
            ) : (
              <span>
                —
                <span className="block text-[11px] font-normal leading-5 text-muted-foreground">
                  {optionMissingText(window.missing) || optionMissingText("insufficient_history")}
                </span>
              </span>
            )}
          </Tile>
        ))}
      </dl>
      {windows
        .filter((window) => window.limitHitNote)
        .map((window) => (
          <p key={window.windowReturns} className="mt-1.5 text-xs leading-6 text-muted-foreground">
            در بازهٔ {toPersianDigits(window.windowReturns)} روز،{" "}
            {formatAnalyticsPercent(window.limitHitShare ?? 0, 0)} {OPTION_ANALYTICS_LIMIT_HIT_NOTE}
          </p>
        ))}
    </div>
  );
}

function Greeks({ data }: { data: OptionContractAnalysis }) {
  const greeks = data.greeks;
  if (!greeks) {
    return (
      <p className="mt-3 text-xs text-muted-foreground">
        {OPTION_ANALYTICS_GREEKS_TITLE}: — ({optionMissingText(data.greeksMissing)})
      </p>
    );
  }
  const withPosition = data.quantity > 1;
  return (
    <div className="mt-3 min-w-0">
      <h4 className="text-xs font-medium text-foreground">
        {OPTION_ANALYTICS_GREEKS_TITLE}{" "}
        <span className="font-normal text-muted-foreground">
          (
          {greeks.volatilitySource === "historical"
            ? OPTION_ANALYTICS_LABEL.greeksVolatilityHistorical
            : OPTION_ANALYTICS_LABEL.greeksVolatilityImplied}{" "}
          {formatAnalyticsPercent(greeks.volatility)})
        </span>
      </h4>
      <table
        className="mt-1.5 w-full table-fixed border-collapse text-start text-xs"
        data-testid="greeks"
      >
        <thead>
          <tr className="border-b border-border text-muted-foreground">
            <th scope="col" className="w-[38%] px-1 py-1.5 text-start font-medium">
              <span className="sr-only">{OPTION_ANALYTICS_GREEKS_TITLE}</span>
            </th>
            <th scope="col" className="px-1 py-1.5 text-start font-medium">
              {OPTION_ANALYTICS_LABEL.perShare}
            </th>
            <th scope="col" className="px-1 py-1.5 text-start font-medium">
              {OPTION_ANALYTICS_LABEL.perContract}
            </th>
            {withPosition && (
              <th scope="col" className="px-1 py-1.5 text-start font-medium">
                {OPTION_ANALYTICS_LABEL.wholePosition}
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {GREEK_KEYS.map((key) => (
            <tr key={key} className="border-b border-border/60 last:border-b-0">
              <th scope="row" className="px-1 py-1.5 text-start font-normal text-muted-foreground">
                {OPTION_ANALYTICS_GREEK_LABEL[key]}
              </th>
              <td className="break-words px-1 py-1.5 tabular-nums text-foreground" dir="ltr">
                {formatGreek(key, greeks.perShare[key], "share")}
              </td>
              <td className="break-words px-1 py-1.5 tabular-nums text-foreground" dir="ltr">
                {formatGreek(key, greeks.perContract[key], "contract")}
              </td>
              {withPosition && (
                <td className="break-words px-1 py-1.5 tabular-nums text-foreground" dir="ltr">
                  {formatGreek(key, greeks.position[key], "contract")}
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/**
 * The control and status line of change 168 «option-answer-refresh», under a card's header; nothing in a picture of
 * the answer, which is a record of what is on screen.
 */
function RefreshRow({
  refresh,
  dataTime,
}: {
  refresh: OptionAnswerRefreshView | null;
  dataTime: string | null;
}) {
  if (!refresh) return null;
  return (
    <div className="mt-2">
      <OptionAnswerRefreshControl refresh={refresh} dataTime={dataTime} />
      <OptionAnswerRefreshStatus refresh={refresh} />
    </div>
  );
}

/** The refresh a card may offer: none in a picture of the answer. */
function useOfferedRefresh(offered: OptionAnswerRefreshView | null) {
  return useIsAnswerPicture() ? null : offered;
}

/**
 * Change «option-answer-refresh»: in a conversation of the viewer the card can be brought up to date without a charge
 * for the same contract and quantity. The time beside the button is that of the order book.
 */
export function OptionContractAnalysisCard({ data }: { data: OptionContractAnalysis }) {
  return (
    <OptionAnswerRefreshBoundary
      saved={data}
      capability="optionContractAnalysis"
      pick={(payload) =>
        payload.optionAnalytics?.kind === "ContractAnalysis"
          ? payload.optionAnalytics.contract
          : null
      }
      dataTimeOf={optionContractAnalysisDataTime}
    >
      {(shown, refresh) => <OptionContractAnalysisCardView data={shown} refresh={refresh} />}
    </OptionAnswerRefreshBoundary>
  );
}

function OptionContractAnalysisCardView({
  data,
  refresh: offeredRefresh,
}: {
  data: OptionContractAnalysis;
  refresh: OptionAnswerRefreshView | null;
}) {
  const compact = useAnswerDensity() === "compact";
  const refresh = useOfferedRefresh(offeredRefresh);
  const titleId = useId();
  const basis = data.priceBasis;
  const bidIv = figureValue(data.impliedVolatilityAtBid);
  const askIv = figureValue(data.impliedVolatilityAtAsk);
  const dataTime = formatOptionDateTime(data.inputs.orderBookObservedAt);

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-contract-analysis-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-1">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {OPTION_ANALYTICS_CONTRACT_TITLE} {toPersianDigits(data.contractSymbol)}
        </h3>
        <p className="text-xs leading-6 text-muted-foreground">
          {OPTION_ANALYTICS_SIDE_TEXT[data.side]} {data.underlyingSymbol}،{" "}
          {OPTION_ANALYTICS_LABEL.strike}{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.strikePrice)}
          </span>
          ، {OPTION_ANALYTICS_LABEL.expiry} {formatAnalyticsDate(data.expiryDate)} (
          {toPersianDigits(data.daysToExpiry)} {OPTION_ANALYTICS_LABEL.days})
        </p>
        <p className="text-xs text-muted-foreground">
          {OPTION_ANALYTICS_LABEL.underlyingPrice}:{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.underlyingPrice)}
          </span>{" "}
          ریال (
          {formatOptionDateTime(data.underlyingObservedAt) ??
            formatAnalyticsDate(data.underlyingTradingDate)}
          )
        </p>
      </header>

      <RefreshRow refresh={refresh} dataTime={dataTime} />

      <Flags flags={data.flags} />

      <dl
        className={cn("mt-3 grid grid-cols-2 gap-1.5", !compact && "@min-[34rem]:grid-cols-4")}
        data-testid="contract-main-figures"
      >
        <Tile
          label={OPTION_ANALYTICS_LABEL.marketPrice}
          note={OPTION_ANALYTICS_BASIS_TEXT[basis.kind] ?? basis.kind}
        >
          {basis.price != null ? formatAnalyticsMoney(basis.price) : "—"}
        </Tile>
        <Tile
          label={OPTION_ANALYTICS_LABEL.theoreticalValue}
          note={
            figureValue(data.differenceFromMarket) !== null
              ? `${OPTION_ANALYTICS_LABEL.difference}: ${formatAnalyticsDistance(figureValue(data.differenceFromMarket))}`
              : undefined
          }
        >
          <FigureText figure={data.theoreticalValue} format={formatAnalyticsMoney} />
        </Tile>
        <Tile
          label={OPTION_ANALYTICS_LABEL.impliedVolatility}
          note={
            bidIv !== null && askIv !== null
              ? `${OPTION_ANALYTICS_LABEL.impliedRange}: ${formatAnalyticsPercent(bidIv)} تا ${formatAnalyticsPercent(askIv)}`
              : undefined
          }
        >
          <FigureText
            figure={data.impliedVolatility}
            format={(value) => formatAnalyticsPercent(value)}
          />
        </Tile>
        <Tile
          label={OPTION_ANALYTICS_LABEL.breakEven}
          note={
            figureValue(data.breakEvenDistance) !== null
              ? formatAnalyticsDistance(figureValue(data.breakEvenDistance))
              : undefined
          }
        >
          <FigureText figure={data.breakEven} format={formatAnalyticsMoney} />
        </Tile>
      </dl>

      <Greeks data={data} />

      <dl className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs" data-testid="contract-details">
        <Detail label={OPTION_ANALYTICS_LABEL.intrinsicValue}>
          {formatAnalyticsMoney(data.intrinsicValue)}
        </Detail>
        <Detail label={OPTION_ANALYTICS_LABEL.timeValue}>
          <FigureText figure={data.timeValueAtMarket} format={formatAnalyticsMoney} />
        </Detail>
        <Detail label={OPTION_ANALYTICS_LABEL.simpleLeverage}>
          <FigureText
            figure={data.simpleLeverage}
            format={(value) => formatAnalyticsNumber(value, 1, 1)}
          />
        </Detail>
        <Detail label={OPTION_ANALYTICS_LABEL.effectiveLeverage}>
          <FigureText
            figure={data.effectiveLeverage}
            format={(value) => formatAnalyticsNumber(value, 1, 1)}
          />
        </Detail>
        <Detail label={OPTION_ANALYTICS_LABEL.moneyness}>
          {OPTION_ANALYTICS_MONEYNESS_TEXT[data.moneyness] ?? data.moneyness} (
          {OPTION_ANALYTICS_LABEL.moneynessRatio} {formatAnalyticsNumber(data.moneynessRatio, 3, 3)}
          )
        </Detail>
        {data.quantity > 1 && (
          <Detail
            label={`${OPTION_ANALYTICS_LABEL.position} (${toPersianDigits(data.quantity)} قرارداد)`}
          >
            <FigureText figure={data.positionValue} format={formatAnalyticsMoney} /> ریال
          </Detail>
        )}
      </dl>
      {data.priceSource === "theoretical" && (
        <p className="mt-2 text-xs leading-6 text-muted-foreground">
          {OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE}
        </p>
      )}

      <HistoricalWindows windows={data.historicalVolatility} />

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>{optionAnalyticsInputsText(data.inputs)}</p>
        <p>{optionAnalyticsFeesText(data.inputs, data.side)}</p>
        {/* With the refresh control the time of the order book stands beside the button. */}
        {dataTime && !refresh && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
        <OptionGuideLink kind="contractAnalysis" />
      </footer>
    </section>
  );
}

/** Horizontal bars in HTML: same numbers as the text below, so the bars are hidden from screen readers. */
function VolatilityChart({ data }: { data: OptionVolatilityAnalysis }) {
  const bars = volatilityBars(data);
  if (bars.length === 0) return null;
  const maximum = Math.max(...bars.map((bar) => bar.value), 0.0001);
  return (
    <figure className="mt-3" data-testid="volatility-chart">
      <figcaption className="text-xs font-medium text-foreground">
        {OPTION_ANALYTICS_CHART_TITLE}
      </figcaption>
      <p className="sr-only">{volatilityChartSummary(bars)}</p>
      <ul aria-hidden="true" className="mt-1.5 space-y-1">
        {bars.map((bar) => (
          <li
            key={bar.key}
            className="grid grid-cols-[7.5rem_1fr_3.5rem] items-center gap-2 text-[11px]"
          >
            <span className="truncate text-muted-foreground">{bar.label}</span>
            <span className="h-2.5 overflow-hidden rounded-full bg-muted">
              <span
                className={cn(
                  "block h-full rounded-full",
                  bar.kind === "historical" ? "bg-foreground/45" : "bg-primary",
                )}
                style={{ width: `${Math.max(2, (bar.value / maximum) * 100)}%` }}
              />
            </span>
            <span className="tabular-nums text-foreground">
              {formatAnalyticsPercent(bar.value)}
            </span>
          </li>
        ))}
      </ul>
    </figure>
  );
}

/** Track with a marker: where the latest value sits between the window's minimum (start) and maximum (end). */
function RankRangeBar({ rank }: { rank: number }) {
  const share = Math.min(1, Math.max(0, rank));
  return (
    <div
      aria-hidden="true"
      className="relative mt-2 h-2 rounded-full bg-muted"
      data-testid="iv-rank-bar"
    >
      <span
        className="absolute top-1/2 size-3.5 -translate-y-1/2 rounded-full border-2 border-card bg-foreground"
        style={{ insetInlineStart: `calc(${share * 100}% - ${share * 0.875}rem)` }}
      />
    </div>
  );
}

/** Fill from the start: the share of the window's days below the latest value. */
function PercentileBar({ percentile }: { percentile: number }) {
  const share = Math.min(1, Math.max(0, percentile));
  return (
    <div
      aria-hidden="true"
      className="mt-2 h-2 overflow-hidden rounded-full bg-muted"
      data-testid="iv-percentile-bar"
    >
      <span
        className="block h-full rounded-full bg-foreground/55"
        style={{ width: `${Math.max(share * 100, share > 0 ? 2 : 0)}%` }}
      />
    </div>
  );
}

function HistoryMeasure({
  label,
  help,
  value,
  children,
}: {
  label: string;
  help: string;
  value: string | null;
  children: ReactNode;
}) {
  return (
    <div className="mt-3">
      <div className="flex items-center justify-between gap-2 text-xs">
        <span className="flex items-center gap-0.5 font-medium text-foreground">
          {label}
          <TermHelp
            term={label}
            help={help}
            buttonLabel={fillWording(OPTION_IV_HISTORY.helpButton, label)}
          />
        </span>
        {value && (
          <span className="text-sm font-semibold tabular-nums text-foreground">{value}</span>
        )}
      </div>
      {children}
    </div>
  );
}

function ImpliedVolatilityHistorySide({ view }: { view: OptionImpliedVolatilityHistoryView }) {
  const sideName = OPTION_IV_HISTORY_SIDE_TEXT[view.side] ?? view.side;
  const rank = figureValue(view.rank);
  const percentile = figureValue(view.percentile);
  const enough = view.observations >= view.minimumObservations;
  return (
    <div
      className="min-w-0 rounded-lg bg-muted/40 px-3 py-2.5"
      data-testid="iv-history-side"
      data-side={view.side}
    >
      <h5 className="text-xs font-semibold text-foreground">{sideName}</h5>
      {view.observations === 0 ? (
        <p className="mt-1 text-xs leading-6 text-muted-foreground" data-testid="iv-history-none">
          {OPTION_IV_HISTORY.none}
        </p>
      ) : (
        <>
          {view.latest != null && view.latestDate && (
            <p className="mt-1 flex flex-wrap items-baseline gap-x-2 text-xs leading-6 text-muted-foreground">
              <span>{OPTION_IV_HISTORY.latestLabel}</span>
              <span className="text-base font-semibold tabular-nums text-foreground">
                {formatAnalyticsPercent(view.latest)}
              </span>
              <span>
                {fillWording(
                  OPTION_IV_HISTORY.latestOf,
                  formatAnalyticsDate(view.latestDate),
                  toPersianDigits(view.latestContractSymbol ?? "—"),
                )}
              </span>
            </p>
          )}
          {!enough ? (
            <p
              className="mt-2 text-xs leading-6 text-foreground"
              data-testid="iv-history-insufficient"
            >
              {fillWording(
                OPTION_IV_HISTORY.insufficient,
                toPersianDigits(view.observations),
                toPersianDigits(view.minimumObservations),
              )}
            </p>
          ) : (
            <>
              <HistoryMeasure
                label={OPTION_IV_HISTORY.rankLabel}
                help={OPTION_IV_HISTORY.rankHelp}
                value={rank !== null ? formatAnalyticsPercent(rank, 0) : null}
              >
                {rank !== null && view.minimum != null && view.maximum != null ? (
                  <>
                    <RankRangeBar rank={rank} />
                    <div
                      aria-hidden="true"
                      className="mt-1 flex justify-between gap-2 text-[11px] leading-5 text-muted-foreground"
                    >
                      <span>
                        {OPTION_IV_HISTORY.minimum}{" "}
                        <span className="tabular-nums text-foreground">
                          {formatAnalyticsPercent(view.minimum)}
                        </span>
                      </span>
                      <span>
                        {OPTION_IV_HISTORY.maximum}{" "}
                        <span className="tabular-nums text-foreground">
                          {formatAnalyticsPercent(view.maximum)}
                        </span>
                      </span>
                    </div>
                    <p
                      className="mt-1 text-xs leading-6 text-muted-foreground"
                      data-testid="iv-rank-text"
                    >
                      {fillWording(
                        OPTION_IV_HISTORY.rank,
                        formatAnalyticsPercent(view.minimum),
                        formatAnalyticsPercent(view.maximum),
                        formatAnalyticsPercent(rank, 0),
                      )}
                    </p>
                  </>
                ) : (
                  <p
                    className="mt-1 text-xs leading-6 text-muted-foreground"
                    data-testid="iv-rank-text"
                  >
                    {OPTION_IV_HISTORY.flatRange}
                  </p>
                )}
              </HistoryMeasure>
              <HistoryMeasure
                label={OPTION_IV_HISTORY.percentileLabel}
                help={OPTION_IV_HISTORY.percentileHelp}
                value={percentile !== null ? formatAnalyticsPercent(percentile, 0) : null}
              >
                {percentile !== null ? (
                  <>
                    <PercentileBar percentile={percentile} />
                    <p
                      className="mt-1 text-xs leading-6 text-muted-foreground"
                      data-testid="iv-percentile-text"
                    >
                      {fillWording(
                        OPTION_IV_HISTORY.percentile,
                        formatAnalyticsPercent(percentile, 0),
                      )}
                    </p>
                  </>
                ) : (
                  <p className="mt-1 text-xs leading-6 text-muted-foreground">
                    — {optionMissingText(view.percentile.missing)}
                  </p>
                )}
              </HistoryMeasure>
            </>
          )}
          {view.windowFrom && view.windowTo && (
            <p
              className="mt-2 text-[11px] leading-5 text-muted-foreground"
              data-testid="iv-history-window"
            >
              {fillWording(
                OPTION_IV_HISTORY.window,
                toPersianDigits(view.observations),
                formatAnalyticsDate(view.windowFrom),
                formatAnalyticsDate(view.windowTo),
                toPersianDigits(view.windowTradingDays),
              )}
            </p>
          )}
          {view.backfilledObservations > 0 && view.backfilledThrough && (
            <p
              className="mt-1 flex items-start gap-1.5 text-[11px] leading-5 text-foreground"
              data-testid="iv-history-backfilled"
            >
              <History
                aria-hidden="true"
                className="mt-0.5 size-3.5 shrink-0 text-muted-foreground"
              />
              <span>
                {fillWording(
                  OPTION_IV_HISTORY.backfilled,
                  toPersianDigits(view.backfilledObservations),
                  formatAnalyticsDate(view.backfilledThrough),
                )}
              </span>
            </p>
          )}
        </>
      )}
    </div>
  );
}

/** Feature 172: per side, the latest implied volatility against the window's range (rank) and days (percentile). */
function ImpliedVolatilityHistory({
  history,
}: {
  history: OptionImpliedVolatilityHistoryView[] | null | undefined;
}) {
  const compact = useAnswerDensity() === "compact";
  const titleId = useId();
  if (!history || history.length === 0) return null;
  return (
    <section aria-labelledby={titleId} className="mt-3" data-testid="iv-history">
      <h4 id={titleId} className="text-xs font-medium text-foreground">
        {OPTION_IV_HISTORY.title}
      </h4>
      <div className={cn("mt-1.5 grid gap-1.5", !compact && "@min-[34rem]:grid-cols-2")}>
        {history.map((view) => (
          <ImpliedVolatilityHistorySide key={view.side} view={view} />
        ))}
      </div>
      <p className="mt-1.5 text-[11px] leading-5 text-muted-foreground">
        {OPTION_IV_HISTORY.basis} {OPTION_IV_HISTORY.neutral}
      </p>
    </section>
  );
}

/**
 * Change «option-answer-refresh»: the same underlying asked again without a charge. The time beside the button is that
 * of the underlying's price, from which the historical volatility is computed; the order book time stays in the footer.
 */
export function OptionVolatilityCard({ data }: { data: OptionVolatilityAnalysis }) {
  return (
    <OptionAnswerRefreshBoundary
      saved={data}
      capability="optionVolatility"
      pick={(payload) =>
        payload.optionAnalytics?.kind === "Volatility" ? payload.optionAnalytics.volatility : null
      }
      dataTimeOf={optionVolatilityDataTime}
    >
      {(shown, refresh) => <OptionVolatilityCardView data={shown} refresh={refresh} />}
    </OptionAnswerRefreshBoundary>
  );
}

function OptionVolatilityCardView({
  data,
  refresh: offeredRefresh,
}: {
  data: OptionVolatilityAnalysis;
  refresh: OptionAnswerRefreshView | null;
}) {
  const refresh = useOfferedRefresh(offeredRefresh);
  const titleId = useId();
  const dataTime = formatOptionDateTime(data.inputs.orderBookObservedAt);
  const underlyingTime =
    formatOptionDateTime(data.underlyingObservedAt) ??
    formatAnalyticsDate(data.underlyingTradingDate);
  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-volatility-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-1">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {OPTION_ANALYTICS_VOLATILITY_TITLE} {data.underlyingSymbol}
        </h3>
        <p className="text-xs text-muted-foreground">
          {OPTION_ANALYTICS_LABEL.underlyingPrice}:{" "}
          <span className="tabular-nums text-foreground">
            {formatAnalyticsMoney(data.underlyingPrice)}
          </span>{" "}
          ریال ({underlyingTime})
        </p>
      </header>

      <RefreshRow refresh={refresh} dataTime={underlyingTime} />

      <Flags flags={data.flags} />
      <HistoricalWindows windows={data.historicalVolatility} />
      <VolatilityChart data={data} />

      {data.atTheMoney.length > 0 && (
        <div className="mt-3">
          <h4 className="text-xs font-medium text-foreground">{OPTION_ANALYTICS_ATM_TITLE}</h4>
          <ul className="mt-1.5 divide-y divide-border/60" data-testid="atm-volatility">
            {data.atTheMoney.map((row) => (
              <li
                key={row.contractSymbol}
                className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5 py-1.5 text-xs"
              >
                <span className="min-w-0 text-muted-foreground">
                  {formatAnalyticsDate(row.expiryDate)} ({toPersianDigits(row.daysToExpiry)} روز)،{" "}
                  {OPTION_ANALYTICS_SIDE_SHORT[row.side]}{" "}
                  <span className="text-foreground">{toPersianDigits(row.contractSymbol)}</span>،{" "}
                  {OPTION_ANALYTICS_LABEL.strike}{" "}
                  <span className="tabular-nums">{formatAnalyticsMoney(row.strikePrice)}</span>
                </span>
                <span className="text-end font-medium tabular-nums text-foreground">
                  <FigureText
                    figure={row.impliedVolatility}
                    format={(value) => formatAnalyticsPercent(value)}
                  />
                  <span className="block text-[11px] font-normal text-muted-foreground">
                    {OPTION_ANALYTICS_LABEL.basis}:{" "}
                    {OPTION_ANALYTICS_BASIS_TEXT[row.basisKind] ?? row.basisKind}
                  </span>
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}

      <ImpliedVolatilityHistory history={data.impliedVolatilityHistory} />

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>{optionAnalyticsInputsText(data.inputs)}</p>
        {dataTime && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
        <OptionGuideLink kind="volatility" />
      </footer>
    </section>
  );
}

/** The card of an option analytics answer; nothing for a kind this version does not draw. */
export function OptionAnalyticsCard({ data }: { data: OptionAnalytics }) {
  if (data.kind === "ContractAnalysis" && data.contract)
    return <OptionContractAnalysisCard data={data.contract} />;
  if (data.kind === "Volatility" && data.volatility)
    return <OptionVolatilityCard data={data.volatility} />;
  if (data.kind === "Scenario" && data.scenario) return <OptionScenarioCard data={data.scenario} />;
  if (data.kind === "Screen" && data.screen) return <OptionScreenCard data={data.screen} />;
  if (data.kind === "Underlyings" && data.underlyings)
    return <OptionUnderlyingsCard data={data.underlyings} />;
  if (data.kind === "Hedge" && data.hedge) return <OptionHedgeCard data={data.hedge} />;
  if (data.kind === "Selection" && data.selection)
    return <OptionSelectionCard data={data.selection} />;
  return null;
}
