import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { OptionAnalyticsCard } from "../option-analytics-card";
import { OptionScenarioCard } from "../option-scenario-card";
import {
  OPTION_ANALYTICS_WORDING,
  floorPercent,
  floorWholeRial,
  formatSignedMoney,
  formatSignedPercent,
  interpolateScenario,
  scenarioCurveRows,
  scenarioExtremes,
  scenarioHeadline,
  scenarioReachable,
  scenarioThresholdDistance,
  scenarioThresholdPrice,
} from "@/lib/chat/option-analytics";
import { scenarioProfitLoss, scenarioV3, V3_CAPITAL } from "./option-scenario-fixture";

/* Change 171 scenario-direct-answer-and-feasibility (payload version 3). */

const BANNED = ["بهترین", "مناسب", "پیشنهاد", "فرصت"];

class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}

beforeAll(() => {
  vi.stubGlobal("ResizeObserver", ResizeObserverStub);
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe("version-3 scenario helpers", () => {
  it("rounds P&L down to whole rial and percent down to one decimal, as the server does", () => {
    // The same fixtures as the server's OptionScenario171DirectAnswerTests (AC-07).
    expect(floorPercent(109_324, 376_376)).toBe(0.29);
    expect(floorPercent(-1_000, 3_000)).toBe(-0.334);
    expect(floorPercent(1_000, 3_000)).toBe(0.333);
    expect(floorPercent(-376_376, 376_376)).toBe(-1);
    expect(floorWholeRial(109_324.7)).toBe(109_324);
    expect(floorWholeRial(-43_976.2)).toBe(-43_977);
    expect(floorWholeRial(-375_875.9999999999)).toBe(-375_876);
    expect(formatSignedPercent(0.29)).toBe("+۲۹٫۰٪");
    expect(formatSignedPercent(-0.117)).toBe("−۱۱٫۷٪");
  });

  it("words the direct answer: condition, position with the capital, expiry first, the sessions", () => {
    const [line] = scenarioHeadline(scenarioV3());
    const expiry = scenarioProfitLoss(0.12, 73, 0);
    const day20 = scenarioProfitLoss(0.12, 20, 0);

    expect(line.condition).toBe(
      "اگر اخابر ۱۲٪ بالا برود (۱۱٬۲۰۰ ریال)، ۲ قرارداد ضمخا۹۰۲۱ (۲٬۰۰۰ سهم) با ۶۲۰٬۶۲۰ ریال هزینه:",
    );
    expect(line.entries.map((entry) => entry.key)).toEqual([73, 20]);
    expect(line.entries[0].when).toBe("در سررسید");
    expect(line.entries[1].when).toBe("اگر تا ۱۴۰۵/۰۹/۲۸ برسد");
    const percent = Math.abs(floorPercent(expiry, V3_CAPITAL)) * 100;
    expect(line.entries[0].words).toContain(`ریال ${expiry > 0 ? "سود" : "زیان"} (`);
    expect(line.entries[0].words).toContain(
      `${percent.toFixed(1).replace(".", "٫")}٪`.replace(/\d/g, (d) => "۰۱۲۳۴۵۶۷۸۹"[Number(d)]),
    );
    expect(line.entries[1].profitLoss).toBe(day20);
    expect(line.sessionsText).toBe(
      "رسیدن به این قیمت دست‌کم ۱۱ جلسهٔ معاملاتی طول می‌کشد، پس امروز شدنی نیست.",
    );
  });

  it("labels a short position's percent as measured on the premium received", () => {
    const [line] = scenarioHeadline(
      scenarioV3({
        stance: "short",
        position: "short_call",
        capital: { basis: "premium_received", amount: 620_000 },
      }),
    );

    expect(line.condition).toContain("با ۶۲۰٬۰۰۰ ریال پریمیوم دریافتی:");
    expect(line.entries[0].words).toContain("نسبت به پریمیوم دریافتی");
  });

  it("has no direct answer for a version-2 payload", () => {
    expect(scenarioHeadline(scenarioV3({ headline: null, capital: null }))).toEqual([]);
  });

  it("interpolates the curves exactly on the expiry line and at curve points", () => {
    const data = scenarioV3();
    const rows = scenarioCurveRows(data, 0)!;

    expect(interpolateScenario(rows, 11_200, "d20")).toBe(scenarioProfitLoss(0.12, 20, 0));
    // Between 11,000 and 11,100 the expiry line is straight: halfway is the mean.
    const halfway = (scenarioProfitLoss(0.1, 73, 0) + scenarioProfitLoss(0.11, 73, 0)) / 2;
    expect(interpolateScenario(rows, 11_050, "d73")).toBe(Math.floor(halfway + 1e-6));
    // Below the threshold the long call loses everything paid.
    expect(interpolateScenario(rows, 9_000, "d73")).toBe(scenarioProfitLoss(-0.1, 73, 0));
    expect(interpolateScenario(rows, 1, "d73")).toBe(rows[0].d73);
  });

  it("tells reachable prices by date, the threshold and the extremes of the tab on screen", () => {
    const data = scenarioV3();

    expect(scenarioReachable(data, 0, 10_000)).toBe(true);
    expect(scenarioReachable(data, 0, 10_500)).toBe(false);
    expect(scenarioReachable(data, 20, 11_200)).toBe(true);
    expect(scenarioReachable(data, 20, 12_000)).toBe(false);
    expect(scenarioReachable(scenarioV3({ reach: [] }), 0, 99_999)).toBe(true);
    expect(scenarioThresholdPrice(data.threshold!)).toBe("۱۰٬۵۰۵ ریال یا کمتر");
    expect(scenarioThresholdDistance(data.threshold!)).toBe("۵٫۱٪ بالاتر از امروز");
    expect(
      scenarioThresholdPrice({
        price: 995,
        move: -0.0,
        direction: "at_or_above",
        outcome: "full_loss",
      }),
    ).toBe("۹۹۵ ریال یا بیشتر");
    expect(scenarioExtremes(data, 10).maximum).toEqual(data.extremes![2].maximum);
    expect(scenarioExtremes(data, 10).maximum.feasible).toBe(true);
  });

  it("has no recommendation words in the new wording", () => {
    for (const text of OPTION_ANALYTICS_WORDING)
      for (const word of BANNED) expect(text).not.toContain(word);
  });
});

describe("OptionScenarioCard version 3", () => {
  it("answers the question first, with rial and percent and the sessions it needs", () => {
    render(<OptionAnalyticsCard data={{ version: 3, kind: "Scenario", scenario: scenarioV3() }} />);

    const headline = screen.getByTestId("scenario-headline");
    expect(headline.textContent).toContain("اگر اخابر ۱۲٪ بالا برود (۱۱٬۲۰۰ ریال)");
    expect(headline.textContent).toContain("در سررسید: ");
    expect(headline.textContent).toContain("دست‌کم ۱۱ جلسهٔ معاملاتی");
    expect(screen.getByTestId("option-scenario-card").textContent).toContain(
      "قیمت ورود: ۳۱۰ (سرخط فروش بازار)",
    );
  });

  it("shows the full-loss threshold as a tile and as a marker row at its place in the table", () => {
    render(<OptionScenarioCard data={scenarioV3()} />);

    const tile = screen.getByTestId("scenario-threshold");
    expect(tile.textContent).toContain("زیان کامل در سررسید");
    expect(tile.textContent).toContain("۱۰٬۵۰۵ ریال یا کمتر");
    expect(tile.textContent).toContain("کل ۶۲۰٬۶۲۰ ریال پرداختی از دست می‌رود.");

    const rows = within(screen.getByTestId("scenario-table")).getAllByRole("row").slice(1);
    const markerAt = rows.findIndex(
      (row) => row.getAttribute("data-testid") === "scenario-threshold-row",
    );
    // Rows ascend by price: 10,000 and 10,500 lapse (≤ 10,505), 11,000 is exercised.
    expect(rows[markerAt - 1].textContent).toContain("۱۰٬۵۰۰");
    expect(rows[markerAt + 1].textContent).toContain("۱۱٬۰۰۰");
    expect(rows[markerAt - 1].textContent).toContain("(زیان کامل)");
    expect(
      within(screen.getByTestId("scenario-row-cards")).getByTestId("scenario-threshold-item"),
    ).toBeTruthy();
  });

  it("dims and stars unreachable cells, explains them, and picks the extremes among reachable cells per tab", () => {
    render(<OptionScenarioCard data={scenarioV3()} />);

    const table = screen.getByTestId("scenario-table");
    const infeasible = table.querySelectorAll('[data-feasible="false"]');
    expect(infeasible.length).toBeGreaterThan(0);
    expect(infeasible[0].textContent).toContain("*");
    expect(screen.getByTestId("scenario-infeasible-note").textContent).toContain(
      "بدون احتساب تعطیلات رسمی",
    );

    const maximum = screen.getByTestId("scenario-maximum");
    expect(maximum.textContent).toContain("بیشترین نتیجهٔ شدنی در جدول");
    expect(maximum.textContent).toContain(
      formatSignedMoney(scenarioV3().extremes![1].maximum.profitLoss),
    );

    fireEvent.click(within(screen.getByTestId("scenario-shift-tabs")).getAllByRole("tab")[2]);

    expect(screen.getByTestId("scenario-maximum").textContent).toContain(
      formatSignedMoney(scenarioV3().extremes![2].maximum.profitLoss),
    );
  });

  it("opens the table in percent and switches it to rial", () => {
    render(<OptionScenarioCard data={scenarioV3()} />);
    const toggle = screen.getByTestId("scenario-unit-toggle");
    const [rial, percent] = within(toggle).getAllByRole("button");
    const requestedRow = () =>
      within(screen.getByTestId("scenario-table"))
        .getAllByRole("row")
        .find((item) => item.textContent?.includes("درخواستی"))!;
    const node = scenarioV3().nodes.find(
      (item) => item.move === 0.12 && item.dayOffset === 73 && item.volatilityShift === 0,
    )!;

    // The owner's choice (2026-11-29): percent is the default.
    expect(percent.getAttribute("aria-pressed")).toBe("true");
    expect(requestedRow().textContent).toContain(formatSignedPercent(node.profitLossPercent!));
    expect(screen.getByTestId("scenario-grid").textContent).toContain(
      "سود و زیان (درصد، پس از کارمزد)",
    );

    fireEvent.click(rial);

    expect(rial.getAttribute("aria-pressed")).toBe("true");
    expect(requestedRow().textContent).toContain(formatSignedMoney(node.profitLoss));
    expect(screen.getByTestId("scenario-grid").textContent).toContain(
      "سود و زیان (ریال، پس از کارمزد)",
    );
  });

  it("moves the readout with the slider and never calls the network", () => {
    const fetchSpy = vi.spyOn(globalThis, "fetch");
    render(<OptionScenarioCard data={scenarioV3()} />);

    // The cursor starts at the requested price.
    expect(screen.getByTestId("scenario-readout").textContent).toContain("۱۱٬۲۰۰");
    expect(screen.getByTestId("readout-20").textContent).toContain(
      formatSignedMoney(scenarioProfitLoss(0.12, 20, 0)),
    );
    expect(screen.getByTestId("readout-0").getAttribute("data-reachable")).toBe("false");

    fireEvent.change(screen.getByTestId("scenario-slider"), { target: { value: "9000" } });

    const readout = screen.getByTestId("scenario-readout");
    expect(readout.textContent).toContain("۹٬۰۰۰");
    expect(screen.getByTestId("readout-73").textContent).toContain("زیان کامل");
    expect(screen.getByTestId("readout-73").textContent).toContain(
      formatSignedMoney(scenarioProfitLoss(-0.1, 73, 0)),
    );
    expect(screen.getByTestId("readout-73").textContent).toContain(
      formatSignedPercent(floorPercent(scenarioProfitLoss(-0.1, 73, 0), V3_CAPITAL)),
    );
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it("leaves the historical volatility out of the scenario footer", () => {
    render(<OptionScenarioCard data={scenarioV3()} />);

    const inputs = screen.getByTestId("scenario-inputs").textContent!;
    expect(inputs).toContain("نرخ بدون ریسک");
    expect(inputs).not.toContain("نوسان مدل");
  });

  it("renders a version-2 payload without the new parts", () => {
    const v2 = scenarioV3({
      bandStatus: undefined,
      reach: undefined,
      extremes: undefined,
      threshold: undefined,
      capital: undefined,
      headline: undefined,
      curveMoves: undefined,
      curves: undefined,
    });
    render(<OptionScenarioCard data={v2} />);

    expect(screen.queryByTestId("scenario-headline")).toBeNull();
    expect(screen.queryByTestId("scenario-threshold")).toBeNull();
    expect(screen.queryByTestId("scenario-slider")).toBeNull();
    expect(screen.getByTestId("scenario-inputs").textContent).toContain("نوسان مدل");
  });
});
