import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { MessageList } from "../message-list";
import { ValuationGaugeCards } from "../valuation-gauge-cards";
import type { AssistantChatBlock, AssistantContentResponse } from "@/lib/chat.functions";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  dialPoint,
  formatExactDecimal,
  formatPercent,
  formatRatio2,
  formatRial0,
  formatTehranDate,
  formatTehranDateTime,
  roundDecimalString,
} from "@/lib/chat/valuation-gauges";
import {
  equilibriumCard,
  forwardFixture,
  gaugeResult,
  ratioCard,
  unavailableCard,
} from "./valuation-gauge-fixtures";

vi.mock("@/components/app/follow-symbol-button", () => ({
  FollowSymbolButton: () => null,
}));

describe("valuation gauge formatting", () => {
  it("formats exact decimals in Persian without rounding and keeps the minus sign attached", () => {
    expect(formatExactDecimal("4312.6801")).toBe("۴٬۳۱۲٫۶۸۰۱");
    expect(formatExactDecimal("-12.5")).toBe("‎−۱۲٫۵");
    expect(formatExactDecimal("6")).toBe("۶");
  });

  it.each([
    ["6.999044944", 2, "7.00"],
    ["5.880866117458263", 2, "5.88"],
    ["3.3487316736139543", 2, "3.35"],
    ["7", 2, "7.00"],
    ["1.005", 2, "1.01"],
    ["-0.004", 2, "0.00"],
    ["4120.5", 0, "4121"],
    ["4120.4", 0, "4120"],
    ["-12.5", 0, "-13"],
    [".5", 0, "1"],
    ["123456789012345678901234567890.125", 2, "123456789012345678901234567890.13"],
    ["n/a", 2, "n/a"],
  ] as const)("rounds %s to %i decimals half away from zero", (value, decimals, expected) => {
    expect(roundDecimalString(value, decimals)).toBe(expected);
  });

  it("shows P/E and P/S with two decimals and prices in whole rials", () => {
    expect(formatRatio2("6.999044944")).toBe("۷٫۰۰");
    expect(formatRatio2("59.613521843")).toBe("۵۹٫۶۱");
    expect(formatRial0("4120.5")).toBe("۴٬۱۲۱");
    expect(formatRial0("-12.5")).toBe("‎−۱۳");
  });

  it("signs only positive distances", () => {
    expect(formatPercent("19.0", true)).toBe("‎+۱۹٫۰٪");
    expect(formatPercent("-6.4", true)).toBe("‎−۶٫۴٪");
    expect(formatPercent("0.0", true)).toBe("۰٫۰٪");
    expect(formatPercent("57.4")).toBe("۵۷٫۴٪");
  });

  it("shows Tehran dates in the Persian calendar, with and without the time", () => {
    expect(formatTehranDateTime("2026-11-26T08:10:00Z")).toBe("۱۴۰۵/۰۹/۰۵ ۱۱:۴۰");
    expect(formatTehranDate("2026-11-26T08:10:00Z")).toBe("۱۴۰۵/۰۹/۰۵");
  });

  it("puts 0° at the left end, 90° on top and 180° at the right end", () => {
    const left = dialPoint(0, 100);
    const top = dialPoint(90, 100);
    const right = dialPoint(180, 100);
    expect(left.x).toBeCloseTo(50);
    expect(left.y).toBeCloseTo(142);
    expect(top.x).toBeCloseTo(150);
    expect(top.y).toBeCloseTo(42);
    expect(right.x).toBeCloseTo(250);
  });
});

describe("valuation gauge mapping", () => {
  const content = (extra: Partial<AssistantContentResponse>): AssistantContentResponse =>
    ({
      intent: "ValuationGauges",
      clarificationRequired: false,
      textAnswer: "متن تلگرام و تاریخچه",
      ...extra,
    }) as AssistantContentResponse;

  it("maps the live and the stored answer to the same block", () => {
    const cards = gaugeResult([ratioCard("Pe")]);
    const live = mapAssistantBlock(content({ valuationGaugeCards: cards }), "");
    const stored = mapAssistantBlock(
      JSON.parse(JSON.stringify(content({ valuationGaugeCards: cards }))),
      "متن تلگرام و تاریخچه",
    );
    expect(live.valuationGaugeCards).toEqual(cards);
    expect(stored.valuationGaugeCards).toEqual(live.valuationGaugeCards);
    expect(stored.valuationGaugeCards?.cards[0].insights?.currentBand).toBe(4);
  });

  it("leaves an old answer without cards on its text", () => {
    const block = mapAssistantBlock(content({ valuationGaugeCards: null }), "");
    expect(block.valuationGaugeCards).toBeUndefined();
    expect(block.message).toBe("متن تلگرام و تاریخچه");
  });
});

describe("ValuationGaugeCards ratio card", () => {
  it("draws one P/E card with rounded values, the derived tiles and the history sentence", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(within(card).getByRole("heading", { level: 3 })).toHaveTextContent(
      "گیج P/E شاراک · پتروشیمی شازند",
    );
    expect(screen.queryByRole("heading", { level: 2 })).not.toBeInTheDocument();
    expect(
      within(card).getByRole("img", { name: "P/E شاراک: ۶٫۴۳، بین میانگین و حد بالا" }),
    ).toBeInTheDocument();
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("۶٫۴۳");
    expect(within(card).getByTestId("valuation-gauge-position")).toHaveTextContent(
      "بین میانگین و حد بالا",
    );
    expect(card).toHaveTextContent("میانگین تاریخی۶٫۰۰");
    expect(card).toHaveTextContent("فاصله تا میانگین‎+۷٫۲٪گران‌تر از میانگین");
    expect(card).toHaveTextContent("روزهای ارزان‌تر۵۵٫۴٪زیر بازهٔ امروز");
    expect(within(card).getByTestId("valuation-gauge-history-sentence")).toHaveTextContent(
      "در ۵۵٫۴٪ روزها P/E پایین‌تر از بازهٔ امروز بوده و ۳۱٫۳٪ روزها در همین بازه.",
    );
    expect(card).not.toHaveTextContent("۶٫۴۲۹۱");
  });

  it("raises the band that holds the needle and labels the bounds in their colours", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);

    const bands = screen.getAllByTestId("valuation-gauge-band");
    expect(bands.map((band) => band.hasAttribute("data-active"))).toEqual([
      false,
      false,
      false,
      true,
      false,
      false,
    ]);
    expect(bands[2]).toHaveTextContent("۳۶٫۱٪");
    const min = screen.getByTestId("valuation-gauge-marker-min");
    const average = screen.getByTestId("valuation-gauge-marker-average");
    const max = screen.getByTestId("valuation-gauge-marker-max");
    expect(min).toHaveAttribute("data-color", "var(--gauge-low)");
    expect(average).toHaveAttribute("data-color", "var(--foreground)");
    expect(max).toHaveAttribute("data-color", "var(--gauge-high)");
    expect(min).toHaveTextContent("حد پایین P/E۴٫۰۰");
    expect(average).toHaveTextContent("میانگین P/E۶٫۰۰");
    expect(max).toHaveTextContent("حد بالا P/E۸٫۰۰");
  });

  it("puts the average marker at the top of the dial", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);
    const stem = screen.getByTestId("valuation-gauge-marker-average").querySelector("line");
    expect(Number(stem?.getAttribute("x1"))).toBeCloseTo(170);
    expect(Number(stem?.getAttribute("x2"))).toBeCloseTo(170);
  });

  it("shows a tapped band's range and share in text", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);

    fireEvent.click(screen.getByRole("button", { name: "بازهٔ ۲: ۱۴٫۵٪ روزها" }));
    expect(screen.getByTestId("valuation-gauge-card-Pe")).toHaveTextContent(
      "بازهٔ ۲ · ۴٫۰۰ تا ۵٫۰۰ · ۱۴٫۵٪ روزها",
    );
  });

  it("keeps the guide and every band in the details table", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    const details = card.querySelector("details")!;
    expect(details).not.toHaveAttribute("open");
    expect(within(details).getByText("راهنمای خواندن گیج و جزئیات عددی")).toBeInTheDocument();
    const rows = within(details).getAllByRole("row");
    expect(rows).toHaveLength(7);
    expect(rows[4]).toHaveTextContent("بازهٔ ۴۶٫۰۰ تا ۷٫۰۰۲۶۰۳۱٫۳٪");
    expect(details).toHaveTextContent("محور گیج از ۲٫۰۰ تا ۱۰٫۰۰");
  });

  it("names تحلیل‌اپ with the fetch date only and shows no chip for an available card", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(within(card).getByTestId("valuation-gauge-source")).toHaveTextContent(
      "تحلیل‌اپ · دریافت ۱۴۰۵/۰۹/۰۵",
    );
    expect(card).not.toHaveTextContent("CyclicalWaves");
    expect(card).not.toHaveTextContent("۱۱:۴۰");
    expect(card).toHaveTextContent("P/E یک نسبت بنیادی است، نه توصیهٔ خرید یا فروش.");
    for (const chip of ["ناقص", "قدیمی", "بدون داده"]) {
      expect(within(card).queryByText(chip)).not.toBeInTheDocument();
    }
  });

  it("shows «—» and no needle when there is no current value", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Ps", { current: null })])} />);

    const card = screen.getByTestId("valuation-gauge-card-Ps");
    expect(card).toHaveAttribute("data-state", "Partial");
    expect(within(card).getByText("ناقص")).toBeInTheDocument();
    expect(within(card).queryByTestId("valuation-gauge-needle")).not.toBeInTheDocument();
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("—");
    expect(card).toHaveTextContent("P/S امروز ثبت نشده");
    expect(within(card).queryByTestId("valuation-gauge-history-sentence")).not.toBeInTheDocument();
    expect(card).not.toHaveTextContent("فاصله تا میانگین");
  });

  it("says in text when the needle is pinned to an end of the axis", () => {
    render(
      <ValuationGaugeCards
        data={gaugeResult([
          ratioCard("Pe", { current: "11.2", needleAngle: 180, side: "PinnedAbove" }),
        ])}
      />,
    );
    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(card).toHaveTextContent("نشانگر روی انتهای محور نگه داشته شده است");
    expect(within(card).getByTestId("valuation-gauge-needle")).toHaveAttribute(
      "data-side",
      "PinnedAbove",
    );
    expect(card).toHaveTextContent("‎+۸۶٫۷٪");
    expect(within(card).queryByTestId("valuation-gauge-history-sentence")).not.toBeInTheDocument();
  });

  it("renders a card stored by v1.29.2 without the derived figures", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe", { legacy: true })])} />);

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("۶٫۴۳");
    expect(card).toHaveTextContent("میانگین تاریخی۶٫۰۰");
    expect(card).not.toHaveTextContent("فاصله تا میانگین");
    expect(card).not.toHaveTextContent("روزهای ارزان‌تر");
    expect(within(card).queryByTestId("valuation-gauge-history-sentence")).not.toBeInTheDocument();
    // The active band still follows the needle angle; the table drops the range column.
    expect(screen.getAllByTestId("valuation-gauge-band")[3]).toHaveAttribute("data-active");
    expect(within(card.querySelector("details")!).queryByText("محدوده")).not.toBeInTheDocument();
  });
});

// Change «equilibrium-distance-from-price» (owner, 2026-11-28): distances are measured from today's price and the
// direction is a word, not a sign. A card stored before the change has no distances and keeps its released tiles.
describe("ValuationGaugeCards equilibrium distances from today's price", () => {
  const withDistances = (
    insights: Record<string, string>,
    price = "4120",
    position: "LowerHalf" | "BelowRange" | "AboveRange" = "LowerHalf",
  ) => {
    const base = equilibriumCard();
    return {
      ...base,
      equilibrium: {
        ...base.equilibrium!,
        quote: { ...base.equilibrium!.quote!, price },
        position,
      },
      insights: { priceVsMidpointPercent: "-6.4", priceVsLowerPercent: "8.4", ...insights },
    };
  };

  it("shows the three levels in axis order as «رشد» or «افت» with the level in rials", () => {
    const card = withDistances({
      lowerDistancePercent: "-7.8",
      midpointDistancePercent: "6.8",
      upperDistancePercent: "21.4",
    });
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    const root = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(within(root).getByTestId("valuation-gauge-distance-lower")).toHaveTextContent(
      "تا حد پایین۷٫۸٪ افت۳٬۸۰۰ ریال",
    );
    expect(within(root).getByTestId("valuation-gauge-distance-midpoint")).toHaveTextContent(
      "تا میانه۶٫۸٪ رشد۴٬۴۰۰ ریال",
    );
    expect(within(root).getByTestId("valuation-gauge-distance-upper")).toHaveTextContent(
      "تا حد بالا۲۱٫۴٪ رشد۵٬۰۰۰ ریال",
    );
    expect(root).toHaveTextContent("جایگاهدر نیمهٔ پایین بازه");
    // The released, level-based figures and every sign are gone.
    expect(root).not.toHaveTextContent("تا میانهٔ بازه");
    expect(root).not.toHaveTextContent("بالای حد پایین");
    expect(root).not.toHaveTextContent("+");
    expect(root).not.toHaveTextContent("−۶٫۴");
    expect(within(root).getByTestId("valuation-gauge-distance-note")).toHaveTextContent(
      "درصدها فاصلهٔ قیمت روز تا هر سطح بازه‌اند؛ پیش‌بینی و توصیهٔ سرمایه‌گذاری نیست.",
    );
  });

  it("colours the price band green below the midpoint and red above it, with the dials' tokens", () => {
    const card = withDistances({
      lowerDistancePercent: "-7.8",
      midpointDistancePercent: "6.8",
      upperDistancePercent: "21.4",
    });
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    const fill = screen.getByTestId("valuation-gauge-band-fill");
    const style = fill.getAttribute("style") ?? "";
    expect(style).toContain(
      "var(--gauge-band-1) 0%, var(--gauge-band-2) 25%, var(--gauge-band-3) 50%, " +
        "var(--gauge-band-4) 50%, var(--gauge-band-5) 75%, var(--gauge-band-6) 100%",
    );
    expect(style).not.toContain("--gauge-eq-");
  });

  it("reads every level as a rise below the range, replacing «زیر حد پایین»", () => {
    const card = withDistances(
      {
        lowerDistancePercent: "5.3",
        midpointDistancePercent: "21.9",
        upperDistancePercent: "38.5",
      },
      "3610",
      "BelowRange",
    );
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    const root = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(within(root).getByTestId("valuation-gauge-distance-lower")).toHaveTextContent(
      "تا حد پایین۵٫۳٪ رشد",
    );
    expect(root).not.toHaveTextContent("زیر حد پایین");
  });

  it("says «هم‌سطح» for a level at today's price", () => {
    const card = withDistances({
      lowerDistancePercent: "-7.8",
      midpointDistancePercent: "0.0",
      upperDistancePercent: "21.4",
    });
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    expect(screen.getByTestId("valuation-gauge-distance-midpoint")).toHaveTextContent(
      "تا میانههم‌سطح",
    );
  });

  it("keeps the released tiles and adds no note on a card stored before the change", () => {
    render(<ValuationGaugeCards data={gaugeResult([equilibriumCard()], "اخابر")} />);

    const root = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(root).toHaveTextContent("تا میانهٔ بازه‎−۶٫۴٪");
    expect(within(root).queryByTestId("valuation-gauge-distance-midpoint")).not.toBeInTheDocument();
    expect(within(root).queryByTestId("valuation-gauge-distance-note")).not.toBeInTheDocument();
  });
});

// Change «valuation-gauge-provider-forward»: the provider's own forward ratio, named without a qualifier.
describe("ValuationGaugeCards provider forward value", () => {
  const providerForward = (kind: "Pe" | "Ps" = "Pe") => ({
    value: kind === "Pe" ? "3.82" : "0.86",
    angle: 63.6,
    side: "Inside" as const,
    source: "provider" as const,
  });

  it("draws the dashed needle and names the value «P/E آینده‌نگر» without «برآورد ساپیو»", () => {
    render(
      <ValuationGaugeCards data={gaugeResult([ratioCard("Pe", { forward: providerForward() })])} />,
    );

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    const needle = within(card).getByTestId("valuation-gauge-forward-needle");
    expect(needle).toHaveAttribute("aria-label", "نشانگر خط‌چین: P/E آینده‌نگر ۳٫۸۲");
    expect(needle.querySelector("circle")).not.toBeNull();

    const chip = within(card).getByTestId("valuation-gauge-forward");
    expect(chip).toHaveAttribute("data-source", "provider");
    expect(chip).toHaveTextContent("P/E آینده‌نگر ۳٫۸۲");
    expect(chip).not.toHaveTextContent("برآورد ساپیو");
    expect(within(card).getByTestId("valuation-gauge-dial")).toHaveAttribute(
      "aria-label",
      expect.stringContaining("؛ P/E آینده‌نگر ۳٫۸۲"),
    );

    const method = within(card).getByTestId("valuation-gauge-forward-method");
    expect(method).toHaveAttribute("data-source", "provider");
    expect(method).toHaveTextContent(
      "نشانگر خط‌چین با حلقه P/E آینده‌نگر به محاسبهٔ تحلیل‌اپ است؛ پیش‌بینی قطعی و توصیهٔ سرمایه‌گذاری نیست.",
    );
    expect(method).not.toHaveTextContent("برآورد ساپیو");
    // The current needle is unchanged.
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("۶٫۴۳");
  });

  it("uses the same wording on the P/S card", () => {
    render(
      <ValuationGaugeCards
        data={gaugeResult([ratioCard("Ps", { forward: providerForward("Ps") })])}
      />,
    );

    const card = screen.getByTestId("valuation-gauge-card-Ps");
    expect(within(card).getByTestId("valuation-gauge-forward")).toHaveTextContent(
      "P/S آینده‌نگر ۰٫۸۶",
    );
    expect(within(card).getByTestId("valuation-gauge-forward-method")).toHaveTextContent(
      "P/S آینده‌نگر به محاسبهٔ تحلیل‌اپ است",
    );
  });

  it("treats a stored forward value without a source as the Sapio estimate", () => {
    render(
      <ValuationGaugeCards data={gaugeResult([ratioCard("Pe", { forward: forwardFixture() })])} />,
    );

    const chip = within(screen.getByTestId("valuation-gauge-card-Pe")).getByTestId(
      "valuation-gauge-forward",
    );
    expect(chip).toHaveAttribute("data-source", "sapio");
    expect(chip).toHaveTextContent("P/E آینده‌نگر (برآورد ساپیو) ۵٫۱۲");
  });
});

// Change «valuation-gauge-forward-ratio»: Sapio's forward estimate, never attributed to the provider.
describe("ValuationGaugeCards forward estimate", () => {
  it("draws a dashed needle with a ring, the «(برآورد ساپیو)» chip and the method sentence", () => {
    render(
      <ValuationGaugeCards data={gaugeResult([ratioCard("Pe", { forward: forwardFixture() })])} />,
    );

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    const needle = within(card).getByTestId("valuation-gauge-forward-needle");
    expect(needle).toHaveAttribute("data-side", "Inside");
    expect(needle).toHaveAttribute(
      "aria-label",
      "نشانگر خط‌چین: P/E آینده‌نگر (برآورد ساپیو) ۵٫۱۲",
    );
    expect(needle.querySelector("title")).toHaveTextContent("P/E آینده‌نگر (برآورد ساپیو) ۵٫۱۲");
    expect(needle.querySelector("circle")).not.toBeNull();
    expect(needle.querySelectorAll("line")[1]).toHaveAttribute("stroke-dasharray", "2 3.5");
    // The ring sits at the server angle, outside the bands.
    const ring = dialPoint(63.6, 138 + 21, 170, 168);
    expect(Number(needle.querySelector("circle")!.getAttribute("cx"))).toBeCloseTo(ring.x, 5);
    expect(Number(needle.querySelector("circle")!.getAttribute("cy"))).toBeCloseTo(ring.y, 5);

    expect(within(card).getByTestId("valuation-gauge-forward")).toHaveTextContent(
      "P/E آینده‌نگر (برآورد ساپیو) ۵٫۱۲",
    );
    expect(within(card).getByTestId("valuation-gauge-forward")).not.toHaveTextContent("تحلیل‌اپ");
    expect(within(card).getByTestId("valuation-gauge-dial")).toHaveAttribute(
      "aria-label",
      expect.stringContaining("؛ P/E آینده‌نگر (برآورد ساپیو) ۵٫۱۲"),
    );
    expect(within(card).getByTestId("valuation-gauge-forward-method")).toHaveTextContent(
      "برآورد ساپیو بر پایهٔ فروش ۱۲ ماه اخیر، رشد سالانهٔ ۴ ماه اخیر و میانهٔ حاشیهٔ سود ۸ فصل؛ پیش‌بینی قطعی و توصیهٔ سرمایه‌گذاری نیست.",
    );
    // The current needle and the provider source line are unchanged.
    expect(within(card).getByTestId("valuation-gauge-needle")).toHaveAttribute(
      "data-side",
      "Inside",
    );
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("۶٫۴۳");
    expect(within(card).getByTestId("valuation-gauge-source")).toHaveTextContent("تحلیل‌اپ");
  });

  it("leaves the margin out of the P/S method sentence", () => {
    render(
      <ValuationGaugeCards
        data={gaugeResult([ratioCard("Ps", { forward: forwardFixture("inside", "Ps") })])}
      />,
    );
    const card = screen.getByTestId("valuation-gauge-card-Ps");
    expect(within(card).getByTestId("valuation-gauge-forward")).toHaveTextContent(
      "P/S آینده‌نگر (برآورد ساپیو) ۵٫۱۲",
    );
    const method = within(card).getByTestId("valuation-gauge-forward-method");
    expect(method).toHaveTextContent(
      "برآورد ساپیو بر پایهٔ فروش ۱۲ ماه اخیر و رشد سالانهٔ ۴ ماه اخیر؛",
    );
    expect(method).not.toHaveTextContent("حاشیهٔ سود");
  });

  it.each([
    ["pinnedAbove", "PinnedAbove", "روی انتهای محور نگه داشته شده است", "۱۴٫۲۵"],
    ["pinnedBelow", "PinnedBelow", "روی ابتدای محور نگه داشته شده است", "۱٫۴۰"],
  ] as const)("pins the dashed needle at the axis end when it is %s", (where, side, pin, value) => {
    render(
      <ValuationGaugeCards
        data={gaugeResult([ratioCard("Pe", { forward: forwardFixture(where) })])}
      />,
    );

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    const needle = within(card).getByTestId("valuation-gauge-forward-needle");
    expect(needle).toHaveAttribute("data-side", side);
    expect(needle.getAttribute("aria-label")).toContain(pin);
    expect(within(card).getByTestId("valuation-gauge-forward")).toHaveTextContent(value);
    expect(within(card).getByTestId("valuation-gauge-needle")).toHaveAttribute(
      "data-side",
      "Inside",
    );
  });

  it("draws nothing extra without an estimate", () => {
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe")])} />);
    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(within(card).queryByTestId("valuation-gauge-forward-needle")).not.toBeInTheDocument();
    expect(within(card).queryByTestId("valuation-gauge-forward")).not.toBeInTheDocument();
    expect(within(card).queryByTestId("valuation-gauge-forward-method")).not.toBeInTheDocument();
    expect(card).not.toHaveTextContent("آینده‌نگر");
  });

  it.each([
    ["a value that is not a decimal", { value: "abc" }],
    ["an angle off the dial", { angle: 400 }],
    ["an unknown side", { side: "Sideways" }],
  ])("ignores a malformed estimate with %s and still renders the card", (_, broken) => {
    const forward = { ...forwardFixture(), ...broken } as unknown as ReturnType<
      typeof forwardFixture
    >;
    render(<ValuationGaugeCards data={gaugeResult([ratioCard("Pe", { forward })])} />);

    const card = screen.getByTestId("valuation-gauge-card-Pe");
    expect(within(card).queryByTestId("valuation-gauge-forward-needle")).not.toBeInTheDocument();
    expect(within(card).queryByTestId("valuation-gauge-forward")).not.toBeInTheDocument();
    expect(within(card).getByTestId("valuation-gauge-hero")).toHaveTextContent("۶٫۴۳");
  });

  it("ignores an estimate on the equilibrium card", () => {
    render(
      <ValuationGaugeCards
        data={gaugeResult([{ ...equilibriumCard(), forward: forwardFixture() }])}
      />,
    );
    expect(screen.queryByTestId("valuation-gauge-forward-needle")).not.toBeInTheDocument();
    expect(screen.queryByTestId("valuation-gauge-forward")).not.toBeInTheDocument();
  });
});

describe("ValuationGaugeCards equilibrium card", () => {
  it("shows the price band with the quote, the comparisons and both source lines", () => {
    render(<ValuationGaugeCards data={gaugeResult([equilibriumCard()], "اخابر")} />);

    const card = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(within(card).getByTestId("valuation-gauge-needle")).toHaveTextContent("۴٬۱۲۰ ریال");
    expect(
      within(card).getByRole("img", {
        name: "بازهٔ قیمت تعادلی اخابر: قیمت بازار ۴٬۱۲۰ ریال، در نیمهٔ پایین بازه",
      }),
    ).toBeInTheDocument();
    expect(card).toHaveTextContent("حد پایین۳٬۸۰۰");
    expect(card).toHaveTextContent("میانه۴٬۴۰۰");
    expect(card).toHaveTextContent("حد بالا۵٬۰۰۰");
    expect(card).toHaveTextContent("جایگاهدر نیمهٔ پایین بازه");
    expect(card).toHaveTextContent("تا میانهٔ بازه‎−۶٫۴٪");
    expect(card).toHaveTextContent("بالای حد پایین‎+۸٫۴٪");
    // Owner, 2026-11-26: no provider name on the price line and no «بازه:» prefix on the range line.
    expect(within(card).getByTestId("valuation-gauge-quote-source").textContent).toBe(
      "قیمت: آخرین روز معاملاتی · ۱۴۰۵/۰۹/۰۴ ۱۲:۳۰",
    );
    expect(within(card).getByTestId("valuation-gauge-source").textContent).toBe(
      "تحلیل‌اپ · دریافت ۱۴۰۵/۰۹/۰۵",
    );
    expect(card).not.toHaveTextContent("NoavaranAmin");
    expect(card).not.toHaveTextContent("نوآوران امین");
  });

  it("places the pin at the server angle on the linear track", () => {
    render(<ValuationGaugeCards data={gaugeResult([equilibriumCard()], "اخابر")} />);
    // 48° of 180° → 26.67٪ along the track.
    expect(screen.getByTestId("valuation-gauge-needle").style.left).toContain(
      String(48 / 180).slice(0, 6),
    );
  });

  it("rests the pin at the upper end with a dashed stem when the price is above the range", () => {
    const base = equilibriumCard();
    const card = {
      ...base,
      equilibrium: {
        ...base.equilibrium!,
        quote: { ...base.equilibrium!.quote!, price: "5600" },
        position: "AboveRange" as const,
      },
      geometry: {
        ...base.geometry!,
        needle: { angle: 180, value: "5600", side: "PinnedAbove" as const },
      },
      insights: { priceVsMidpointPercent: "27.3", priceVsLowerPercent: "47.4" },
    };
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    const pin = screen.getByTestId("valuation-gauge-needle");
    expect(pin).toHaveAttribute("data-side", "PinnedAbove");
    // The full track length (factor 1); jsdom may reorder the calc() terms.
    expect(pin.style.left).toMatch(/(\+ 1 \* \(100% - 1\.5rem\)|\* 1\))\)?$/);
    expect(pin).toHaveTextContent("۵٬۶۰۰ ریال");
    expect(pin.querySelector(".border-dashed")).not.toBeNull();
    expect(screen.getByTestId("valuation-gauge-card-Equilibrium")).toHaveTextContent(
      "جایگاهبالاتر از بازهٔ تعادلی",
    );
  });

  // OQ-137 (owner, 2026-11-26): below the lower bound the tile reads «زیر حد پایین» with the absolute value.
  it("says «زیر حد پایین» with the absolute value when the price is below the range", () => {
    const base = equilibriumCard();
    const card = {
      ...base,
      equilibrium: {
        ...base.equilibrium!,
        quote: { ...base.equilibrium!.quote!, price: "3610" },
        position: "BelowRange" as const,
      },
      geometry: {
        ...base.geometry!,
        needle: { angle: 0, value: "3610", side: "PinnedBelow" as const },
      },
      insights: { priceVsMidpointPercent: "-18.0", priceVsLowerPercent: "-5.0" },
    };
    render(<ValuationGaugeCards data={gaugeResult([card], "اخابر")} />);

    const tile = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(tile).toHaveTextContent("زیر حد پایین۵٫۰٪");
    expect(tile).not.toHaveTextContent("بالای حد پایین");
    expect(tile).not.toHaveTextContent("حد پایین‎−");
  });

  it("shows the range only when the quote is unavailable", () => {
    render(<ValuationGaugeCards data={gaugeResult([equilibriumCard(false)], "اخابر")} />);

    const card = screen.getByTestId("valuation-gauge-card-Equilibrium");
    expect(within(card).queryByTestId("valuation-gauge-needle")).not.toBeInTheDocument();
    expect(card).toHaveTextContent("در دسترس نیست؛ فقط بازه نمایش داده شده است");
    expect(within(card).queryByTestId("valuation-gauge-quote-source")).not.toBeInTheDocument();
    expect(within(card).getByText("ناقص")).toBeInTheDocument();
  });
});

describe("ValuationGaugeCards answer layout", () => {
  const trio = () =>
    gaugeResult([
      ratioCard("Pe"),
      unavailableCard("Ps", "Stale", "stale_snapshot"),
      unavailableCard("Equilibrium"),
    ]);

  it("keeps the requested order and names the card that has no data", () => {
    render(<ValuationGaugeCards data={trio()} />);

    const cards = screen.getAllByTestId(/^valuation-gauge-card-/);
    expect(cards.map((card) => card.dataset.testid)).toEqual([
      "valuation-gauge-card-Pe",
      "valuation-gauge-card-Ps",
      "valuation-gauge-card-Equilibrium",
    ]);
    expect(screen.getByRole("heading", { level: 2 })).toHaveTextContent(
      "گیج‌های ارزش‌گذاری شاراک پتروشیمی شازند",
    );
    // The shared heading names the company once; the cards do not repeat it.
    expect(within(cards[0]).getByRole("heading", { level: 3 })).toHaveTextContent(/^گیج P\/E$/);
    expect(cards[1]).toHaveTextContent("دادهٔ منبع قدیمی است");
    expect(cards[1]).toHaveTextContent("تحلیل‌اپ · دریافت ۱۴۰۵/۰۸/۲۹");
    expect(within(cards[1]).getByText("قدیمی")).toBeInTheDocument();
    expect(cards[2]).toHaveTextContent("داده‌ای ثبت نشده است");
    expect(within(cards[1]).queryByRole("img")).not.toBeInTheDocument();
  });

  it("offers a segmented control that shows one card at a time on a narrow message", () => {
    render(<ValuationGaugeCards data={trio()} />);

    const tabs = within(screen.getByRole("tablist", { name: "نوع گیج" })).getAllByRole("tab");
    expect(tabs.map((tab) => tab.textContent)).toEqual(["P/E", "P/S", "قیمت تعادلی"]);
    expect(tabs.map((tab) => tab.getAttribute("aria-selected"))).toEqual([
      "true",
      "false",
      "false",
    ]);
    const panels = screen.getAllByRole("tabpanel", { hidden: true });
    expect(panels.map((panel) => panel.classList.contains("hidden"))).toEqual([false, true, true]);
    expect(panels[1]).toHaveAttribute("aria-labelledby", tabs[1].id);

    fireEvent.click(tabs[2]);
    expect(tabs[2]).toHaveAttribute("aria-selected", "true");
    expect(panels.map((panel) => panel.classList.contains("hidden"))).toEqual([true, true, false]);

    // Right to left: the left arrow moves to the next tab and wraps around.
    fireEvent.keyDown(tabs[2], { key: "ArrowLeft" });
    expect(tabs[0]).toHaveAttribute("aria-selected", "true");
    expect(tabs[0]).toHaveFocus();
    fireEvent.keyDown(tabs[0], { key: "ArrowRight" });
    expect(tabs[2]).toHaveAttribute("aria-selected", "true");
    expect(tabs.map((tab) => tab.tabIndex)).toEqual([-1, -1, 0]);
  });
});

describe("MessageList with valuation gauge cards", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "متن تلگرام و تاریخچه",
    intent: "ValuationGauges",
    replyLanguage: "fa",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  const renderBlock = (content: AssistantChatBlock) =>
    render(
      <MessageList
        messages={[{ id: "m1", role: "assistant", content, created_at: "2026-11-26T00:00:00Z" }]}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

  it("shows the cards instead of their text", () => {
    renderBlock(block({ valuationGaugeCards: gaugeResult([ratioCard("Pe")]) }));

    expect(screen.getByTestId("valuation-gauge-cards")).toBeInTheDocument();
    expect(screen.queryByText("متن تلگرام و تاریخچه")).not.toBeInTheDocument();
  });

  it("shows the text of an answer without cards", () => {
    renderBlock(block({}));

    expect(screen.queryByTestId("valuation-gauge-cards")).not.toBeInTheDocument();
    expect(screen.getByText("متن تلگرام و تاریخچه")).toBeInTheDocument();
  });
});
