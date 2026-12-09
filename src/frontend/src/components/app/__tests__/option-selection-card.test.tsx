import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { OptionAnalyticsCard } from "../option-analytics-card";
import {
  OptionSelectionRecalculateContext,
  type OptionSelectionRecalculate,
} from "../option-answer-refresh-context";
import { OptionAnswerMessageContext } from "../option-answer-refresh-context";
import { hasOptionAnalyticsCard, type OptionAnalytics } from "@/lib/chat/option-analytics";
import {
  OPTION_SELECTION,
  OPTION_SELECTION_DEBOUNCE_MS,
  OPTION_SELECTION_FAILURE,
  allocationFromToman,
  optionSelectionFailureCode,
  signedPercent,
  type OptionSelectionAnalysis,
} from "@/lib/chat/option-selection";
import sizedJson from "./fixtures/option-selection-sized.json";
import capitalJson from "./fixtures/option-selection-capital.json";
import acquireJson from "./fixtures/option-selection-acquire.json";
import { formatOptionDate, formatOptionRatio } from "@/lib/chat/option-comparison";
import { formatToman } from "@/lib/chat/option-hedge";

// Feature 196 S2 group 9: the selection card. The fixtures are the server's payloads, written by
// OptionSelection196UseCaseTests.Writes_the_web_card_fixtures_when_asked (SELECTION_FIXTURES_OUT).

const sized = sizedJson as unknown as OptionSelectionAnalysis;
const capital = capitalJson as unknown as OptionSelectionAnalysis;
const acquire = acquireJson as unknown as OptionSelectionAnalysis;
const BANNED = ["بهترین", "فرصت", "حتما", "قطعا", "بخرید", "بفروشید", "تضمینی"];
const MESSAGE = "11111111-1111-4111-8111-111111111111";

const analytics = (selection: OptionSelectionAnalysis): OptionAnalytics => ({
  version: 8,
  kind: "Selection",
  selection,
});

function renderCard(selection: OptionSelectionAnalysis, recalculate?: OptionSelectionRecalculate) {
  const wrap = (node: ReactNode) =>
    recalculate ? (
      <OptionAnswerMessageContext.Provider value={MESSAGE}>
        <OptionSelectionRecalculateContext.Provider value={recalculate}>
          {node}
        </OptionSelectionRecalculateContext.Provider>
      </OptionAnswerMessageContext.Provider>
    ) : (
      node
    );
  return render(wrap(<OptionAnalyticsCard data={analytics(selection)} />));
}

describe("OptionSelectionCard", () => {
  it("is drawn only when contracts were compared", () => {
    expect(hasOptionAnalyticsCard(analytics(sized))).toBe(true);
    expect(hasOptionAnalyticsCard(analytics({ ...sized, rows: [] }))).toBe(false);
  });

  it("leads with the answer, what was understood and the neutrality line, then the groups", () => {
    renderCard(sized);
    const card = screen.getByTestId("option-selection-card");
    expect(card.textContent).toContain("انتخاب قرارداد اختیار خرید");
    expect(card.textContent).toContain("برداشت از پرسش");
    expect(card.textContent).toContain(OPTION_SELECTION.neutrality);
    expect(screen.getAllByTestId("option-selection-leader").length).toBeGreaterThan(0);
    expect(card.textContent).toContain(OPTION_SELECTION.historicalReference);
  });

  it("draws the scenario grid of the shown contracts at the server's moves", () => {
    renderCard(sized);
    const grid = screen.getByTestId("option-selection-grid");
    const shown = sized.rows.filter((row) => row.shown).length;
    expect(grid.querySelectorAll("tbody tr")).toHaveLength(shown);
    expect(grid.querySelectorAll("thead th")).toHaveLength(sized.gridMoves.length + 1);
  });

  it("shows the fit line only with its criteria", () => {
    renderCard(sized);
    const fit = screen.getByTestId("option-selection-fit");
    expect(fit.textContent).toContain(`${OPTION_SELECTION.fit}: ${sized.fit.symbol}`);
    expect(fit.textContent).toContain(OPTION_SELECTION.criteria);
  });

  it("marks a stated move beyond the usual range but still shows the answer", () => {
    renderCard(sized);
    expect(screen.queryByTestId("option-selection-unusual-move")).toBeNull();

    const far: OptionSelectionAnalysis = {
      ...sized,
      expiries: sized.expiries.map((expiry, index) =>
        index === 0 ? { ...expiry, statedMoveInSigmas: 4.2, statedMoveUnusual: true } : expiry,
      ),
    };
    renderCard(far);
    const notes = screen.getAllByTestId("option-selection-unusual-move");
    expect(notes).toHaveLength(1);
    expect(notes[0].textContent).toContain(OPTION_SELECTION.unusualMove);
    expect(notes[0].textContent).toContain(formatOptionRatio(4.2));
  });

  it("shows the risk after exercise apart from the option's own max loss, only when sent", () => {
    renderCard(sized);
    expect(screen.queryByTestId("option-selection-after-exercise")).toBeNull();

    const index = sized.rows.findIndex((row) => row.shown && (row.sizing?.contracts ?? 0) > 0);
    const rows = sized.rows.map((row, i) =>
      i === index
        ? {
            ...row,
            afterExercise: {
              shares: 3000,
              cashInvested: 3_151_650,
              effectivePrice: 1050.55,
              maximumLoss: 3_151_650,
              grid: [
                { move: 0, price: 1000, valueChange: -151_650 },
                { move: -0.2, price: 800, valueChange: -751_650 },
              ],
              userScenario: { move: 0.15, price: 1150, valueChange: 298_350 },
            },
          }
        : row,
    );
    renderCard({ ...sized, rows });
    const block = screen.getByTestId("option-selection-after-exercise");
    expect(block.textContent).toContain(OPTION_SELECTION.afterExercise);
    expect(block.textContent).toContain(`سود ${formatToman(298_350)}`);
    expect(block.textContent).toContain(`زیان ${formatToman(751_650)}`);
    expect(block.textContent).toContain(signedPercent(-0.2, 0));
    expect(block.closest("li")?.textContent).toContain(OPTION_SELECTION.optionMaxLoss);
  });

  it("sizes with the allocation and names the binding limit and the option's own max loss", () => {
    renderCard(sized);
    const sizing = screen.getByTestId("option-selection-sizing");
    expect(sizing.textContent).toContain(OPTION_SELECTION.optionMaxLoss);
    expect(sizing.textContent).toContain(OPTION_SELECTION.binding);
  });

  it("never uses the capital as a budget: hypothetical rows only, with the whole capital marked", () => {
    renderCard(capital);
    expect(screen.queryByTestId("option-selection-sizing")).toBeNull();
    expect(screen.queryByTestId("option-selection-fit")).toBeNull();
    const hypothetical = screen.getByTestId("option-selection-hypothetical");
    expect(hypothetical.textContent).toContain(OPTION_SELECTION.hypothetical);
    expect(hypothetical.textContent).toContain(OPTION_SELECTION.wholeCapital);
  });

  it("with confirmed terms sizes the acquisition and shows the risk after exercise", () => {
    renderCard(acquire);
    const card = screen.getByTestId("option-selection-card");
    expect(card.textContent).not.toContain(OPTION_SELECTION.acquisitionUnverified);
    expect(card.textContent).toContain(OPTION_SELECTION.exercise);
    expect(screen.getAllByTestId("option-selection-after-exercise").length).toBeGreaterThan(0);
    expect(card.textContent).toContain(OPTION_SELECTION.optionMaxLoss);
  });

  it("explains why acquisition is not sized without confirmed terms and that exercise needs a request", () => {
    renderCard({
      ...acquire,
      acquisition: {
        ...acquire.acquisition!,
        verified: false,
        executable: false,
        unverified: ["exercise_fee_rate"],
      },
      rows: acquire.rows.map((row) => ({ ...row, sizing: null, afterExercise: null })),
    });
    const card = screen.getByTestId("option-selection-card");
    expect(card.textContent).toContain(OPTION_SELECTION.acquisitionUnverified);
    expect(card.textContent).toContain("نرخ کارمزد اعمال");
    expect(card.textContent).toContain(OPTION_SELECTION.exercise);
    expect(card.textContent).toContain("تا تأیید شرایط تسویه");
    expect(card.textContent).not.toContain("با این بودجه هیچ قرارداد");
    expect(screen.queryByTestId("option-selection-after-exercise")).toBeNull();
  });

  it("dates a simulation by the trading day's close, never by a later sync time (BUG-140)", () => {
    renderCard({
      ...sized,
      executable: false,
      valuationDate: "2026-11-11",
      asOf: "2026-12-09T16:35:57Z",
    });
    const time = screen.getByTestId("option-selection-data-time");
    expect(time.textContent).toBe(`پایان روز ${formatOptionDate("2026-11-11")}`);
    expect(screen.getByText(/روز معاملاتی/).textContent).toContain(formatOptionDate("2026-11-11"));
  });

  it("names the shares asked for acquisition in what was understood (BUG-140)", () => {
    renderCard({ ...acquire, question: { ...acquire.question, sharesToAcquire: 500_000 } });
    expect(screen.getAllByText(/سهم برای خرید از راه اعمال/).length).toBeGreaterThan(0);
  });

  it("keeps every expiry for «سررسید بعدی» and marks the nearest as the one asked", () => {
    const [first, ...rest] = sized.expiries;
    renderCard({ ...sized, expiries: [{ ...first, asked: true }, ...rest] });
    const marks = screen.getAllByTestId("option-selection-asked-expiry");
    expect(marks).toHaveLength(1);
    expect(marks[0].textContent).toBe(OPTION_SELECTION.askedExpiry);
    expect(marks[0].closest("section")?.getAttribute("aria-label")).toContain(
      formatOptionDate(first.expiry),
    );
  });

  it("marks a simulation and keeps the whole list collapsed until asked", () => {
    renderCard({ ...sized, executable: false });
    expect(screen.getByTestId("option-selection-simulation").textContent).toBe(
      OPTION_SELECTION.simulation,
    );
    expect(screen.queryByTestId("option-selection-table")).toBeNull();
    fireEvent.click(screen.getByTestId("option-selection-all"));
    expect(screen.getByTestId("option-selection-table").querySelectorAll("tbody tr")).toHaveLength(
      sized.rows.length,
    );
  });

  it.each([sized, capital, acquire])("has no imperative or guarantee wording", (data) => {
    renderCard(data);
    fireEvent.click(screen.getByTestId("option-selection-all"));
    const text = screen.getByTestId("option-selection-card").textContent ?? "";
    for (const word of BANNED) expect(text).not.toContain(word);
    expect(text.replace(OPTION_SELECTION.hypothetical, "")).not.toContain("پیشنهاد");
  });

  it("has no controls without a recalculation (pictures, read-only views)", () => {
    renderCard(sized);
    expect(screen.queryByTestId("option-selection-controls")).toBeNull();
  });
});

describe("OptionSelectionCard recalculation", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("recalculates after the debounce, keeps the last response and marks changed leaders", async () => {
    const leader = sized.expiries[0].groups[0].leaders[0];
    const other = sized.rows.find((row) => row.symbol !== leader.symbol)!.symbol;
    const swapped: OptionSelectionAnalysis = {
      ...sized,
      expiries: sized.expiries.map((expiry, i) =>
        i === 0
          ? {
              ...expiry,
              groups: expiry.groups.map((group, j) =>
                j === 0
                  ? { ...group, leaders: [{ objective: leader.objective, symbol: other }] }
                  : group,
              ),
            }
          : expiry,
      ),
    };
    const recalculate = vi.fn<OptionSelectionRecalculate>(async () => ({
      ok: true as const,
      selection: swapped,
      changes: [{ objective: leader.objective, before: leader.symbol, after: other }],
    }));
    renderCard(sized, recalculate);

    fireEvent.change(screen.getByTestId("option-selection-allocation"), {
      target: { value: "۵۰۰۰۰۰۰۰" },
    });
    fireEvent.change(screen.getByTestId("option-selection-allocation"), {
      target: { value: "۶۰۰۰۰۰۰۰" },
    });
    expect(screen.getByText(OPTION_SELECTION.recalculating)).toBeTruthy();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(OPTION_SELECTION_DEBOUNCE_MS + 10);
    });

    expect(recalculate).toHaveBeenCalledTimes(1);
    expect(recalculate).toHaveBeenCalledWith(MESSAGE, {
      allocationRial: 600_000_000,
      scenarioMove: sized.question.expectedMove,
    });
    expect(screen.getAllByText(OPTION_SELECTION.changed).length).toBeGreaterThan(0);
  });

  it("sends the chosen scenario chip and names a refusal", async () => {
    const recalculate = vi.fn<OptionSelectionRecalculate>(async () => ({
      ok: false as const,
      code: "snapshot_expired" as const,
    }));
    renderCard(sized, recalculate);

    fireEvent.click(screen.getByRole("button", { name: signedPercent(-0.1, 0) }));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(OPTION_SELECTION_DEBOUNCE_MS + 10);
    });

    expect(recalculate).toHaveBeenCalledWith(MESSAGE, {
      allocationRial: 3_000_000_000 / 10,
      scenarioMove: -0.1,
    });
    expect(screen.getByText(OPTION_SELECTION_FAILURE.snapshot_expired)).toBeTruthy();
  });

  it("does not send an allocation that is not a positive number", async () => {
    const recalculate = vi.fn<OptionSelectionRecalculate>();
    renderCard(sized, recalculate);
    fireEvent.change(screen.getByTestId("option-selection-allocation"), {
      target: { value: "abc" },
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(OPTION_SELECTION_DEBOUNCE_MS + 10);
    });
    expect(recalculate).not.toHaveBeenCalled();
    expect(screen.getByText(OPTION_SELECTION_FAILURE.invalid_input)).toBeTruthy();
  });
});

describe("option selection helpers", () => {
  it("turns typed toman into rial", () => {
    expect(allocationFromToman("۳۰٬۰۰۰٬۰۰۰")).toBe(300_000_000);
    expect(allocationFromToman("0")).toBeNull();
    expect(allocationFromToman("-5")).toBeNull();
    expect(allocationFromToman("")).toBeNull();
  });

  it("maps refusals to codes", () => {
    expect(optionSelectionFailureCode(410)).toBe("snapshot_expired");
    expect(optionSelectionFailureCode(429)).toBe("rate_limited");
    expect(optionSelectionFailureCode(500)).toBe("failed");
  });
});
