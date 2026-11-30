import { beforeAll, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { OptionAnalyticsCard } from "../option-analytics-card";
import { OptionScenarioCard } from "../option-scenario-card";
import {
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_FLAG_TEXT,
  OPTION_ANALYTICS_WORDING,
  OPTION_SCENARIO_BAND_UNKNOWN,
  OPTION_SCENARIO_EXERCISE_NOTE,
  OPTION_SCENARIO_NOTE,
  OPTION_SCENARIO_SHARE_LEG_NOTE,
  formatScenarioMove,
  formatScenarioShift,
  formatSignedMoney,
  hasOptionAnalyticsCard,
  scenarioChartRows,
  scenarioChartSummary,
  scenarioColumnLabel,
  scenarioFeesText,
  scenarioReachRows,
} from "@/lib/chat/option-analytics";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import { scenario, scenarioProfitLoss } from "./option-scenario-fixture";

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}

beforeAll(() => {
  vi.stubGlobal("ResizeObserver", ResizeObserverStub);
});

describe("scenario helpers", () => {
  it("formats signed money, moves, shifts and columns with the sign as text", () => {
    expect(formatSignedMoney(12_345)).toBe("+۱۲٬۳۴۵");
    expect(formatSignedMoney(-12_345)).toBe("−۱۲٬۳۴۵");
    expect(formatSignedMoney(0)).toBe("۰");
    expect(formatScenarioMove(0.1)).toBe("۱۰٪ بالا");
    expect(formatScenarioMove(-0.025)).toBe("۲٫۵٪ پایین");
    expect(formatScenarioMove(0)).toBe("بدون تغییر");
    expect(formatScenarioShift(10)).toBe("+۱۰ واحد");
    expect(formatScenarioShift(-5)).toBe("−۵ واحد");
    expect(formatScenarioShift(0)).toBe("نوسان امروز");
    expect(scenarioColumnLabel(0, 73)).toBe("امروز");
    expect(scenarioColumnLabel(20, 73)).toBe("۲۰ روز بعد");
    expect(scenarioColumnLabel(73, 73)).toBe("در سررسید");
  });

  it("builds one chart row per change with one value per date, and keeps expiry unshifted", () => {
    const data = scenario();
    const rows = scenarioChartRows(data, 10);

    expect(rows).toHaveLength(data.moves.length);
    const atToday = rows.find((row) => row.move === 0)!;
    expect(atToday.price).toBe(10_000);
    expect(atToday.d0).toBe(scenarioProfitLoss(0, 0, 10));
    expect(atToday.d73).toBe(scenarioProfitLoss(0, 73, 0));
  });

  it("summarizes the chart in text for screen readers", () => {
    const summary = scenarioChartSummary(scenario(), 0);

    expect(summary).toContain("امروز — ");
    expect(summary).toContain("در سررسید — ");
    expect(summary).toContain(formatSignedMoney(scenarioProfitLoss(0.3, 73, 0)));
  });

  it("shows days to reach for the requested changes, else ±10% and ±30%", () => {
    expect(scenarioReachRows(scenario()).map((item) => item.move)).toEqual([0.12]);
    expect(scenarioReachRows(scenario({ requestedMoves: [] })).map((item) => item.move)).toEqual([
      -0.3, -0.1, 0.1, 0.3,
    ]);
  });

  it("names every fee, with no transfer tax on a fund unit", () => {
    const data = scenario();
    expect(scenarioFeesText(data.inputs)).toBe(
      "کارمزد معامله ۰٫۱۰۰٪، کارمزد اعمال ۰٫۰۵۰٪، مالیات نقل‌وانتقال ۰٫۵۰٪",
    );
    expect(scenarioFeesText({ ...data.inputs, underlyingClass: "FundUnit" })).toContain(
      "مالیات نقل‌وانتقال ۰٫۰۰٪",
    );
  });

  it("draws a card only for a scenario with nodes, and the mapper keeps it", () => {
    const payload = { version: 2, kind: "Scenario" as const, scenario: scenario() };

    expect(hasOptionAnalyticsCard(payload)).toBe(true);
    expect(
      hasOptionAnalyticsCard({ version: 2, kind: "Scenario", scenario: scenario({ nodes: [] }) }),
    ).toBe(false);
    expect(mapAssistantBlock({ optionAnalytics: payload } as never, "").optionAnalytics).toEqual(
      payload,
    );
  });

  it("has no recommendation words", () => {
    for (const text of OPTION_ANALYTICS_WORDING)
      for (const word of BANNED) expect(text).not.toContain(word);
  });
});

describe("OptionScenarioCard", () => {
  it("shows the position, entry price and its source, summary tiles, flags and footer", () => {
    render(<OptionAnalyticsCard data={{ version: 2, kind: "Scenario", scenario: scenario() }} />);

    const card = screen.getByTestId("option-scenario-card");
    expect(within(card).getByRole("heading", { level: 3 }).textContent).toContain(
      "سناریوی سود و زیان ضمخا۹۰۲۱",
    );
    expect(card.textContent).toContain("خرید اختیار خرید ۲ قرارداد");
    expect(card.textContent).toContain("قیمت ورود: ۳۱۰ (قیمت بازار)");

    const summary = screen.getByTestId("scenario-summary");
    expect(summary.textContent).toContain("۱۰٬۸۱۶");
    expect(summary.textContent).toContain(formatSignedMoney(scenario().minimum.profitLoss));
    expect(within(summary).getByTestId("days-to-reach").textContent).toContain("۱۲٪ بالا: ۳ روز");

    expect(screen.getByTestId("option-scenario-flags").textContent).toContain(
      OPTION_ANALYTICS_FLAG_TEXT.not_traded_today,
    );
    expect(card.textContent).toContain("نوسان سناریو: ۴۰٫۰٪ (نوسان ضمنی قرارداد)");
    expect(card.textContent).toContain(OPTION_SCENARIO_NOTE);
    expect(card.textContent).toContain(OPTION_SCENARIO_EXERCISE_NOTE);
    expect(card.textContent).toContain(OPTION_ANALYTICS_DISCLAIMER);
    expect(card.textContent).not.toContain(OPTION_SCENARIO_SHARE_LEG_NOTE);
    for (const word of BANNED) expect(card.textContent).not.toContain(word);
  });

  it("gives every price a row with one signed result per date, and marks the requested change", () => {
    render(<OptionScenarioCard data={scenario()} />);

    const table = screen.getByTestId("scenario-table");
    const headers = within(table)
      .getAllByRole("columnheader")
      .map((cell) => cell.textContent);
    expect(headers[1]).toContain("امروز");
    expect(headers[2]).toContain("۲۰ روز بعد");
    expect(headers[3]).toContain("در سررسید");
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows).toHaveLength(scenario().moves.length);
    const requested = rows.find((row) => row.textContent?.includes("درخواستی"))!;
    expect(requested.textContent).toContain("۱۲٪ بالا");
    expect(requested.textContent).toContain(formatSignedMoney(scenarioProfitLoss(0.12, 20, 0)));

    const cards = within(screen.getByTestId("scenario-row-cards")).getAllByRole("listitem");
    expect(cards).toHaveLength(scenario().moves.length);
  });

  it("switches the chart summary and today's column with the volatility tabs, leaving expiry as it is", () => {
    render(<OptionScenarioCard data={scenario()} />);

    const tabs = within(screen.getByTestId("scenario-shift-tabs")).getAllByRole("tab");
    expect(tabs.map((tab) => tab.textContent)).toEqual(["−۱۰ واحد", "نوسان امروز", "+۱۰ واحد"]);
    expect(tabs[1].getAttribute("aria-selected")).toBe("true");

    fireEvent.click(tabs[2]);

    expect(tabs[2].getAttribute("aria-selected")).toBe("true");
    expect(screen.getByTestId("scenario-chart-summary").textContent).toBe(
      scenarioChartSummary(scenario(), 10),
    );
    const row = within(screen.getByTestId("scenario-table"))
      .getAllByRole("row")
      .find((item) => item.textContent?.includes("بدون تغییر"))!;
    expect(row.textContent).toContain(formatSignedMoney(scenarioProfitLoss(0, 0, 10)));
    expect(row.textContent).toContain(formatSignedMoney(scenarioProfitLoss(0, 73, 0)));
    expect(screen.getByTestId("scenario-grid").textContent).toContain(
      "نوسان روی نتیجهٔ سررسید اثری ندارد.",
    );
  });

  it("says why days to reach are missing when no band is stored", () => {
    render(
      <OptionScenarioCard
        data={scenario({ daysToReachMissing: "band_unknown", bandWidth: null, daysToReach: [] })}
      />,
    );

    expect(screen.getByTestId("band-unknown").textContent).toBe(OPTION_SCENARIO_BAND_UNKNOWN);
  });

  it("names the covered call's share leg and the user's entry price", () => {
    render(
      <OptionScenarioCard
        data={scenario({
          stance: "covered",
          position: "covered_call",
          shareEntryPrice: 10_000,
          entryPrice: 290,
          entryPriceSource: "user",
        })}
      />,
    );

    const card = screen.getByTestId("option-scenario-card");
    expect(card.textContent).toContain("کاورد کال (سهم و فروش اختیار خرید)");
    expect(card.textContent).toContain("قیمت ورود: ۲۹۰ (قیمتی که نوشتید)");
    expect(card.textContent).toContain("قیمت سهمِ کاورد کال: ۱۰٬۰۰۰");
    expect(card.textContent).toContain(OPTION_SCENARIO_SHARE_LEG_NOTE);
  });

  it("keeps the summary in two columns in the compact density", () => {
    render(
      <AnswerDensityContext.Provider value="compact">
        <OptionScenarioCard data={scenario()} />
      </AnswerDensityContext.Provider>,
    );

    expect(screen.getByTestId("scenario-summary").className).not.toContain("grid-cols-4");
  });

  it("hides the tabs when there is only one volatility", () => {
    const data = scenario();
    render(
      <OptionScenarioCard
        data={{
          ...data,
          volatilityShifts: [0],
          nodes: data.nodes.filter((node) => node.volatilityShift === 0),
        }}
      />,
    );

    expect(screen.queryByTestId("scenario-shift-tabs")).toBeNull();
  });
});
