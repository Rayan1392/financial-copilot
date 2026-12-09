import { useContext, useEffect, useId, useRef, useState } from "react";
import { AlertTriangle, ChevronDown } from "lucide-react";
import {
  OptionAnswerMessageContext,
  OptionSelectionRecalculateContext,
} from "@/components/app/option-answer-refresh-context";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
  formatOptionPercent,
  formatOptionRatio,
} from "@/lib/chat/option-comparison";
import { formatRial, formatToman } from "@/lib/chat/option-hedge";
import {
  OPTION_SELECTION,
  OPTION_SELECTION_CRITERIA,
  OPTION_SELECTION_DEBOUNCE_MS,
  OPTION_SELECTION_FAILURE,
  OPTION_SELECTION_GROUPS,
  OPTION_SELECTION_ISSUES,
  OPTION_SELECTION_MOVE_CHIPS,
  OPTION_SELECTION_NOT_RUN,
  OPTION_SELECTION_OBJECTIVES,
  OPTION_SELECTION_RISK,
  OPTION_SELECTION_SETTLEMENT,
  OPTION_SELECTION_STOPS,
  allocationFromToman,
  changedSymbols,
  label,
  leaderObjectives,
  noSizingReason,
  profitLossText,
  selectionHeadline,
  selectionTitle,
  sigmaText,
  signedPercent,
  understoodParts,
  type OptionSelectionAfterExercise,
  type OptionSelectionAfterExercisePoint,
  type OptionSelectionAnalysis,
  type OptionSelectionChange,
  type OptionSelectionRecalculateInput,
  type OptionSelectionRecalculateResult,
  type OptionSelectionRow,
  selectionDataTime,
} from "@/lib/chat/option-selection";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import { cn } from "@/lib/utils";

/*
 * Feature 196 S2 (design §9.2, §9.3): the contract selection card. Order: the direct answer with what was understood and
 * the neutrality line; per expiry the three risk groups with their objective leaders and reasons; the fit line only
 * when the server gives one with its criteria; the budget analysis (sizing or hypothetical allocation rows); the
 * not-run parts and excluded contracts; then the full list, collapsed. Every change of the allocation or the scenario
 * reruns the whole engine on the stored snapshot (300 ms debounce, last response wins) and marks changed leaders.
 */
export function OptionSelectionCard({ data: initial }: { data: OptionSelectionAnalysis }) {
  const titleId = useId();
  const recalculate = useContext(OptionSelectionRecalculateContext);
  const messageId = useContext(OptionAnswerMessageContext);
  const [data, setData] = useState(initial);
  const [changes, setChanges] = useState<OptionSelectionChange[]>([]);
  const [allocationText, setAllocationText] = useState(
    initial.question.allocation != null ? String(Math.round(initial.question.allocation / 10)) : "",
  );
  const [move, setMove] = useState<number | null>(initial.question.expectedMove ?? null);
  const [pending, setPending] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const [showAll, setShowAll] = useState(false);
  const sequence = useRef(0);
  const firstRun = useRef(true);
  const interactive = Boolean(recalculate && messageId);

  useEffect(() => {
    if (firstRun.current) {
      firstRun.current = false;
      return;
    }
    if (!recalculate || !messageId) return;
    const allocationRial = allocationFromToman(allocationText);
    if (allocationText.trim() !== "" && allocationRial === null) {
      sequence.current++; // an older answer in flight no longer applies
      setPending(false);
      setFailure(OPTION_SELECTION_FAILURE.invalid_input);
      return;
    }
    const call = ++sequence.current;
    setPending(true);
    const timer = setTimeout(async () => {
      const result = await recalculate(messageId, { allocationRial, scenarioMove: move });
      if (call !== sequence.current) return; // last response wins
      setPending(false);
      if (result.ok) {
        setData(result.selection);
        setChanges(result.changes);
        setFailure(null);
      } else setFailure(OPTION_SELECTION_FAILURE[result.code] ?? OPTION_SELECTION_FAILURE.failed);
    }, OPTION_SELECTION_DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [allocationText, move, recalculate, messageId]);

  const rows = new Map(data.rows.map((row) => [row.symbol, row]));
  const changed = changedSymbols(changes);
  const fitRow = data.fit.symbol ? rows.get(data.fit.symbol) : undefined;

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-selection-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="space-y-1">
        <h3 id={titleId} className="text-base font-semibold">
          {selectionTitle(data)}
        </h3>
        <p className="text-xs text-muted-foreground">
          قیمت پایه {formatRial(data.spot)} (روز معاملاتی {formatOptionDate(data.valuationDate)}) ·
          زمان داده <span data-testid="option-selection-data-time">{selectionDataTime(data)}</span>
        </p>
        <p className="text-sm">{selectionHeadline(data)}</p>
        {!data.executable && (
          <p
            data-testid="option-selection-simulation"
            className="flex items-start gap-1 rounded-lg bg-amber-500/10 p-2 text-xs text-amber-700 dark:text-amber-300"
          >
            <AlertTriangle className="mt-0.5 size-3.5 shrink-0" aria-hidden />
            {OPTION_SELECTION.simulation}
          </p>
        )}
        <p className="text-xs text-muted-foreground">
          برداشت از پرسش: {understoodParts(data.question).join("؛ ")}.
        </p>
        <p className="text-xs font-medium">{OPTION_SELECTION.neutrality}</p>
      </header>

      {interactive && (
        <div
          className="mt-3 flex flex-wrap items-end gap-3 rounded-xl bg-muted/40 p-3"
          data-testid="option-selection-controls"
        >
          <label className="flex min-w-0 flex-col gap-1 text-xs">
            <span>{OPTION_SELECTION.allocationField}</span>
            <input
              inputMode="numeric"
              dir="ltr"
              value={allocationText}
              placeholder={OPTION_SELECTION.allocationQuestion}
              onChange={(event) => setAllocationText(event.target.value)}
              className="h-9 w-44 max-w-full rounded-md border border-border bg-background px-2 text-sm"
              data-testid="option-selection-allocation"
            />
          </label>
          <div className="flex min-w-0 flex-col gap-1 text-xs">
            <span>{OPTION_SELECTION.scenario}</span>
            <div className="flex flex-wrap gap-1">
              {OPTION_SELECTION_MOVE_CHIPS.map((chip) => (
                <button
                  key={chip}
                  type="button"
                  aria-pressed={move === chip}
                  onClick={() => setMove(move === chip ? null : chip)}
                  className={cn(
                    "h-8 rounded-full border px-2.5 text-xs tabular-nums",
                    move === chip
                      ? "border-primary bg-primary text-primary-foreground"
                      : "border-border bg-background",
                  )}
                >
                  {chip === 0 ? "بدون تغییر" : signedPercent(chip, 0)}
                </button>
              ))}
            </div>
            <input
              type="range"
              min={-30}
              max={50}
              step={1}
              value={Math.round((move ?? 0) * 100)}
              aria-label={OPTION_SELECTION.scenario}
              onChange={(event) => setMove(Number(event.target.value) / 100)}
              className="w-56 max-w-full"
              data-testid="option-selection-slider"
            />
          </div>
          <p aria-live="polite" className="min-h-4 text-xs text-muted-foreground">
            {pending ? OPTION_SELECTION.recalculating : failure}
          </p>
        </div>
      )}

      {data.expiries.map((expiry) => (
        <section
          key={expiry.expiry}
          className={cn(
            "mt-4 space-y-2",
            expiry.asked && "rounded-xl border border-primary/40 bg-primary/5 p-3",
          )}
          aria-label={`سررسید ${formatOptionDate(expiry.expiry)}`}
          data-asked={expiry.asked ? "true" : undefined}
        >
          <h4 className="text-sm font-semibold">
            سررسید {formatOptionDate(expiry.expiry)}{" "}
            {expiry.asked && (
              <span
                className="rounded-full bg-primary/15 px-2 py-0.5 text-xs font-medium text-primary"
                data-testid="option-selection-asked-expiry"
              >
                {OPTION_SELECTION.askedExpiry}
              </span>
            )}{" "}
            <span className="text-xs font-normal text-muted-foreground">
              ({formatOptionCount(expiry.sessions)} جلسه، ریسک زمانی{" "}
              {label(OPTION_SELECTION_RISK, expiry.timeRisk)}
              {expiry.sigmaMove != null &&
                `؛ نوسان تاریخی ±۱σ: ±${formatOptionPercent(expiry.sigmaMove)} — ${OPTION_SELECTION.historicalReference}`}
              )
            </span>
          </h4>
          {expiry.statedMoveUnusual && expiry.statedMoveInSigmas != null && (
            <p
              className="rounded-md border border-amber-500/40 bg-amber-500/10 px-2 py-1 text-xs"
              data-testid="option-selection-unusual-move"
            >
              سناریوی شما حدود {formatOptionRatio(Math.abs(expiry.statedMoveInSigmas))}σ است:{" "}
              {OPTION_SELECTION.unusualMove} (محاسبه شده، ولی کم‌احتمال)
            </p>
          )}
          <div className="grid gap-2 @min-[44rem]:grid-cols-3">
            {expiry.groups.map((group) => (
              <div
                key={group.group}
                className="min-w-0 rounded-xl border border-border p-3"
                data-group={group.group}
              >
                <p className="text-xs font-semibold">
                  {label(OPTION_SELECTION_GROUPS, group.group)}{" "}
                  <span className="font-normal text-muted-foreground">
                    ({formatOptionCount(group.contracts)} قرارداد)
                  </span>
                </p>
                {group.leaders.length === 0 && (
                  <p className="mt-1 text-xs text-muted-foreground">
                    {OPTION_SELECTION.noExecutable}
                  </p>
                )}
                <ul className="mt-1 space-y-2">
                  {[...new Set(group.leaders.map((leader) => leader.symbol))].map((symbol) => {
                    const row = rows.get(symbol);
                    return (
                      <li
                        key={symbol}
                        className="min-w-0 text-xs"
                        data-testid="option-selection-leader"
                      >
                        <p className="font-medium">
                          {symbol}
                          {changed.has(symbol) && (
                            <span className="ms-1 rounded bg-primary/10 px-1 text-[10px] text-primary">
                              {OPTION_SELECTION.changed}
                            </span>
                          )}
                        </p>
                        <p className="text-muted-foreground">{leaderObjectives(group, symbol)}</p>
                        {row && <RowFacts row={row} />}
                      </li>
                    );
                  })}
                  {group.alternatives.map((symbol) => {
                    const row = rows.get(symbol);
                    return (
                      <li key={symbol} className="min-w-0 text-xs text-muted-foreground">
                        جایگزین: {symbol}
                        {row && <RowFacts row={row} />}
                      </li>
                    );
                  })}
                </ul>
              </div>
            ))}
          </div>
        </section>
      ))}

      {fitRow && (
        <section
          className="mt-4 rounded-xl border border-primary/40 p-3 text-xs"
          data-testid="option-selection-fit"
        >
          <p className="text-sm font-semibold">
            {OPTION_SELECTION.fit}: {fitRow.symbol}
            {data.fit.objective && ` (${label(OPTION_SELECTION_OBJECTIVES, data.fit.objective)})`}
            {changes.some((change) => change.objective === "fit") && (
              <span className="ms-1 rounded bg-primary/10 px-1 text-[10px] text-primary">
                {OPTION_SELECTION.changed}
              </span>
            )}
          </p>
          <RowFacts row={fitRow} />
          <p className="mt-1">
            {OPTION_SELECTION.criteria}:{" "}
            {data.fit.criteria.map((code) => label(OPTION_SELECTION_CRITERIA, code)).join("، ")}.
          </p>
          <p className="mt-1 font-medium">{OPTION_SELECTION.neutrality}</p>
        </section>
      )}

      <ScenarioGrid data={data} />

      <BudgetSection data={data} />

      {data.acquisition && (
        <section className="mt-4 space-y-1 text-xs">
          {!data.acquisition.executable && (
            <p className="text-amber-700 dark:text-amber-300">
              {OPTION_SELECTION.acquisitionUnverified}{" "}
              {data.acquisition.unverified
                .map((code) => label(OPTION_SELECTION_SETTLEMENT, code))
                .join("، ")}
            </p>
          )}
          <p className="text-muted-foreground">{OPTION_SELECTION.exercise}</p>
        </section>
      )}

      {data.question.notRun.length > 0 && (
        <section className="mt-4 text-xs">
          <p className="font-semibold">{OPTION_SELECTION.notRun}</p>
          <ul className="list-inside list-disc text-muted-foreground">
            {data.question.notRun.map((step) => (
              <li key={`${step.intent}:${step.reason}`}>
                {step.intent} — {label(OPTION_SELECTION_NOT_RUN, step.reason)}
              </li>
            ))}
          </ul>
        </section>
      )}

      {data.excluded.length + data.incomplete.length > 0 && (
        <p className="mt-3 text-xs text-muted-foreground">
          {OPTION_SELECTION.excluded}:{" "}
          {[...data.excluded, ...data.incomplete]
            .map(
              (count) =>
                `${label(OPTION_SELECTION_ISSUES, count.reason)} ${formatOptionCount(count.count)}`,
            )
            .join("، ")}
        </p>
      )}

      <div className="mt-4">
        <button
          type="button"
          aria-expanded={showAll}
          onClick={() => setShowAll(!showAll)}
          className="flex items-center gap-1 text-xs font-medium text-primary"
          data-testid="option-selection-all"
        >
          <ChevronDown
            className={cn("size-3.5 transition-transform", showAll && "rotate-180")}
            aria-hidden
          />
          {OPTION_SELECTION.allContracts} ({formatOptionCount(data.rows.length)})
        </button>
        {showAll && <FullTable rows={data.rows} />}
      </div>

      <footer className="mt-4 space-y-1 text-[11px] text-muted-foreground">
        <p>
          کارمزد معامله {formatOptionPercent(data.fees.tradeRate, 3)}، کارمزد اعمال{" "}
          {formatOptionPercent(data.fees.exerciseRate, 3)}.
        </p>
        <OptionGuideLink kind="selection" />
      </footer>
    </section>
  );
}

function RowFacts({ row }: { row: OptionSelectionRow }) {
  const parts = [
    `اعمال ${formatRial(row.strike)}`,
    row.ask != null ? `قیمت فروش ${formatRial(row.ask)}` : "قیمت فروش ناموجود",
    row.breakEven != null
      ? `سربه‌سر ${formatRial(row.breakEven)} (${signedPercent(row.breakEvenDistance)}، ${sigmaText(row.breakEvenSigma)})`
      : null,
    row.absoluteDelta != null
      ? `|Δ| ${formatOptionRatio(row.absoluteDelta)}${row.deltaSource === "historical" ? " (نوسان تاریخی)" : ""}`
      : null,
    `ریسک ${label(OPTION_SELECTION_RISK, row.risk.level)}`,
    row.effectiveCost != null ? `هزینهٔ مؤثر ${formatOptionPercent(row.effectiveCost, 2)}` : null,
    row.effectiveLeverage != null ? `اهرم مؤثر ${formatOptionRatio(row.effectiveLeverage)}` : null,
    row.costOfOneContract != null ? `یک قرارداد ${formatToman(row.costOfOneContract)}` : null,
    row.userScenario ? `در سناریوی شما ${profitLossText(row.userScenario)}` : null,
  ].filter(Boolean);
  return (
    <p className="break-words leading-5 text-foreground/90">
      {parts.join("، ")}
      {row.farOutOfTheMoney && (
        <span className="block text-amber-700 dark:text-amber-300">
          {OPTION_SELECTION.farOutOfTheMoney}
        </span>
      )}
      {!row.executable && <span className="block text-muted-foreground">اکنون قابل اجرا نیست</span>}
    </p>
  );
}

function valueChange(value: number): string {
  return value >= 0 ? `سود ${formatToman(value)}` : `زیان ${formatToman(-value)}`;
}

function AfterExercise({ after }: { after: OptionSelectionAfterExercise }) {
  const low = after.grid.reduce<OptionSelectionAfterExercisePoint | null>(
    (lowest, point) => (lowest == null || point.move < lowest.move ? point : lowest),
    null,
  );
  return (
    <p
      className="mt-1 rounded-md border border-border/60 bg-muted/40 px-2 py-1"
      data-testid="option-selection-after-exercise"
    >
      {OPTION_SELECTION.afterExercise}: {formatOptionCount(after.shares)} سهم با قیمت مؤثر{" "}
      {formatRial(after.effectivePrice)}؛ کل پول درگیر {formatToman(after.cashInvested)} که در
      بدترین حالت همه‌اش از دست می‌رود
      {after.userScenario &&
        `؛ در سناریوی شما (${formatRial(after.userScenario.price)}): ${valueChange(after.userScenario.valueChange)}`}
      {low && `؛ با ${signedPercent(low.move, 0)} تغییر قیمت: ${valueChange(low.valueChange)}`} (پیش
      از هزینه‌های فروش بعدی)
    </p>
  );
}

function BudgetSection({ data }: { data: OptionSelectionAnalysis }) {
  const sized = data.rows.filter((row) => row.shown && row.sizing && row.sizing.contracts > 0);
  if (
    data.question.allocation != null ||
    (data.question.goal === "acquire_underlying" && sized.length > 0)
  ) {
    return (
      <section className="mt-4 text-xs" data-testid="option-selection-sizing">
        <p className="font-semibold">تحلیل بودجه</p>
        {sized.length === 0 && <p className="text-muted-foreground">{noSizingReason(data)}</p>}
        <ul className="space-y-1">
          {sized.map((row) => {
            const sizing = row.sizing!;
            return (
              <li key={row.symbol} className="break-words">
                {row.symbol}: {formatOptionCount(sizing.contracts)} قرارداد،{" "}
                {formatToman(sizing.premiumCost)} ({OPTION_SELECTION.optionMaxLoss})
                {sizing.exerciseCash > 0 &&
                  `، ${OPTION_SELECTION.exerciseCash} ${formatToman(sizing.exerciseCash)}`}
                {sizing.remaining != null &&
                  `، ${OPTION_SELECTION.remaining} ${formatToman(sizing.remaining)}`}
                ؛ {OPTION_SELECTION.binding}: {label(OPTION_SELECTION_STOPS, sizing.stop)}
                {row.afterExercise && <AfterExercise after={row.afterExercise} />}
              </li>
            );
          })}
        </ul>
      </section>
    );
  }
  if (data.question.capital == null) return null;
  const sample = data.rows.find((row) => row.shown && row.hypothetical.length > 0);
  if (!sample) return null;
  return (
    <section className="mt-4 text-xs" data-testid="option-selection-hypothetical">
      <p className="font-semibold">
        {OPTION_SELECTION.hypothetical} — نمونه: {sample.symbol}
      </p>
      <ul className="space-y-1">
        {sample.hypothetical.map((row) => (
          <li key={row.share}>
            {formatOptionPercent(row.share, 0)} سرمایه ({formatToman(row.allocation)})
            {row.share >= 1 && ` — ${OPTION_SELECTION.wholeCapital}`}:{" "}
            {formatOptionCount(row.contracts)} قرارداد، {formatToman(row.premiumCost)}
          </li>
        ))}
      </ul>
    </section>
  );
}

/** Design §8.4: the profit or loss of each shown contract at the grid moves, as a share of the premium paid. */
function ScenarioGrid({ data }: { data: OptionSelectionAnalysis }) {
  const shown = data.rows.filter((row) => row.shown && row.grid.length > 0);
  if (shown.length === 0 || data.gridMoves.length === 0) return null;
  return (
    <section className="mt-4 text-xs" data-testid="option-selection-grid">
      <p className="font-semibold">
        {OPTION_SELECTION.grid}
        {data.historicalVolatility != null && (
          <span className="font-normal text-muted-foreground">
            {" "}
            (نوسان تاریخی سالانه {formatOptionPercent(data.historicalVolatility)} —{" "}
            {OPTION_SELECTION.historicalReference})
          </span>
        )}
      </p>
      <div className="mt-1 max-w-full overflow-x-auto">
        <table className="w-full min-w-[32rem] tabular-nums">
          <thead>
            <tr className="text-muted-foreground">
              <th className="px-1 py-1 text-start font-medium">نماد</th>
              {data.gridMoves.map((move) => (
                <th key={move} className="px-1 py-1 text-start font-medium">
                  {move === 0 ? "بدون تغییر" : signedPercent(move, 0)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {shown.map((row) => (
              <tr key={row.symbol} className="border-t border-border">
                <td className="px-1 py-1">{row.symbol}</td>
                {data.gridMoves.map((move) => {
                  const point = row.grid.find((item) => item.move === move);
                  return (
                    <td
                      key={move}
                      className={cn(
                        "px-1 py-1",
                        point && point.profitLossPerContract < 0
                          ? "text-red-700 dark:text-red-300"
                          : "text-emerald-700 dark:text-emerald-300",
                      )}
                    >
                      {point ? signedPercent(point.returnOnPremium, 0) : "—"}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}

function FullTable({ rows }: { rows: OptionSelectionRow[] }) {
  return (
    <div className="mt-2 max-w-full overflow-x-auto" data-testid="option-selection-table">
      <table className="w-full min-w-[40rem] text-xs tabular-nums">
        <thead>
          <tr className="text-start text-muted-foreground">
            <th className="px-1 py-1 text-start font-medium">نماد</th>
            <th className="px-1 py-1 text-start font-medium">سررسید</th>
            <th className="px-1 py-1 text-start font-medium">اعمال</th>
            <th className="px-1 py-1 text-start font-medium">قیمت فروش</th>
            <th className="px-1 py-1 text-start font-medium">سربه‌سر</th>
            <th className="px-1 py-1 text-start font-medium">|Δ|</th>
            <th className="px-1 py-1 text-start font-medium">ریسک</th>
            <th className="px-1 py-1 text-start font-medium">هزینهٔ مؤثر</th>
            <th className="px-1 py-1 text-start font-medium">یک قرارداد</th>
            <th className="px-1 py-1 text-start font-medium">وضعیت</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.symbol} className="border-t border-border">
              <td className="px-1 py-1">{row.symbol}</td>
              <td className="px-1 py-1">{formatOptionDate(row.expiry)}</td>
              <td className="px-1 py-1">{formatRial(row.strike)}</td>
              <td className="px-1 py-1">{row.ask != null ? formatRial(row.ask) : "—"}</td>
              <td className="px-1 py-1">{signedPercent(row.breakEvenDistance)}</td>
              <td className="px-1 py-1">
                {row.absoluteDelta != null ? formatOptionRatio(row.absoluteDelta) : "—"}
              </td>
              <td className="px-1 py-1">{label(OPTION_SELECTION_RISK, row.risk.level)}</td>
              <td className="px-1 py-1">
                {row.effectiveCost != null ? formatOptionPercent(row.effectiveCost, 2) : "—"}
              </td>
              <td className="px-1 py-1">
                {row.costOfOneContract != null ? formatToman(row.costOfOneContract) : "—"}
              </td>
              <td className="px-1 py-1">
                {row.issues.length > 0
                  ? row.issues.map((code) => label(OPTION_SELECTION_ISSUES, code)).join("، ")
                  : "کامل"}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
