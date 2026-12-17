import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

vi.mock("@/lib/chart/chart.functions", () => ({
  getChartStatus: vi.fn(async () => ({ enabled: true })),
  getChartBars: vi.fn(),
}));

import { ChartLink } from "../chart-link";

describe("ChartLink", () => {
  it("links to the web chart when the API opens the chart", async () => {
    render(<ChartLink symbol="فولاد" />);
    const link = await screen.findByTestId("chart-link");
    expect(link.getAttribute("href")).toBe(`/chart/${encodeURIComponent("فولاد")}`);
    expect(link.textContent).toContain("نمودار");
  });
});
