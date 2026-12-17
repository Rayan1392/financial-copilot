import { useState, type ReactNode } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { HedgeUnitContext, useUnitText } from "@/components/app/hedge-unit";
import { OptionHedgeOptionsChart } from "@/components/app/option-hedge-options-chart";
import { OptionHedgePayoffChart } from "@/components/app/option-hedge-payoff-chart";
import { fillWording } from "@/lib/chat/option-analytics";
import { formatOptionDate } from "@/lib/chat/option-comparison";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT,
  HEDGE_PROFILE,
  HEDGE_VERDICT,
  costLevelWord,
  costLineText,
  displayReasonText,
  fairLineText,
  targetLines,
  formatCount,
  formatPercentShort,
  formatRialPrice,
  formatTomanShort,
  initialExpiry,
  lossOrGainCell,
  maxLossRial,
  maxLossText,
  planLinePrice,
  planLines,
  planReasons,
  profileNames,
  reductionCell,
  samePlan,
  shorterExpiries,
  shortfallTag,
  shortfallText,
  switchablePlans,
  type OptionHedgeExpiryInsight,
  type OptionHedgeInsight,
  type OptionHedgePlanView,
  type OptionHedgeProfileView,
  type OptionHedgeShortfallView,
} from "@/lib/chat/option-hedge-insight";
import { cn } from "@/lib/utils";

/*
 * Change «investor-centric-hedge-answer» D8: the investor's answer, above the calculation details. Order: verdict with
 * its reasons, the plan in one line, four facts (floor, cost if unchanged with its annual rate, cash, covered shares),
 * the drop table, the payoff chart, the entry-price answers, the expiries with their verdicts and, only when the server
 * sends meaningful points, the cost against loss-reduction chart. The figures, verdicts and reasons are the server's.
 */
export function OptionHedgeInsightAnswer({
  analysis,
  insight,
}: {
  analysis: OptionHedgeAnalysis;
  insight: OptionHedgeInsight;
}) {
  const picture = useIsAnswerPicture();
  const first = initialExpiry(insight);
  const [expiryKey, setExpiryKey] = useState(first?.expiry ?? null);
  const [planIndex, setPlanIndex] = useState(0);
  const [chosenPoint, setChosenPoint] = useState<number | null>(null);
  const expiry = insight.expiries.find((item) => item.expiry === expiryKey) ?? first;
  if (!expiry) return null;

  const plans = switchablePlans(expiry);
  const plan = plans[Math.min(planIndex, plans.length - 1)]?.plan ?? null;
  // Change «hedge-answer-clarity» D2: the selected plan owns the verdict and the reasons, not the expiry's main plan.
  const verdict = expiry.mainPlan && plan ? plan.verdict : "not_effective";
  const reasons = expiry.mainPlan && plan ? planReasons(plan, insight.policy) : expiry.shortfalls;
  const reasonLine = displayReasonText(insight, expiry.expiry);
  const targets = targetLines(insight, expiry);
  const shorter = shorterExpiries(insight, expiry.expiry);
  // Change «hedge-profiles-and-explainability» (OQ-620): shown beside the default expiry only.
  const longer = expiry.expiry === insight.displayExpiry ? (insight.longerExpiry ?? null) : null;
  const pickExpiry = (key: string) => {
    setExpiryKey(key);
    setPlanIndex(0);
    setChosenPoint(null);
  };

  return (
    <HedgeUnitContext.Provider value={analysis.underlyingClass}>
      <div className="mt-3 space-y-3" data-testid="hedge-insight">
        <VerdictBanner
          analysis={analysis}
          insight={insight}
          expiry={expiry}
          verdict={verdict}
          reasons={reasons}
          plan={expiry.mainPlan ? plan : null}
        />

        {targets.length > 0 && (
          <div
            className="space-y-1 rounded-lg border border-border bg-muted/30 px-2.5 py-2 text-xs leading-6"
            data-testid="hedge-targets"
          >
            {targets.map((line, index) => (
              <p
                key={index}
                className={index === 0 ? "font-medium text-foreground" : "text-foreground"}
              >
                {line}
              </p>
            ))}
          </div>
        )}

        {(reasonLine || longer) && (
          <div className="space-y-1.5 text-xs leading-6" data-testid="hedge-expiry-reason">
            {reasonLine && <p className="text-foreground">{reasonLine}</p>}
            {shorter.map((item) => (
              <div
                key={item.expiry}
                className="flex flex-wrap items-center gap-2 rounded-lg bg-muted/40 px-2 py-1"
                data-testid="hedge-shorter-expiry"
              >
                <span>
                  <span className="font-medium">{HEDGE_INSIGHT.shorterTitle} </span>
                  {fillWording(
                    HEDGE_INSIGHT.shorterLine,
                    formatOptionDate(item.expiry),
                    formatCount(item.daysToExpiry),
                    HEDGE_VERDICT[item.verdict] ?? item.verdict,
                    formatTomanShort(item.mainPlan!.cashRial),
                    maxLossText(item.mainPlan!),
                  )}
                  {item.target?.status === "met" && HEDGE_INSIGHT.shorterMeetsTarget}
                </span>
                {!picture && (
                  <button
                    type="button"
                    onClick={() => pickExpiry(item.expiry)}
                    className="min-h-8 rounded-full border border-border px-2.5 text-[11px] hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    {HEDGE_INSIGHT.shorterShow}
                  </button>
                )}
              </div>
            ))}
            {longer && (
              <div
                className="flex flex-wrap items-center gap-2 rounded-lg bg-muted/40 px-2 py-1"
                data-testid="hedge-longer-expiry"
              >
                <span>
                  {fillWording(
                    HEDGE_INSIGHT.longerExpiry,
                    formatOptionDate(longer.expiry),
                    formatCount(longer.daysToExpiry),
                    formatCount(longer.daysToExpiry - expiry.daysToExpiry),
                    formatTomanShort(longer.costIfUnchangedRial),
                    formatPercentShort(longer.costIfUnchangedRatio),
                    formatTomanShort(longer.cashRial),
                  )}
                </span>
                {!picture && insight.expiries.some((item) => item.expiry === longer.expiry) && (
                  <button
                    type="button"
                    onClick={() => pickExpiry(longer.expiry)}
                    className="min-h-8 rounded-full border border-border px-2.5 text-[11px] hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    {HEDGE_INSIGHT.shorterShow}
                  </button>
                )}
              </div>
            )}
          </div>
        )}

        {plan && (
          <section
            className="rounded-xl border border-border p-3"
            data-testid="hedge-plan"
            data-kind={plan.kind}
          >
            {plans.length > 1 && !picture && (
              <div
                className="mb-2 flex flex-wrap gap-1.5"
                role="group"
                data-testid="hedge-plan-switch"
              >
                {plans.map((item, index) => (
                  <Chip
                    key={index}
                    pressed={plan === item.plan}
                    onClick={() => setPlanIndex(index)}
                  >
                    {item.label}
                  </Chip>
                ))}
              </div>
            )}
            {!expiry.mainPlan && (
              <p className="mb-1 text-xs font-medium text-foreground">
                {HEDGE_INSIGHT.strongestTitle}
              </p>
            )}
            <PlanLine plan={plan} />
            <Facts plan={plan} />
            {plan.cashBreakdown && !picture && <CashBreakdown plan={plan} />}
            {plan.warnings.includes("wide_spread") && (
              <p
                className="mt-2 text-[11px] leading-5 text-muted-foreground"
                data-testid="hedge-wide-spread"
              >
                {HEDGE_INSIGHT.wideSpread}
              </p>
            )}
            {plan.scenarios && plan.scenarios.length > 0 && (
              <Drops plan={plan} expiry={expiry.expiry} todayPriceRial={analysis.underlyingPrice} />
            )}
            {plan.payoff && plan.payoff.length > 1 && (
              <OptionHedgePayoffChart
                points={plan.payoff}
                todayPriceRial={analysis.underlyingPrice}
                entryPriceRial={analysis.holding.entryPriceRial}
                floorRial={plan.floorPerShareRial}
              />
            )}
          </section>
        )}

        {expiry.mainPlan && expiry.profiles && expiry.profiles.length > 0 && (
          <Profiles
            profiles={expiry.profiles}
            shown={plan}
            stressDrop={insight.policy.stressDrop}
            balancedShare={insight.policy.balancedProtectionShare ?? 0.9}
            todayPriceRial={analysis.underlyingPrice}
          />
        )}

        {expiry.mainPlan && expiry.entry && analysis.holding.entryPriceRial != null && (
          <EntryAnswers expiry={expiry} entryPriceRial={analysis.holding.entryPriceRial} />
        )}

        {insight.expiries.length > 1 && (
          <section data-testid="hedge-expiry-list">
            <h4 className="text-xs font-medium text-foreground">{HEDGE_INSIGHT.expiriesTitle}</h4>
            <div className="mt-1.5 flex flex-wrap gap-1.5">
              {insight.expiries
                .filter((item) => item.verdict !== "none")
                .map((item) => (
                  <Chip
                    key={item.expiry}
                    pressed={item.expiry === expiry.expiry}
                    onClick={picture ? undefined : () => pickExpiry(item.expiry)}
                    verdict={item.verdict}
                  >
                    {fillWording(
                      HEDGE_INSIGHT.expiryChip,
                      formatOptionDate(item.expiry),
                      HEDGE_VERDICT[item.verdict] ?? item.verdict,
                    )}
                    {item.verdict !== "effective" &&
                      item.shortfalls[0] &&
                      ` (${shortfallTag(item.shortfalls[0])})`}
                  </Chip>
                ))}
            </div>
          </section>
        )}

        {expiry.paretoPoints.length > 0 && (
          <section data-testid="hedge-options-section">
            <h4 className="text-xs font-medium text-foreground">{HEDGE_INSIGHT.optionsTitle}</h4>
            <OptionHedgeOptionsChart
              points={expiry.paretoPoints}
              shown={plan}
              stressDrop={insight.policy.stressDrop}
              chosen={chosenPoint}
              onChoose={setChosenPoint}
            />
            {chosenPoint !== null && expiry.paretoPoints[chosenPoint] && (
              <div
                className="mt-2 rounded-xl border border-border p-3"
                data-testid="hedge-options-chosen"
              >
                <PlanLine plan={expiry.paretoPoints[chosenPoint]} />
                <Facts plan={expiry.paretoPoints[chosenPoint]} />
              </div>
            )}
          </section>
        )}
      </div>
    </HedgeUnitContext.Provider>
  );
}

function VerdictBanner({
  analysis,
  insight,
  expiry,
  verdict,
  reasons,
  plan,
}: {
  analysis: OptionHedgeAnalysis;
  insight: OptionHedgeInsight;
  expiry: OptionHedgeExpiryInsight;
  verdict: string;
  reasons: OptionHedgeShortfallView[];
  plan: OptionHedgePlanView | null;
}) {
  const unit = useUnitText();
  const date = formatOptionDate(expiry.expiry);
  const days = formatCount(expiry.daysToExpiry);
  // Change «hedge-cost-and-wording» D1: protection verdict + its own cost line; saved answers keep the combined verdict.
  const costLine = plan ? costLineText(plan, insight.policy) : null;
  const fairLine = plan && costLine ? fairLineText(plan) : null;
  const saved = costLine === null;
  const shownReasons = saved ? reasons : reasons.filter((reason) => reason.code !== "expensive");
  const text =
    verdict === "effective"
      ? fillWording(
          saved ? HEDGE_INSIGHT.verdictEffectiveSaved : HEDGE_INSIGHT.verdictEffective,
          date,
          days,
        )
      : verdict === "limited"
        ? fillWording(
            saved ? HEDGE_INSIGHT.verdictLimitedSaved : HEDGE_INSIGHT.verdictLimited,
            date,
            days,
          )
        : insight.verdict === "not_effective" || insight.verdict === "none"
          ? fillWording(HEDGE_INSIGHT.verdictNone, analysis.underlyingSymbol)
          : fillWording(HEDGE_INSIGHT.verdictNotEffectiveHere, date, days);
  return (
    <div
      className={cn(
        "rounded-xl border p-3 text-sm leading-7",
        verdict === "effective"
          ? "border-emerald/50 bg-emerald-soft"
          : verdict === "limited"
            ? "border-gold/60 bg-gold/10"
            : "border-border bg-muted/40",
      )}
      data-testid="hedge-verdict"
      data-verdict={verdict}
    >
      <p className="font-semibold text-foreground">
        <span aria-hidden="true" className="me-1.5">
          {verdict === "effective" ? "✓" : verdict === "limited" ? "◐" : "✕"}
        </span>
        {text}
      </p>
      {costLine && (
        <p
          className="text-xs leading-6 text-foreground"
          data-testid="hedge-cost-level"
          data-cost-level={plan?.costLevel ?? undefined}
        >
          {costLine}
          {fairLine && (
            <span className="block text-muted-foreground" data-testid="hedge-fair-price">
              {fairLine}
            </span>
          )}
        </p>
      )}
      {verdict !== "effective" && shownReasons.length > 0 && (
        <ul
          className="mt-1 list-inside list-disc text-xs leading-6 text-foreground"
          data-testid="hedge-reasons"
        >
          {shownReasons.slice(0, 3).map((shortfall) => (
            <li key={shortfall.code}>{unit(shortfallText(shortfall, insight.policy))}</li>
          ))}
        </ul>
      )}
    </div>
  );
}

function PlanLine({ plan }: { plan: OptionHedgePlanView }) {
  return (
    <p className="text-sm leading-7 text-foreground" data-testid="hedge-plan-line">
      <span className="font-medium">{HEDGE_INSIGHT.plan}: </span>
      {planLines(plan).map((line, index) => (
        <span key={line.contractSymbol + line.strikeRial}>
          {index > 0 && " + "}
          <bdi className="font-medium">
            {fillWording(HEDGE_INSIGHT.leg, formatCount(line.contracts), line.contractSymbol)}
          </bdi>{" "}
          <span className="text-xs text-muted-foreground">
            (
            {fillWording(
              HEDGE_INSIGHT.legDetail,
              formatRialPrice(line.strikeRial),
              planLinePrice(line),
            )}
            )
          </span>
        </span>
      ))}
    </p>
  );
}

/*
 * Change «hedge-answer-clarity» D4: cash today, the maximum loss at expiry and the loss if unchanged are three separate
 * facts, then the floor and the covered count («تعداد، نه حذف زیان»).
 */
function Facts({ plan }: { plan: OptionHedgePlanView }) {
  const unit = useUnitText();
  const loss = maxLossRial(plan);
  return (
    <dl className="mt-2 grid grid-cols-2 gap-2 @lg:grid-cols-5" data-testid="hedge-facts">
      <Fact
        label={HEDGE_INSIGHT.cash}
        value={formatTomanShort(plan.cashRial)}
        note={HEDGE_INSIGHT.cashNote}
        testId="hedge-fact-cash"
      />
      <Fact
        label={HEDGE_INSIGHT.maxLoss}
        value={maxLossText(plan)}
        note={
          plan.coverage < 1 && loss !== null && loss > 0
            ? unit(HEDGE_INSIGHT.maxLossPartialNote)
            : HEDGE_INSIGHT.maxLossNote
        }
        testId="hedge-fact-max-loss"
      />
      <Fact
        label={HEDGE_INSIGHT.costIfUnchanged}
        value={formatTomanShort(plan.costIfUnchangedRial)}
        note={fillWording(
          HEDGE_INSIGHT.costNote,
          formatPercentShort(plan.costIfUnchangedRatio),
          formatPercentShort(plan.annualCostRatio),
        )}
        testId="hedge-fact-loss-unchanged"
      />
      <Fact
        label={HEDGE_INSIGHT.floor}
        value={formatRialPrice(plan.floorPerShareRial)}
        note={fillWording(HEDGE_INSIGHT.floorNote, formatPercentShort(1 - plan.floorRatio))}
      />
      <Fact
        label={unit(HEDGE_INSIGHT.coverage)}
        value={formatPercentShort(plan.coverage)}
        note={unit(fillWording(HEDGE_INSIGHT.coverageNote, formatCount(plan.coveredShares)))}
        testId="hedge-fact-coverage"
      />
    </dl>
  );
}

/** D4: why cash today differs from the loss if unchanged, with the engine's own fees (toman). */
function CashBreakdown({ plan }: { plan: OptionHedgePlanView }) {
  const b = plan.cashBreakdown!;
  const cash = b.premiumRial + b.tradeFeeRial;
  const net = b.exerciseValueRial - b.exerciseCostsRial;
  const rows: [string, string][] = [
    [HEDGE_INSIGHT.breakdownPremium, formatTomanShort(b.premiumRial)],
    [HEDGE_INSIGHT.breakdownTradeFee, formatTomanShort(b.tradeFeeRial)],
    [HEDGE_INSIGHT.breakdownCash, formatTomanShort(cash)],
    [HEDGE_INSIGHT.breakdownExerciseValue, formatTomanShort(b.exerciseValueRial)],
    [HEDGE_INSIGHT.breakdownExerciseCosts, `−${formatTomanShort(b.exerciseCostsRial)}`],
    [HEDGE_INSIGHT.breakdownNet, formatTomanShort(net)],
    [HEDGE_INSIGHT.breakdownLoss, formatTomanShort(cash - net)],
  ];
  if (plan.timeValueRial != null) {
    rows.push([HEDGE_INSIGHT.breakdownTimeValue, formatTomanShort(plan.timeValueRial)]);
  }
  return (
    <details
      className="mt-2 rounded-lg bg-muted/40 p-2 text-xs leading-6"
      data-testid="hedge-breakdown"
    >
      <summary className="cursor-pointer font-medium text-foreground">
        {HEDGE_INSIGHT.breakdownTitle}
      </summary>
      <dl className="mt-1 space-y-0.5">
        {rows.map(([label, value]) => (
          <div key={label} className="flex justify-between gap-3">
            <dt className="text-muted-foreground">{label}</dt>
            <dd className="font-medium tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
      <p className="mt-1 text-[11px] leading-5 text-muted-foreground">
        {HEDGE_INSIGHT.breakdownNote}
      </p>
    </details>
  );
}

function Fact({
  label,
  value,
  note,
  testId,
}: {
  label: string;
  value: string;
  note: string;
  testId?: string;
}) {
  return (
    <div className="rounded-lg bg-muted/40 p-2" data-testid={testId}>
      <dt className="text-[11px] leading-5 text-muted-foreground">{label}</dt>
      <dd className="text-sm font-semibold tabular-nums text-foreground">{value}</dd>
      <dd className="text-[11px] leading-5 text-muted-foreground">{note}</dd>
    </div>
  );
}

function Drops({
  plan,
  expiry,
  todayPriceRial,
}: {
  plan: OptionHedgePlanView;
  expiry: string;
  todayPriceRial: number;
}) {
  const unit = useUnitText();
  const scenarios = plan.scenarios ?? [];
  return (
    <div className="mt-3" data-testid="hedge-drops">
      <h5 className="text-xs font-medium text-foreground">{HEDGE_INSIGHT.dropsTitle}</h5>
      <div className="mt-1 overflow-x-auto">
        <table className="w-full text-xs leading-6">
          <thead className="text-muted-foreground">
            <tr>
              <th className="px-1.5 text-start font-medium">{HEDGE_INSIGHT.dropColumn}</th>
              <th className="px-1.5 text-start font-medium">{HEDGE_INSIGHT.unhedgedColumn}</th>
              <th className="px-1.5 text-start font-medium">{HEDGE_INSIGHT.hedgedColumn}</th>
              <th className="px-1.5 text-start font-medium">{HEDGE_INSIGHT.reductionColumn}</th>
            </tr>
          </thead>
          <tbody>
            {scenarios.map((row) => (
              <tr key={row.drop} className="border-t border-border" data-drop={row.drop}>
                <td className="px-1.5 tabular-nums">{formatPercentShort(row.drop)}</td>
                <td className="px-1.5 whitespace-nowrap tabular-nums">
                  {lossOrGainCell(row.unhedgedProfitLossRial)}
                </td>
                <td className="px-1.5 whitespace-nowrap tabular-nums">
                  {lossOrGainCell(row.hedgedProfitLossRial)}
                </td>
                <td
                  className={cn(
                    "px-1.5 font-medium tabular-nums",
                    row.reduction < 0 && "text-destructive",
                  )}
                  data-reduction={row.reduction}
                >
                  {reductionCell(row.reduction)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {/* Change «hedge-cost-and-wording» D3–D4: a locked price says the upside is given up; else the breakeven drop. */}
      {plan.priceLocked && plan.upsideBreakevenRial != null && plan.upsideBreakevenRise != null ? (
        <p
          className="mt-1 text-xs leading-6 font-medium text-foreground"
          data-testid="hedge-price-locked"
        >
          {/* Change «hedge-profiles-and-explainability» (AC-4): the exercise floor and the uncapped upside. */}
          {plan.exerciseFloorRial != null && todayPriceRial > 0
            ? unit(
                fillWording(
                  HEDGE_INSIGHT.exerciseFloorLocked,
                  formatRialPrice(plan.exerciseFloorRial),
                  signedPercent(plan.exerciseFloorRial / todayPriceRial - 1),
                  formatOptionDate(expiry),
                  maxLossText(plan),
                  formatRialPrice(plan.upsideBreakevenRial),
                  signedPercent(plan.upsideBreakevenRise),
                ),
              )
            : fillWording(
                HEDGE_INSIGHT.priceLocked,
                maxLossText(plan),
                formatRialPrice(plan.upsideBreakevenRial),
                signedPercent(plan.upsideBreakevenRise),
                formatOptionDate(expiry),
              )}
        </p>
      ) : (
        <p
          className="mt-1 text-[11px] leading-5 text-muted-foreground"
          data-testid="hedge-breakeven"
        >
          {plan.breakevenDrop != null
            ? fillWording(HEDGE_INSIGHT.breakeven, formatPercentShort(plan.breakevenDrop))
            : HEDGE_INSIGHT.noBreakeven}
        </p>
      )}
      {!plan.priceLocked &&
        plan.upsideBreakevenRial != null &&
        plan.upsideBreakevenRise != null && (
          <p
            className="text-[11px] leading-5 text-muted-foreground"
            data-testid="hedge-upside-breakeven"
          >
            {fillWording(
              HEDGE_INSIGHT.upsideBreakeven,
              formatRialPrice(plan.upsideBreakevenRial),
              signedPercent(plan.upsideBreakevenRise),
            )}
          </p>
        )}
      {plan.costLevel && (
        <p className="text-[11px] leading-5 text-muted-foreground">{HEDGE_INSIGHT.annualNote}</p>
      )}
    </div>
  );
}

function EntryAnswers({
  expiry,
  entryPriceRial,
}: {
  expiry: OptionHedgeExpiryInsight;
  entryPriceRial: number;
}) {
  const unit = useUnitText();
  const entry = expiry.entry!;
  const capital = entry.capital;
  const capitalText =
    capital.possible === true
      ? capital.byMainPlan
        ? HEDGE_INSIGHT.capitalByMainPlan
        : capital.plan
          ? fillWording(
              HEDGE_INSIGHT.capitalByOtherPlan,
              formatTomanShort(capital.plan.costIfUnchangedRial),
            )
          : HEDGE_INSIGHT.capitalPossible
      : capital.possible === false
        ? capital.minimumLossRial != null
          ? fillWording(HEDGE_INSIGHT.capitalNotPossible, formatTomanShort(capital.minimumLossRial))
          : HEDGE_INSIGHT.capitalNotPossibleNoFigure
        : HEDGE_INSIGHT.capitalNotDetermined;
  const profit = entry.profit;
  return (
    <section
      className="rounded-xl border border-border p-3 text-xs leading-6"
      data-testid="hedge-entry"
    >
      <h4 className="font-medium text-foreground">
        {fillWording(HEDGE_INSIGHT.entryTitle, formatRialPrice(entryPriceRial))}
      </h4>
      <p data-testid="hedge-entry-capital">
        <span className="text-muted-foreground">{HEDGE_INSIGHT.capitalTitle}: </span>
        {capitalText}
      </p>
      <p data-testid="hedge-entry-profit">
        {profit ? (
          <>
            <span className="text-muted-foreground">
              {fillWording(HEDGE_INSIGHT.profitTitle, formatTomanShort(profit.profitRial))}:{" "}
            </span>
            {profit.keptByMainPlan != null
              ? fillWording(HEDGE_INSIGHT.profitKept, formatPercentShort(profit.keptByMainPlan))
              : expiry.mainPlan && expiry.mainPlan.coverage < 1
                ? unit(HEDGE_INSIGHT.profitPartial)
                : null}{" "}
            {profit.fullPossible === true
              ? profit.plan
                ? fillWording(
                    HEDGE_INSIGHT.profitFull,
                    formatTomanShort(profit.plan.costIfUnchangedRial),
                  )
                : HEDGE_INSIGHT.profitFullNoFigure
              : profit.fullPossible === false
                ? HEDGE_INSIGHT.profitFullNotPossible
                : HEDGE_INSIGHT.profitFullNotDetermined}
          </>
        ) : (
          HEDGE_INSIGHT.noProfit
        )}
      </p>
    </section>
  );
}

/**
 * Change «hedge-profiles-and-explainability» (OQ-618): the expiry's profile plans side by side, one column per distinct
 * plan (merged names), the criteria as rows. A single plan standing for all three is one sentence, not a table.
 */
function Profiles({
  profiles,
  shown,
  stressDrop,
  balancedShare,
  todayPriceRial,
}: {
  profiles: OptionHedgeProfileView[];
  shown: OptionHedgePlanView | null;
  stressDrop: number;
  balancedShare: number;
  todayPriceRial: number;
}) {
  const unit = useUnitText();
  if (profiles.length === 1) {
    return (
      <p className="text-xs leading-6 text-muted-foreground" data-testid="hedge-profiles-same">
        {fillWording(
          HEDGE_INSIGHT.profilesSame,
          profiles[0].profiles.map((code) => `«${HEDGE_PROFILE[code] ?? code}»`).join("، "),
        )}
      </p>
    );
  }

  const drops = profiles[0].plan.scenarios?.map((row) => row.drop) ?? [];
  const rows: [string, (plan: OptionHedgePlanView) => string][] = [
    [
      HEDGE_INSIGHT.profileLegs,
      (plan) =>
        planLines(plan)
          .map((line) =>
            fillWording(HEDGE_INSIGHT.leg, formatCount(line.contracts), line.contractSymbol),
          )
          .join(" + "),
    ],
    [HEDGE_INSIGHT.cash, (plan) => formatTomanShort(plan.cashRial)],
    [
      HEDGE_INSIGHT.costIfUnchanged,
      (plan) =>
        `${formatTomanShort(plan.costIfUnchangedRial)} (${formatPercentShort(plan.costIfUnchangedRatio)})`,
    ],
    [HEDGE_INSIGHT.maxLoss, (plan) => maxLossText(plan)],
    [
      HEDGE_INSIGHT.floor,
      (plan) =>
        `${formatRialPrice(plan.floorPerShareRial)} (${signedPercent(plan.floorRatio - 1)})`,
    ],
    [
      HEDGE_INSIGHT.profileUpside,
      (plan) =>
        plan.upsideBreakevenRial != null && todayPriceRial > 0
          ? `${formatRialPrice(plan.upsideBreakevenRial)} (${signedPercent(plan.upsideBreakevenRial / todayPriceRial - 1)})`
          : "—",
    ],
    ...drops.map(
      (drop) =>
        [
          fillWording(HEDGE_INSIGHT.profileDrop, formatPercentShort(drop)),
          (plan: OptionHedgePlanView) => {
            const row = plan.scenarios?.find((item) => Math.abs(item.drop - drop) < 1e-9);
            return row ? lossOrGainCell(row.hedgedProfitLossRial) : "—";
          },
        ] as [string, (plan: OptionHedgePlanView) => string],
    ),
    [HEDGE_INSIGHT.profileProtection, (plan) => HEDGE_VERDICT[plan.verdict] ?? plan.verdict],
    [HEDGE_INSIGHT.profileCost, (plan) => costLevelWord(plan) ?? "—"],
  ];

  return (
    <section className="rounded-xl border border-border p-3" data-testid="hedge-profiles">
      <h4 className="text-xs font-medium text-foreground">{HEDGE_INSIGHT.profilesTitle}</h4>
      {/* Narrow cards: one block per profile, criteria as label–value pairs. */}
      <div className="mt-2 space-y-2 @lg:hidden" data-testid="hedge-profiles-stacked">
        {profiles.map((profile, index) => (
          <div key={index} className="rounded-lg bg-muted/40 p-2">
            <p className="text-xs font-medium text-foreground">
              {profileNames(profile)}
              {shown && samePlan(profile.plan, shown) && (
                <span className="ms-1 font-normal text-emerald">{HEDGE_INSIGHT.profileShown}</span>
              )}
            </p>
            <dl className="mt-1 grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-[11px] leading-5">
              {rows.map(([label, cell]) => (
                <div key={label} className="contents">
                  <dt className="text-muted-foreground">{unit(label)}</dt>
                  <dd className="tabular-nums">{cell(profile.plan)}</dd>
                </div>
              ))}
            </dl>
          </div>
        ))}
      </div>
      <div className="mt-2 hidden overflow-x-auto @lg:block">
        <table className="w-full min-w-[22rem] text-[11px] leading-5 tabular-nums">
          <thead>
            <tr className="text-muted-foreground">
              <th className="sticky right-0 bg-background py-1 pe-2 text-start font-normal">
                {HEDGE_INSIGHT.profileCriterion}
              </th>
              {profiles.map((profile, index) => (
                <th
                  key={index}
                  className="py-1 px-1.5 text-start font-medium text-foreground"
                  data-testid="hedge-profile-column"
                  data-profiles={profile.profiles.join(" ")}
                >
                  {profileNames(profile)}
                  {shown && samePlan(profile.plan, shown) && (
                    <span className="block font-normal text-emerald">
                      {HEDGE_INSIGHT.profileShown}
                    </span>
                  )}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map(([label, cell]) => (
              <tr key={label} className="border-t border-border/60">
                <th className="sticky right-0 bg-background py-1 pe-2 text-start font-normal text-muted-foreground">
                  {unit(label)}
                </th>
                {profiles.map((profile, index) => (
                  <td key={index} className="py-1 px-1.5 align-top">
                    {cell(profile.plan)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="mt-1.5 text-[11px] leading-5 text-muted-foreground">
        {fillWording(
          HEDGE_INSIGHT.profilesNote,
          formatPercentShort(stressDrop),
          formatPercentShort(balancedShare),
        )}
      </p>
    </section>
  );
}

function Chip({
  pressed,
  onClick,
  verdict,
  children,
}: {
  pressed: boolean;
  onClick?: () => void;
  verdict?: string;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onClick}
      disabled={!onClick}
      data-verdict={verdict}
      className={cn(
        "rounded-full border px-2.5 py-0.5 text-[11px] leading-5 disabled:cursor-default",
        pressed
          ? "border-emerald bg-emerald-soft text-foreground"
          : "border-border text-muted-foreground hover:text-foreground",
      )}
    >
      {children}
    </button>
  );
}

/** The thresholds in force, for the details section. */
export function HedgeThresholds({ insight }: { insight: OptionHedgeInsight }) {
  const unit = useUnitText();
  const p = insight.policy;
  return (
    <div className="text-xs leading-6" data-testid="hedge-thresholds">
      <p className="font-medium text-foreground">{HEDGE_INSIGHT.thresholdsTitle}</p>
      <ul className="list-inside list-disc text-muted-foreground">
        <li>
          {unit(
            fillWording(HEDGE_INSIGHT.thresholdCoverage, formatPercentShort(p.minimumCoverage)),
          )}
        </li>
        <li>
          {fillWording(HEDGE_INSIGHT.thresholdFloor, formatPercentShort(p.minimumFloorRatio))}
        </li>
        <li>{fillWording(HEDGE_INSIGHT.thresholdCost, formatPercentShort(p.maximumAnnualCost))}</li>
        <li>
          {fillWording(
            HEDGE_INSIGHT.thresholdStress,
            formatPercentShort(p.stressDrop),
            formatPercentShort(p.minimumStressReduction),
            formatPercentShort(p.limitedStressReduction),
          )}
        </li>
        <li>{fillWording(HEDGE_INSIGHT.thresholdSpread, formatPercentShort(p.wideSpread))}</li>
      </ul>
    </div>
  );
}

function signedPercent(fraction: number): string {
  return (fraction > 0 ? "+" : fraction < 0 ? "−" : "") + formatPercentShort(Math.abs(fraction));
}
