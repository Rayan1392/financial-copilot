import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  fundPortfolioAdminApi,
  type FundBackfillReview,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { FundSymbolManualChoices } from "../fund-symbol-manual-choices";

// Change manual-choices: pick a candidate, mark «نماد بورسی ندارد» in bulk, save only after a confirmation.

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: { symbolChoices: vi.fn(), searchInstruments: vi.fn() },
}));

const symbolChoices = vi.mocked(fundPortfolioAdminApi.symbolChoices);

const items: FundBackfillReview[] = [
  {
    name: "تکمیلی پتروشیمی خلیج فارس (پترول)",
    reason: "several-candidates",
    candidates: ["پترول"],
    lines: 2,
    candidateInstruments: [
      {
        tradingInstrumentId: "p-1",
        symbol: "پترول",
        name: "گ.س.وت.ص.پتروشيمي خليج فارس",
        isin: "IRO1IPTR0001",
      },
      {
        tradingInstrumentId: "p-3",
        symbol: "پترول",
        name: "گروه پتروشيمي س. ايرانيان",
        isin: "IRO3IPTZ0001",
      },
    ],
  },
  { name: "گواهی سپرده پیوسته شمش نقره", reason: "no-candidate", candidates: [], lines: 9 },
  { name: "اختیار خ فولاد-1234", reason: "no-candidate", candidates: [], lines: 1 },
];

describe("FundSymbolManualChoices", () => {
  beforeEach(() => symbolChoices.mockReset());

  it("saves a picked candidate and the bulk «نماد بورسی ندارد» after the confirmation", async () => {
    symbolChoices.mockResolvedValue({
      applied: [
        {
          name: items[0].name,
          rule: "manual",
          symbol: "پترول",
          tradingInstrumentId: "p-1",
          lines: 2,
          snapshotRows: 4,
        },
      ],
      noListedSymbol: [items[1].name, items[2].name],
      rejected: [],
      busy: false,
    });
    const onSaved = vi.fn();
    render(<FundSymbolManualChoices items={items} onSaved={onSaved} />);

    fireEvent.click(screen.getByTitle("گ.س.وت.ص.پتروشيمي خليج فارس · IRO1IPTR0001"));
    fireEvent.click(screen.getByLabelText(`انتخاب ${items[1].name}`));
    fireEvent.click(screen.getByLabelText(`انتخاب ${items[2].name}`));
    fireEvent.click(screen.getByRole("button", { name: /برای ۲ انتخاب‌شده/ }));
    fireEvent.click(screen.getByRole("button", { name: /ثبت انتخاب‌ها/ }));
    expect(symbolChoices).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "بله، ثبت شود" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalled());
    expect(symbolChoices).toHaveBeenCalledWith(
      expect.arrayContaining([
        { name: items[0].name, tradingInstrumentId: "p-1", noListedSymbol: false },
        { name: items[1].name, tradingInstrumentId: null, noListedSymbol: true },
        { name: items[2].name, tradingInstrumentId: null, noListedSymbol: true },
      ]),
    );
    expect(screen.getByRole("status").textContent).toContain("ثبت شد");
    expect(screen.queryByText(items[0].name)).toBeNull();
  });
});
