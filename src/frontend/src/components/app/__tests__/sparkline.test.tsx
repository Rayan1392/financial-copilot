import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Sparkline } from "../sparkline";

describe("Sparkline (Feature 213)", () => {
  it("draws a decorative line oldest to newest, in the market-up color when rising", () => {
    const { container } = render(<Sparkline values={[10, 12, 11, 14]} />);
    const svg = container.querySelector("svg")!;
    expect(svg).toHaveAttribute("aria-hidden", "true");
    expect(svg.getAttribute("class")).toContain("text-market-up");
    const line = svg.querySelector('[data-part="line"]')!.getAttribute("d")!;
    expect(line.match(/[ML]/g)).toHaveLength(4);
    expect(line.startsWith("M0.0,")).toBe(true);
    expect(svg.querySelector('[data-part="area"]')!.getAttribute("class")).toContain(
      "fill-market-up-soft",
    );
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
