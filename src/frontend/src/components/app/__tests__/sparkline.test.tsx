import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Sparkline } from "../sparkline";

describe("Sparkline (Feature 213)", () => {
  it("draws a decorative line oldest to newest, in the market-up color when rising", () => {
    const { container } = render(<Sparkline values={[10, 12, 11, 14]} />);
    const svg = container.querySelector("svg")!;
    expect(svg).toHaveAttribute("aria-hidden", "true");
    expect(svg.getAttribute("class")).toContain("text-market-up");
    const points = svg.querySelector("polyline")!.getAttribute("points")!.split(" ");
    expect(points).toHaveLength(4);
    expect(Number(points[0].split(",")[0])).toBeLessThan(Number(points[3].split(",")[0]));
  });

  it("uses the market-down color when falling", () => {
    const { container } = render(<Sparkline values={[14, 10]} />);
    expect(container.querySelector("svg")!.getAttribute("class")).toContain("text-market-down");
  });

  it("draws nothing without at least two points", () => {
    expect(render(<Sparkline values={[1]} />).container).toBeEmptyDOMElement();
    expect(render(<Sparkline values={null} />).container).toBeEmptyDOMElement();
  });
});
