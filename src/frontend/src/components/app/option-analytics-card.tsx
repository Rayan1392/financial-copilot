import { useId, type ReactNode } from "react";
import { AlertTriangle } from "lucide-react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { OptionScenarioCard } from "@/components/app/option-scenario-card";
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
  figureValue,
  formatAnalyticsDate,
  formatAnalyticsDistance,
  formatAnalyticsMoney,
  formatAnalyticsNumber,
  formatAnalyticsPercent,
  formatGreek,
  optionAnalyticsFeesText,
  optionAnalyticsInputsText,
  optionFigureReason,
  optionFlagText,
  optionMissingText,
  volatilityBars,
  volatilityChartSummary,
  type OptionAnalytics,
  type OptionContractAnalysis,
  type OptionFigure,
  type OptionGreeksValues,
  type OptionHistoricalVolatilityView,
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

function Flags({ flags }: { flags: string[] }) {
  if (flags.length === 0) return null;
  return (
    <ul
      role="status"
      aria-label="هشدارهای داده"
      data-testid="option-analytics-flags"
      className="mt-3 space-y-1 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs leading-6 text-foreground"
    >
      {flags.map((flag) => (
        <li key={flag} data-flag={flag} className="flex items-start gap-1.5">
          <AlertTriangle
            aria-hidden="true"
            className="mt-1 size-3.5 shrink-0 text-muted-foreground"
          />
          <span>{optionFlagText(flag)}</span>
        </li>
      ))}
    </ul>
  );
}

/** A figure with its value, or «—» and the reason the server gave. */
function FigureText({
  figure,
  format,
}: {
  figure: OptionFigure | null | undefined;
  format: (value: number) => string;
}) {
  const value = figureValue(figure);
  if (value !== null) return <>{format(value)}</>;
  const reason = optionFigureReason(figure);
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

export function OptionContractAnalysisCard({ data }: { data: OptionContractAnalysis }) {
  const compact = useAnswerDensity() === "compact";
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
        {dataTime && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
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

export function OptionVolatilityCard({ data }: { data: OptionVolatilityAnalysis }) {
  const titleId = useId();
  const dataTime = formatOptionDateTime(data.inputs.orderBookObservedAt);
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
          ریال (
          {formatOptionDateTime(data.underlyingObservedAt) ??
            formatAnalyticsDate(data.underlyingTradingDate)}
          )
        </p>
      </header>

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

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p>{optionAnalyticsInputsText(data.inputs)}</p>
        {dataTime && (
          <p>
            {OPTION_ANALYTICS_LABEL.dataTime}: {dataTime}
          </p>
        )}
        <p>{OPTION_ANALYTICS_DISCLAIMER}</p>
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
  return null;
}
