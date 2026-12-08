import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT,
  HEDGE_INSIGHT_ALL_TEXT,
  formatTomanShort,
  targetLines,
  type OptionHedgeInsight,
} from "@/lib/chat/option-hedge-insight";
import metFixture from "./fixtures/option-hedge-v2-targets-met.json";
import aboveFixture from "./fixtures/option-hedge-v2-targets-above.json";

// Change 188 «hedge-targets» (BUG-131). Fixtures are the server's payloads for 10,000 units of a fund bought at 120,000
// rial (today 111,000) with a maximum loss from the entry price and a budget, written by the backend tests
// OptionHedge188UseCaseAndChatTests.TargetMetWithinBudget_… (HEDGE_TARGETS_MET_OUT) and TargetAboveBudget_…
// (HEDGE_TARGETS_ABOVE_OUT). The figures are test data; the code holds none of them.

const met = metFixture as unknown as OptionHedgeAnalysis;
const above = aboveFixture as unknown as OptionHedgeAnalysis;
const insightOf = (a: OptionHedgeAnalysis) => a.insight as unknown as OptionHedgeInsight;
const shownOf = (a: OptionHedgeAnalysis) =>
  insightOf(a).expiries.find((expiry) => expiry.expiry === insightOf(a).displayExpiry)!;

const planButtons = () => within(screen.getByTestId("hedge-plan-switch")).getAllByRole("button");

describe("hedge targets (BUG-131)", () => {
  it("shows the target block first, with the baseline, budget and the met line", () => {
    render(<OptionHedgeCard data={met} />);
    const block = screen.getByTestId("hedge-targets");
    const lines = targetLines(insightOf(met), shownOf(met));
    expect(lines.length).toBeGreaterThanOrEqual(3);
    expect(block.textContent).toContain("هدف شما: حداکثر زیان ۲۰٪ نسبت به قیمت خرید");
    expect(block.textContent).toContain("قیمت امروز ۷٫۵٪ زیر قیمت خرید است");
    expect(block.textContent).toContain(
      formatTomanShort(shownOf(met).target!.targetPlan!.cashRial),
    );
    expect(screen.getByTestId("hedge-expiry-reason").textContent).toContain(
      "که هدف شما در آن برآورده می‌شود",
    );
    expect(planButtons()[0].textContent).toBe(HEDGE_INSIGHT.planTarget);
  });

  it("above budget: the budget plan is shown and «رسیدن به هدف» switches to the target plan", () => {
    render(<OptionHedgeCard data={above} />);
    const shown = shownOf(above);
    expect(screen.getByTestId("hedge-targets").textContent).toContain("بیشتر از بودجه");
    const buttons = planButtons();
    expect(buttons[0].textContent).toBe(HEDGE_INSIGHT.planBudget);
    const target = buttons.find((button) => button.textContent === HEDGE_INSIGHT.planTarget)!;
    fireEvent.click(target);
    expect(screen.getByTestId("hedge-fact-cash").textContent).toContain(
      formatTomanShort(shown.target!.targetPlan!.cashRial),
    );
    fireEvent.click(planButtons()[0]);
    expect(screen.getByTestId("hedge-fact-cash").textContent).toContain(
      formatTomanShort(shown.mainPlan!.cashRial),
    );
  });

  it("each expiry has its own target line", () => {
    render(<OptionHedgeCard data={above} />);
    const before = screen.getByTestId("hedge-targets").textContent;
    const other = insightOf(above).expiries.find(
      (expiry) => expiry.expiry !== insightOf(above).displayExpiry && expiry.target,
    );
    if (!other) return;
    const chips = within(screen.getByTestId("hedge-expiry-list")).getAllByRole("button");
    fireEvent.click(chips.find((chip) => chip.getAttribute("aria-pressed") === "false")!);
    expect(screen.getByTestId("hedge-targets").textContent).toBe(
      targetLines(insightOf(above), other).join(""),
    );
    expect(before).not.toBe(screen.getByTestId("hedge-targets").textContent);
  });

  it("older answers have no target block", () => {
    const older = structuredClone(met) as unknown as { insight: Record<string, unknown> };
    delete older.insight.targets;
    for (const expiry of older.insight.expiries as Record<string, unknown>[]) delete expiry.target;
    render(<OptionHedgeCard data={older as unknown as OptionHedgeAnalysis} />);
    expect(screen.queryByTestId("hedge-targets")).toBeNull();
  });

  it("never ranks", () => {
    const ranking = /بهتر|بدتر(?!ین حالت)|مناسب|پیشنهاد|فرصت|تضمین/;
    for (const text of HEDGE_INSIGHT_ALL_TEXT) expect(text).not.toMatch(ranking);
  });
});
