import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT,
  HEDGE_INSIGHT_ALL_TEXT,
  formatPercentShort,
  formatTomanShort,
  planLines,
} from "@/lib/chat/option-hedge-insight";
import effectiveEntry from "./fixtures/option-hedge-v2-effective-entry.json";
import limitedPartial from "./fixtures/option-hedge-v2-limited-partial.json";
import notEffective from "./fixtures/option-hedge-v2-not-effective.json";

// Change «investor-centric-hedge-answer»: the version-2 card (D8). The fixtures are the server's payloads for the
// backend unit-test chain (اخابر at 10,000 rial, 100,000 shares; OptionHedge188UseCaseAndChatTests), with the
// version-1 frontier cut to four points to keep the files small.

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت", "تضمین"];
const effective = effectiveEntry as unknown as OptionHedgeAnalysis;
const limited = limitedPartial as unknown as OptionHedgeAnalysis;
const none = notEffective as unknown as OptionHedgeAnalysis;

const renderCard = (data: OptionHedgeAnalysis, picture = false): ReturnType<typeof render> =>
  render(<Wrap picture={picture}>{<OptionHedgeCard data={data} />}</Wrap>);

function Wrap({ picture, children }: { picture: boolean; children: ReactNode }) {
  return <AnswerPictureContext.Provider value={picture}>{children}</AnswerPictureContext.Provider>;
}

describe("option hedge answer, version 2", () => {
  it("opens with the verdict, then the plan, the four facts, the drops and the payoff chart", () => {
    renderCard(effective);

    const verdict = screen.getByTestId("hedge-verdict");
    expect(verdict.dataset.verdict).toBe("effective");
    expect(verdict.textContent).toContain("پوشش مؤثر هست، تا سررسید");
    expect(verdict.textContent).toContain("(۷۳ روز)");
    expect(screen.queryByTestId("hedge-reasons")).toBeNull();

    expect(screen.getByTestId("hedge-plan-line").textContent).toContain("۶۰ قرارداد طمخا1002");
    expect(screen.getByTestId("hedge-plan-line").textContent).toContain("۷۰۰ تا ۷۶۰ ریال");
    const facts = screen.getByTestId("hedge-facts").textContent ?? "";
    expect(facts).toContain(HEDGE_INSIGHT.floor);
    expect(facts).toContain("۵٫۴۷ میلیون تومان");
    expect(facts).toContain("سالانه ۲۷٪");
    expect(facts).toContain(HEDGE_INSIGHT.coverage);
    expect(facts).toContain("۱۰۰٪");

    const rows = within(screen.getByTestId("hedge-drops")).getAllByRole("row");
    expect(rows).toHaveLength(5);
    expect(rows[3].textContent).toContain("زیان ۳۰ میلیون");
    expect(screen.getByTestId("hedge-payoff-chart")).toBeTruthy();
    expect(screen.getByTestId("hedge-payoff-mark-today")).toBeTruthy();
    expect(screen.getByTestId("hedge-payoff-mark-entry")).toBeTruthy();
  });

  it("keeps the zero-price loss and the engine's results in the collapsed details only", () => {
    renderCard(effective);

    const details = screen.getByTestId("hedge-details") as HTMLDetailsElement;
    expect(details.open).toBe(false);
    expect(within(details).getByTestId("hedge-unhedged")).toBeTruthy();
    expect(within(details).getByTestId("hedge-contracts")).toBeTruthy();
    expect(within(details).getByTestId("hedge-thresholds")).toBeTruthy();
    const answer = screen.getByTestId("hedge-insight").textContent ?? "";
    expect(answer).not.toContain("صفر");
    expect(answer).not.toContain("بهینه");
  });

  it("answers capital preservation and today's profit separately", () => {
    renderCard(effective);

    expect(screen.getByTestId("hedge-entry-capital").textContent).toContain(
      HEDGE_INSIGHT.capitalByMainPlan,
    );
    const profit = screen.getByTestId("hedge-entry-profit").textContent ?? "";
    expect(profit).toContain("حفظ سود فعلی (۲۰ میلیون تومان)");
    expect(profit).toContain("دست‌کم ۵۰٪ آن می‌ماند");
    expect(profit).toContain(HEDGE_INSIGHT.profitFullNotPossible);
  });

  it("switches expiry and plan, and shows the options chart only with meaningful points", () => {
    renderCard(effective);

    expect(screen.getByTestId("hedge-options-chart")).toBeTruthy();
    const chips = within(screen.getByTestId("hedge-expiry-list")).getAllByRole("button");
    expect(chips).toHaveLength(2);
    fireEvent.click(chips[1]);
    expect(screen.getByTestId("hedge-verdict").textContent).toContain("(۱۵۰ روز)");
    expect(screen.getByTestId("hedge-plan-line").textContent).toContain("۱۰۰ قرارداد طمخا2002");

    fireEvent.click(chips[0]);
    const before = screen.getByTestId("hedge-plan-line").textContent;
    const planChips = within(screen.getByTestId("hedge-plan-switch")).getAllByRole("button");
    expect(planChips.length).toBeGreaterThan(1);
    fireEvent.click(planChips[1]);
    expect(screen.getByTestId("hedge-plan-line").textContent).not.toBe(before);
  });

  it("names a limited cover with its reasons and never states a worst case for a partial one", () => {
    renderCard(limited);

    const verdict = screen.getByTestId("hedge-verdict");
    expect(verdict.dataset.verdict).toBe("limited");
    const reasons = screen.getByTestId("hedge-reasons").textContent ?? "";
    expect(reasons).toContain("هزینهٔ پوشش معادل سالانه ۴۳٪ ارزش سهم است (آستانه ۳۰٪)");
    expect(reasons).toContain("در ریزش ۳۰٪ فقط ۳۷٪ از زیان کم می‌شود (آستانه ۶۰٪)");
    expect(screen.getByTestId("hedge-entry-profit").textContent).toContain(
      HEDGE_INSIGHT.profitPartial,
    );
    expect(screen.getByTestId("hedge-entry-capital").textContent).toContain(
      HEDGE_INSIGHT.capitalNotPossibleNoFigure,
    );
    expect(screen.queryByTestId("hedge-options-chart")).toBeNull();
  });

  it("says when no effective cover exists, with reasons and the strongest result", () => {
    renderCard(none);

    const verdict = screen.getByTestId("hedge-verdict");
    expect(verdict.textContent).toContain("در شرایط فعلی پوشش مؤثری برای اخابر نیست");
    expect(screen.getByTestId("hedge-reasons").textContent).toContain(
      "زیر قیمت امروز است (آستانه ۲۰٪)",
    );
    expect(screen.getByText(HEDGE_INSIGHT.strongestTitle)).toBeTruthy();
    expect(screen.queryByTestId("hedge-entry")).toBeNull();
  });

  it("shows the answer without the details in a picture", () => {
    renderCard(effective, true);

    expect(screen.getByTestId("hedge-verdict")).toBeTruthy();
    expect(screen.queryByTestId("hedge-details")).toBeNull();
    expect(screen.queryByTestId("hedge-plan-switch")).toBeNull();
  });

  it("formats totals in toman with three digits and percents by D10", () => {
    expect(formatTomanShort(54_654_600)).toBe("۵٫۴۷ میلیون تومان");
    expect(formatTomanShort(9_997_000)).toBe("۱ میلیون تومان");
    expect(formatTomanShort(12_345_678_900)).toBe("۱٫۲۳ میلیارد تومان");
    expect(formatPercentShort(0.0966)).toBe("۹٫۷٪");
    expect(formatPercentShort(0.2733)).toBe("۲۷٪");
    expect(formatPercentShort(0.0003)).toBe("کمتر از ۰٫۱٪");
    expect(
      planLines({
        legs: [
          {
            contractSymbol: "a",
            level: 1,
            strikeRial: 1,
            contracts: 2,
            priceRial: 5,
            contractSize: 1,
          },
          {
            contractSymbol: "a",
            level: 2,
            strikeRial: 1,
            contracts: 3,
            priceRial: 7,
            contractSize: 1,
          },
        ],
      }),
    ).toEqual([
      { contractSymbol: "a", strikeRial: 1, contracts: 5, lowPriceRial: 5, highPriceRial: 7 },
    ]);
  });

  it("uses no banned word", () => {
    for (const text of HEDGE_INSIGHT_ALL_TEXT)
      for (const word of BANNED) expect(text).not.toContain(word);
  });
});
