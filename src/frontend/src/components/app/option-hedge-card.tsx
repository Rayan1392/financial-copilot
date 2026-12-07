import { useId, useState, type ReactNode } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import { fillWording } from "@/lib/chat/option-analytics";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
  formatOptionPercent,
  formatOptionRatio,
} from "@/lib/chat/option-comparison";
import {
  OPTION_HEDGE,
  OPTION_HEDGE_COLUMNS,
  OPTION_HEDGE_EMPTINESS,
  OPTION_HEDGE_NOTES,
  OPTION_HEDGE_ROW_STATUS,
  OPTION_HEDGE_VISIBLE_CONTRACTS,
  baselineText,
  costText,
  coverageText,
  expiryTitle,
  formatBoth,
  formatRial,
  formatToman,
  frontierCertificationText,
  frontierSampleLabel,
  hedgeHoldingText,
  hedgeTitle,
  legText,
  listedFrontierPoints,
  marginalCostPerPercent,
  maximumStatement,
  outcomeText,
  scenarioColumn,
  statusText,
  zeroLossStatement,
  type OptionHedgeAnalysis,
  type OptionHedgeContractRow,
  type OptionHedgeExpiryView,
  type OptionHedgeFrontierPoint,
  type OptionHedgeResultView,
} from "@/lib/chat/option-hedge";
import { cn } from "@/lib/utils";

/*
 * Feature 188 part B: the protective put hedge card (B.7). Order: header (holding and its reading, prices, book time,
 * unhedged outcome), the expiry summary in date order with no cross-expiry ranking, the open expiry's results and its
 * Sampled Pareto Frontier, then the contract table, then the notes. Every statement follows the status of the result
 * it describes (B.4.7); a status other than `optimal` is shown next to its figure.
 */
export function OptionHedgeCard({ data }: { data: OptionHedgeAnalysis }) {
  const titleId = useId();
  const open = data.expiries.find((expiry) => expiry.isOpen);
  const empty = data.emptiness !== "none";

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-hedge-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-0.5 text-xs leading-6">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {hedgeTitle(data)}
        </h3>
        <p className="text-foreground">{hedgeHoldingText(data)}</p>
        <p className="text-muted-foreground">
          {fillWording(OPTION_HEDGE.sharePrice, formatBoth(data.underlyingPrice))}{" "}
          {formatOptionDateTime(data.underlyingObservedAt) &&
            `(${formatOptionDateTime(data.underlyingObservedAt)})`}
        </p>
        {data.holding.entryPriceRial != null && (
          <p className="text-muted-foreground">
            {fillWording(OPTION_HEDGE.entryPrice, formatBoth(data.holding.entryPriceRial))}
          </p>
        )}
        <p className="text-muted-foreground" data-testid="hedge-book">
          {data.orderBookIsCurrent && data.orderBookObservedAt
            ? fillWording(
                OPTION_HEDGE.bookTime,
                formatOptionDateTime(data.orderBookObservedAt) ?? "—",
              )
            : OPTION_HEDGE.bookNotCurrent}
        </p>
        <p className="text-foreground" data-testid="hedge-unhedged">
          {OPTION_HEDGE.unhedged}:{" "}
          {data.unhedged
            .map((outcome) => `${baselineText(outcome.baseline)} ${outcomeText(outcome)}`)
            .join("؛ ")}
        </p>
      </header>

      {empty ? (
        <p
          className="mt-3 rounded-xl border border-border p-3 text-sm leading-7"
          data-testid="hedge-emptiness"
        >
          {OPTION_HEDGE_EMPTINESS[data.emptiness] ?? OPTION_HEDGE_EMPTINESS.no_put}
        </p>
      ) : (
        <>
          <p className="mt-3 text-xs leading-6 text-foreground" data-testid="hedge-qualifier">
            {OPTION_HEDGE.qualifier}
          </p>
          <ExpirySummary expiries={data.expiries} />
          {open && <OpenExpiry expiry={open} budgetRial={data.holding.budgetRial ?? null} />}
        </>
      )}

      <ContractTable rows={data.contracts} />

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        {!empty && <p>{OPTION_HEDGE.fillability}</p>}
        {data.notes
          .filter((note) => note !== "at_expiry_only" || empty)
          .map((note) =>
            OPTION_HEDGE_NOTES[note] ? <p key={note}>{OPTION_HEDGE_NOTES[note]}</p> : null,
          )}
        <OptionGuideLink kind="hedge" />
      </footer>
    </section>
  );
}

function StatusBadge({ status }: { status: string }) {
  if (status === "optimal") return null;
  return (
    <span
      className="ms-1 rounded-md bg-muted px-1.5 py-0.5 text-[11px] text-muted-foreground"
      data-testid="hedge-status"
    >
      {statusText(status)}
    </span>
  );
}

function ExpirySummary({ expiries }: { expiries: OptionHedgeExpiryView[] }) {
  return (
    <div className="mt-3" data-testid="hedge-expiries">
      <h4 className="text-xs font-medium text-foreground">{OPTION_HEDGE.expiriesTitle}</h4>
      <p className="text-[11px] leading-5 text-muted-foreground">{OPTION_HEDGE.expiriesNote}</p>
      <ul className="mt-1.5 space-y-2">
        {expiries.map((expiry) => (
          <li
            key={expiry.expiry}
            className={cn(
              "rounded-xl border border-border p-3 text-xs leading-6",
              expiry.isOpen && "border-emerald/60",
            )}
            data-expiry={expiry.expiry}
          >
            <p className="font-medium text-foreground">
              {expiryTitle(expiry)}{" "}
              <span className="font-normal text-muted-foreground">
                {fillWording(
                  OPTION_HEDGE.executable,
                  formatOptionCount(expiry.executable),
                  formatOptionCount(expiry.evaluated),
                )}
              </span>
            </p>
            <p>
              <span className="text-muted-foreground">{OPTION_HEDGE.maximumProtection}: </span>
              {maximumStatement(expiry.maximumProtection)}
              {expiry.maximumProtection.legs.length > 0 &&
                `؛ ${costText(expiry.maximumProtection)}`}
              <StatusBadge status={expiry.maximumProtection.status} />
            </p>
            {expiry.zeroLoss.map((zero) => (
              <p key={zero.baseline}>
                <span className="text-muted-foreground">
                  {OPTION_HEDGE.zeroLoss} ({baselineText(zero.baseline)}):{" "}
                </span>
                {zeroLossStatement(zero.result)}
                <StatusBadge status={zero.result.status} />
              </p>
            ))}
          </li>
        ))}
      </ul>
    </div>
  );
}

function OpenExpiry({
  expiry,
  budgetRial,
}: {
  expiry: OptionHedgeExpiryView;
  budgetRial: number | null;
}) {
  const points = listedFrontierPoints(expiry);
  return (
    <div className="mt-4" data-testid="hedge-open-expiry">
      <h4 className="text-xs font-medium text-foreground">
        {fillWording(OPTION_HEDGE.openExpiryTitle, formatOptionDate(expiry.expiry))}
      </h4>
      <p className="text-[11px] leading-5 text-muted-foreground">{OPTION_HEDGE.openExpiryNote}</p>
      <div className="mt-2 space-y-2">
        <ResultBlock
          title={OPTION_HEDGE.maximumProtection}
          statement={maximumStatement(expiry.maximumProtection)}
          result={expiry.maximumProtection}
          days={expiry.daysToExpiry}
        />
        {expiry.zeroLoss.map((zero) => (
          <ResultBlock
            key={zero.baseline}
            title={`${OPTION_HEDGE.zeroLoss} (${baselineText(zero.baseline)})`}
            statement={zeroLossStatement(zero.result)}
            result={zero.result}
            days={expiry.daysToExpiry}
          />
        ))}
        {expiry.budgetResult && (
          <ResultBlock
            title={fillWording(
              OPTION_HEDGE.budgetResult,
              formatToman(budgetRial ?? expiry.budgetResult.requiredBudgetRial),
            )}
            statement={
              expiry.budgetResult.legs.length === 0 && expiry.budgetResult.status !== "undetermined"
                ? OPTION_HEDGE.budgetTooSmall
                : maximumStatement(expiry.budgetResult)
            }
            result={expiry.budgetResult}
            days={expiry.daysToExpiry}
          />
        )}
        {expiry.lossLimitResult && (
          <ResultBlock
            title={OPTION_HEDGE.lossLimitResult}
            statement={
              expiry.lossLimitResult.status === "infeasible"
                ? OPTION_HEDGE.lossLimitNotAchievable
                : expiry.lossLimitResult.status === "undetermined"
                  ? OPTION_HEDGE.notDetermined
                  : costText(expiry.lossLimitResult)
            }
            result={expiry.lossLimitResult}
            days={expiry.daysToExpiry}
          />
        )}
      </div>
      {points.length > 0 && <Frontier points={points} expiry={expiry} />}
    </div>
  );
}

function ResultBlock({
  title,
  statement,
  result,
  days,
}: {
  title: string;
  statement: string;
  result: OptionHedgeResultView;
  days: number;
}) {
  const [showScenario, setShowScenario] = useState(false);
  const picture = useIsAnswerPicture();
  const hasHedge =
    result.legs.length > 0 && result.status !== "undetermined" && result.status !== "infeasible";
  return (
    <div
      className="rounded-xl border border-border p-3 text-xs leading-6"
      data-testid="hedge-result"
    >
      <p className="font-medium text-foreground">
        {title}: <span className="font-normal">{statement}</span>
        <StatusBadge status={result.status} />
      </p>
      {hasHedge && (
        <>
          <p className="text-muted-foreground">
            {costText(result)}؛ {coverageText(result)}
          </p>
          <p>
            {result.outcomes
              .map((outcome) => `${baselineText(outcome.baseline)}: ${outcomeText(outcome)}`)
              .join("؛ ")}
          </p>
          <ul className="mt-1 list-inside list-disc text-foreground">
            {result.legs.map((leg) => (
              <li key={`${leg.contractSymbol}-${leg.level}`}>
                <bdi>{legText(leg)}</bdi>
              </li>
            ))}
          </ul>
          {result.scenario && result.scenario.length > 0 && !picture && (
            <button
              type="button"
              className="mt-1 text-xs font-medium text-emerald underline-offset-4 hover:underline"
              onClick={() => setShowScenario((shown) => !shown)}
              aria-expanded={showScenario}
            >
              {showScenario ? OPTION_HEDGE.hideScenario : OPTION_HEDGE.showScenario}
            </button>
          )}
          {result.scenario && (showScenario || picture) && <Scenario result={result} days={days} />}
        </>
      )}
    </div>
  );
}

function Scenario({ result, days }: { result: OptionHedgeResultView; days: number }) {
  const nodes = result.scenario ?? [];
  const offsets = [...new Set(nodes.map((node) => node.dayOffset))].sort((a, b) => a - b);
  const moves = [...new Set(nodes.map((node) => node.move))].sort((a, b) => b - a);
  return (
    <div className="mt-2 overflow-x-auto" data-testid="hedge-scenario">
      <p className="font-medium text-foreground">{OPTION_HEDGE.scenarioTitle}</p>
      <table className="w-full text-[11px] leading-5">
        <thead className="text-muted-foreground">
          <tr>
            <th className="px-1 text-start font-medium">—</th>
            {offsets.map((offset) => (
              <th key={offset} className="px-1 text-start font-medium">
                {scenarioColumn(offset, days)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {moves.map((move) => (
            <tr key={move} className="border-t border-border">
              <td className="px-1">{move === 0 ? "۰٪" : formatOptionPercent(move, 0)}</td>
              {offsets.map((offset) => {
                const node = nodes.find((item) => item.move === move && item.dayOffset === offset);
                return (
                  <td key={offset} className="px-1 tabular-nums">
                    {node ? (
                      <>
                        {OPTION_HEDGE.scenarioHedged} {signedToman(node.hedgedProfitLossRial)}
                        <span className="block text-muted-foreground">
                          {OPTION_HEDGE.scenarioUnhedged} {signedToman(node.unhedgedProfitLossRial)}
                        </span>
                      </>
                    ) : (
                      "—"
                    )}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
      {nodes.some((node) => node.isModelValue) && (
        <p className="mt-1 text-[11px] text-muted-foreground">{OPTION_HEDGE.scenarioModel}</p>
      )}
    </div>
  );
}

function signedToman(rial: number): string {
  if (rial > 0) return `+${formatToman(rial)}`;
  if (rial < 0) return `−${formatToman(Math.abs(rial))}`;
  return formatToman(0);
}

/** Cost against loss on today's value: certified points solid, approximate points hollow (AC-B10). */
function Frontier({
  points,
  expiry,
}: {
  points: OptionHedgeFrontierPoint[];
  expiry: OptionHedgeExpiryView;
}) {
  const width = 280;
  const height = 140;
  const pad = 16;
  const values = points.map((point) => ({
    point,
    cost: point.result.requiredBudgetRial,
    loss:
      point.result.outcomes.find((outcome) => outcome.baseline === "current")?.maxNetLossRial ?? 0,
  }));
  const maxCost = Math.max(1, ...values.map((value) => value.cost));
  const losses = values.map((value) => value.loss);
  const minLoss = Math.min(0, ...losses);
  const maxLoss = Math.max(1, ...losses);
  const x = (cost: number) => pad + ((width - 2 * pad) * cost) / maxCost;
  const y = (loss: number) =>
    pad + ((height - 2 * pad) * (maxLoss - loss)) / (maxLoss - minLoss || 1);

  return (
    <div className="mt-3" data-testid="hedge-frontier">
      <h5 className="text-xs font-medium text-foreground">{OPTION_HEDGE.frontierTitle}</h5>
      <svg
        viewBox={`0 0 ${width} ${height}`}
        className="mt-1 h-36 w-full max-w-sm"
        role="img"
        aria-label={`${OPTION_HEDGE.frontierTitle}. ${OPTION_HEDGE.frontierAxes}`}
      >
        <line
          x1={pad}
          y1={height - pad}
          x2={width - pad}
          y2={height - pad}
          className="stroke-border"
        />
        <line x1={pad} y1={pad} x2={pad} y2={height - pad} className="stroke-border" />
        {values.map(({ point, cost, loss }) => (
          <circle
            key={`${point.samplePercent}-${point.isMaximumProtectionSample}`}
            cx={x(cost)}
            cy={y(loss)}
            r={4}
            data-certified={point.certifiedParetoOptimal}
            className={cn(
              "stroke-emerald",
              point.certifiedParetoOptimal ? "fill-emerald" : "fill-card",
            )}
            strokeWidth={1.5}
          />
        ))}
      </svg>
      <p className="text-[11px] leading-5 text-muted-foreground">
        {OPTION_HEDGE.frontierLegend} {OPTION_HEDGE.frontierAxes}
      </p>
      <ul className="mt-1 space-y-1 text-xs leading-6">
        {points.map((point, index) => {
          const marginal = marginalCostPerPercent(points, index);
          return (
            <li
              key={`${point.samplePercent}-${point.isMaximumProtectionSample}`}
              data-testid="hedge-frontier-point"
            >
              <span className="font-medium text-foreground">{frontierSampleLabel(point)}: </span>
              {costText(point.result)}؛{" "}
              {point.result.outcomes
                .map((outcome) => `${baselineText(outcome.baseline)}: ${outcomeText(outcome)}`)
                .join("؛ ")}
              ؛ {coverageText(point.result)}
              {marginal != null &&
                `؛ ${fillWording(OPTION_HEDGE.marginalCost, formatToman(marginal))}`}
              <span className="block text-[11px] text-muted-foreground">
                {frontierCertificationText(point)}
              </span>
            </li>
          );
        })}
      </ul>
      {expiry.undeterminedSamples > 0 && (
        <p className="text-[11px] text-muted-foreground">
          {fillWording(
            OPTION_HEDGE.undeterminedSamples,
            formatOptionCount(expiry.undeterminedSamples),
          )}
        </p>
      )}
    </div>
  );
}

function ContractTable({ rows }: { rows: OptionHedgeContractRow[] }) {
  const compact = useAnswerDensity() === "compact";
  const picture = useIsAnswerPicture();
  const [showAll, setShowAll] = useState(false);
  if (rows.length === 0) return null;
  const visible = showAll || picture ? rows : rows.slice(0, OPTION_HEDGE_VISIBLE_CONTRACTS);
  const executable = rows.filter((row) => row.status === "executable").length;

  return (
    <div className="mt-4" data-testid="hedge-contracts">
      <h4 className="text-xs font-medium text-foreground">
        {OPTION_HEDGE.contractsTitle}{" "}
        <span className="font-normal text-muted-foreground">
          {fillWording(
            OPTION_HEDGE.contractsCounts,
            formatOptionCount(rows.length),
            formatOptionCount(executable),
          )}
        </span>
      </h4>
      {compact ? (
        <ul className="mt-2 space-y-2">
          {visible.map((row) => (
            <li
              key={row.contractSymbol}
              className="rounded-xl border border-border p-3 text-xs leading-6"
              data-contract={row.contractSymbol}
            >
              <dl className="grid grid-cols-2 gap-x-3">
                <dt className="col-span-2 font-medium text-foreground">
                  <bdi>{row.contractSymbol}</bdi>{" "}
                  <span className="text-muted-foreground">
                    ({OPTION_HEDGE_ROW_STATUS[row.status] ?? row.status})
                  </span>
                </dt>
                <Fact label={OPTION_HEDGE_COLUMNS.expiry}>{formatOptionDate(row.expiry)}</Fact>
                <Fact label={OPTION_HEDGE_COLUMNS.strike}>{formatRial(row.strikeRial)}</Fact>
                <Fact label={OPTION_HEDGE_COLUMNS.ask}>
                  {row.bestAskRial != null ? formatRial(row.bestAskRial) : "—"}
                </Fact>
                <Fact label={OPTION_HEDGE_COLUMNS.depth}>{formatOptionCount(row.askDepth)}</Fact>
                <Fact label={OPTION_HEDGE_COLUMNS.effective}>
                  {row.effectiveSalePriceRial != null
                    ? formatRial(row.effectiveSalePriceRial)
                    : "—"}
                </Fact>
                <Fact label={OPTION_HEDGE_COLUMNS.openInterest}>
                  {formatOptionCount(row.openInterest)}
                </Fact>
              </dl>
            </li>
          ))}
        </ul>
      ) : (
        <div className="mt-2 overflow-x-auto">
          <table className="w-full text-xs leading-6">
            <thead className="text-muted-foreground">
              <tr>
                {Object.values(OPTION_HEDGE_COLUMNS).map((label) => (
                  <th key={label} className="px-2 py-1 text-start font-medium">
                    {label}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {visible.map((row) => (
                <tr
                  key={row.contractSymbol}
                  className="border-t border-border"
                  data-contract={row.contractSymbol}
                >
                  <td className="px-2 py-1">
                    <bdi className="font-medium">{row.contractSymbol}</bdi>
                  </td>
                  <td className="px-2 py-1">{formatOptionDate(row.expiry)}</td>
                  <td className="px-2 py-1">{formatRial(row.strikeRial)}</td>
                  <td className="px-2 py-1">{formatOptionCount(row.contractSize)}</td>
                  <td className="px-2 py-1">{OPTION_HEDGE_ROW_STATUS[row.status] ?? row.status}</td>
                  <td className="px-2 py-1">
                    {row.bestAskRial != null ? formatRial(row.bestAskRial) : "—"}
                  </td>
                  <td className="px-2 py-1">{formatOptionCount(row.askDepth)}</td>
                  <td className="px-2 py-1">
                    {row.effectiveSalePriceRial != null
                      ? formatRial(row.effectiveSalePriceRial)
                      : "—"}
                  </td>
                  <td className="px-2 py-1">{formatOptionCount(row.openInterest)}</td>
                  <td className="px-2 py-1">{formatOptionPercent(row.impliedVolatility)}</td>
                  <td className="px-2 py-1">{formatOptionRatio(row.impliedToHistorical90)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {visible.length < rows.length && (
        <button
          type="button"
          className="mt-2 text-xs font-medium text-emerald underline-offset-4 hover:underline"
          onClick={() => setShowAll(true)}
        >
          {OPTION_HEDGE.showMore}
        </button>
      )}
    </div>
  );
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{children}</dd>
    </>
  );
}
