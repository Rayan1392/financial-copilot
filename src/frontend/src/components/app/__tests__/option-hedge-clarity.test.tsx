import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT,
  formatTomanShort,
  lossOrGainCell,
  maxLossText,
  reductionCell,
  type OptionHedgeInsight,
  type OptionHedgePlanView,
} from "@/lib/chat/option-hedge-insight";
import fundClarity from "./fixtures/option-hedge-v2-fund-clarity.json";

// Change 188 «hedge-answer-clarity» (BUG-130). The fixture is the server's payload for a fund shaped like the owner's
// اهرم answer (10,000 units, an 8-day and a 43-day expiry, in-the-money puts), written by the backend test
// OptionHedge188UseCaseAndChatTests.FundAnswer_ExplainsTheExpiry_SeparatesCashFromLoss_AndSaysUnits
// (HEDGE_FIXTURE_OUT). The figures are test data; the code holds none of them.

const fund = fundClarity as unknown as OptionHedgeAnalysis;
const insight = fund.insight as unknown as OptionHedgeInsight;
const shown = insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry)!;
const near = insight.expiries.find((expiry) => expiry.daysToExpiry < 14)!;
const main = shown.mainPlan!;
const cheaper = shown.alternatives.find(
  (plan) => plan.costIfUnchangedRial < main.costIfUnchangedRial,
)!;

const factText = (id: string) => screen.getByTestId(id).textContent ?? "";
const planButtons = () => within(screen.getByTestId("hedge-plan-switch")).getAllByRole("button");
const dropCells = () =>
  within(screen.getByTestId("hedge-drops"))
    .getAllByRole("row")
    .slice(1)
    .map((row) => Array.from(row.querySelectorAll("td")).map((cell) => cell.textContent));

function expectPlanEverywhere(plan: OptionHedgePlanView) {
  expect(screen.getByTestId("hedge-verdict").dataset.verdict).toBe(plan.verdict);
  expect(factText("hedge-fact-cash")).toContain(formatTomanShort(plan.cashRial));
  expect(factText("hedge-fact-max-loss")).toContain(maxLossText(plan));
  expect(factText("hedge-fact-loss-unchanged")).toContain(
    formatTomanShort(plan.costIfUnchangedRial),
  );
  expect(dropCells()).toEqual(
    plan.scenarios!.map((row) => [
      expect.any(String),
      lossOrGainCell(row.unhedgedProfitLossRial),
      lossOrGainCell(row.hedgedProfitLossRial),
      reductionCell(row.reduction),
    ]),
  );
  const reasons = screen.queryByTestId("hedge-reasons");
  if (plan.verdict === "effective") expect(reasons).toBeNull();
  else
    expect(within(reasons!).getAllByRole("listitem")).toHaveLength(
      Math.min(3, plan.shortfalls.length),
    );
}

describe("hedge answer clarity (BUG-130)", () => {
  it("fixture: a fund, the default expiry after a shorter one, a cheaper plan that raises the loss in a small drop", () => {
    expect(fund.underlyingClass.toLowerCase()).toBe("fundunit");
    expect(near.expiry < shown.expiry).toBe(true);
    expect(near.mainPlan).toBeTruthy();
    expect(cheaper.verdict).not.toBe(main.verdict);
    expect(cheaper.scenarios!.some((row) => row.reduction < 0)).toBe(true);
  });

  it("says why the default expiry is shown and puts the shorter one beside it, without ranking them", () => {
    render(<OptionHedgeCard data={fund} />);

    const reason = screen.getByTestId("hedge-expiry-reason");
    expect(reason.textContent).toContain(
      "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده است",
    );
    const line = screen.getByTestId("hedge-shorter-expiry").textContent ?? "";
    expect(line).toContain(HEDGE_INSIGHT.shorterTitle);
    expect(line).toContain(formatTomanShort(near.mainPlan!.cashRial));
    expect(line).toContain(maxLossText(near.mainPlan!));
    const card = screen.getByTestId("option-hedge-card").textContent ?? "";
    expect(card.match(/بهتر|بدتر(?!ین حالت)|مناسب|پیشنهاد|فرصت|تضمین/)?.[0]).toBeUndefined();

    fireEvent.click(within(screen.getByTestId("hedge-shorter-expiry")).getByRole("button"));
    expect(screen.getByTestId("hedge-verdict").textContent).toContain(`(${"۸"} روز)`);
    expect(screen.queryByTestId("hedge-expiry-reason")).toBeNull();
  });

  it("«ارزان‌تر» changes the verdict, reasons, facts, table and chart together, and back", () => {
    render(<OptionHedgeCard data={fund} />);
    expectPlanEverywhere(main);
    const chart = () => screen.queryByTestId("hedge-payoff-hedged")?.getAttribute("points") ?? null;
    const mainChart = chart();

    const cheaperButton = planButtons().find(
      (button) => button.textContent === HEDGE_INSIGHT.planCheaper,
    )!;
    fireEvent.click(cheaperButton);
    expectPlanEverywhere(cheaper);
    if (mainChart !== null) expect(chart()).not.toBe(mainChart);
    expect(screen.getByTestId("hedge-drops").textContent).toContain("افزایش زیان");

    fireEvent.click(planButtons()[0]);
    expectPlanEverywhere(main);
    if (mainChart !== null) expect(chart()).toBe(mainChart);
  });

  it("the drop table and the payoff chart come from the same figures", () => {
    for (const plan of [main, cheaper, near.mainPlan!]) {
      for (const row of plan.scenarios!) {
        const point = plan.payoff!.find((item) => Math.abs(item.priceRial - row.priceRial) < 1);
        expect(point, `payoff at ${row.priceRial}`).toBeTruthy();
        expect(
          Math.abs(point!.hedgedProfitLossRial - row.hedgedProfitLossRial),
        ).toBeLessThanOrEqual(1);
        expect(
          Math.abs(point!.unhedgedProfitLossRial - row.unhedgedProfitLossRial),
        ).toBeLessThanOrEqual(1);
      }
    }
  });

  it("separates cash today from the loss if unchanged, with a breakdown that adds up", () => {
    render(<OptionHedgeCard data={fund} />);
    const b = main.cashBreakdown!;
    expect(Math.abs(b.premiumRial + b.tradeFeeRial - main.cashRial)).toBeLessThanOrEqual(2);
    expect(
      Math.abs(
        b.premiumRial +
          b.tradeFeeRial -
          (b.exerciseValueRial - b.exerciseCostsRial) -
          main.costIfUnchangedRial,
      ),
    ).toBeLessThanOrEqual(3);
    const breakdown = screen.getByTestId("hedge-breakdown").textContent ?? "";
    expect(breakdown).toContain("نسبت به قیمت امروز و به شرط اعمال و تسویهٔ موفق");
    expect(breakdown).toContain(formatTomanShort(b.exerciseValueRial));
    expect(factText("hedge-fact-coverage")).toContain("تعداد تحت پوشش، نه حذف زیان");
  });

  it("says fund units, not shares, and money in toman", () => {
    render(<OptionHedgeCard data={fund} />);
    expect(screen.getByRole("heading", { level: 3 }).textContent).toContain("واحد صندوق اهرم");
    expect(factText("hedge-fact-coverage")).toContain("واحدهای صندوق تحت پوشش");
    expect(screen.getByTestId("hedge-insight").textContent).not.toMatch(/سهم|سهام/);
    expect(screen.getByTestId("hedge-facts").textContent).not.toContain("ریال تومان");
  });

  it("renders the same after a reload, and an older payload without the new fields still renders", () => {
    const first = render(<OptionHedgeCard data={fund} />);
    const before = first.container.textContent;
    first.unmount();
    const reloaded = JSON.parse(JSON.stringify(fund)) as OptionHedgeAnalysis;
    const again = render(<OptionHedgeCard data={reloaded} />);
    expect(again.container.textContent).toBe(before);
    again.unmount();

    const older = JSON.parse(JSON.stringify(fund));
    delete older.insight.displayReason;
    delete older.insight.minimumDisplayDays;
    for (const expiry of older.insight.expiries)
      for (const plan of [expiry.mainPlan, expiry.strongest, ...expiry.alternatives].filter(
        Boolean,
      )) {
        delete plan.reasons;
        delete plan.cashBreakdown;
      }
    render(<OptionHedgeCard data={older as OptionHedgeAnalysis} />);
    expect(screen.queryByTestId("hedge-expiry-reason")).toBeNull();
    expect(screen.queryByTestId("hedge-breakdown")).toBeNull();
    fireEvent.click(
      planButtons().find((button) => button.textContent === HEDGE_INSIGHT.planCheaper)!,
    );
    expectPlanEverywhere(cheaper);
  });
});
