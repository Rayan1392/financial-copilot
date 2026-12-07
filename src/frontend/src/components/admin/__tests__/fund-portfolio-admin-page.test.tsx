import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  fundPortfolioAdminApi,
  type FundImportPreview,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { loadChoiceDraft } from "@/lib/fund-portfolio/choice-draft";
import { guessMainName, initialChoices } from "@/lib/fund-portfolio/import-choices";
import { FundPortfolioAdminPage } from "../fund-portfolio-admin-page";

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children }: { children: React.ReactNode }) => <a href="#">{children}</a>,
}));

// Feature 187: the «دسته‌بندی صندوق‌ها» panel on the same page has no classification yet.
vi.mock("@/integrations/financial-copilot/fund-categories-admin-client", () => ({
  fundCategoriesAdminApi: {
    get: vi.fn().mockResolvedValue({
      universe: 0,
      classified: 0,
      notYetClassified: 0,
      categories: [],
      sources: [],
      rows: [],
      totalRows: 0,
    }),
    dryRun: vi.fn(),
    apply: vi.fn(),
    override: vi.fn(),
  },
}));

// Change codal-fetch: the «دریافت از کدال» panel on the same page has no run yet.
vi.mock("@/integrations/financial-copilot/fund-portfolio-codal-client", () => ({
  fundPortfolioCodalApi: {
    latest: vi.fn().mockResolvedValue(undefined),
    run: vi.fn(),
    start: vi.fn(),
    funds: vi.fn(),
    schedule: vi
      .fn()
      .mockResolvedValue({ enabled: false, firstDay: 5, lastDay: 25, hourTehran: 10 }),
    setCodalSymbol: vi.fn(),
  },
  isActiveRun: () => false,
  SCHEDULE_REQUESTER: "schedule",
}));

vi.mock("@/integrations/financial-copilot/fund-portfolio-admin-client", () => ({
  fundPortfolioAdminApi: {
    preview: vi.fn(),
    confirm: vi.fn(),
    fundContext: vi.fn(),
    funds: vi.fn(),
    fund: vi.fn(),
    updateFund: vi.fn(),
    searchInstruments: vi.fn(),
    reprocess: vi.fn(),
  },
}));

const fund = {
  fundId: "fund-1",
  nameInReports: "صندوق سرمایه گذاری اهرمی کاریزما",
  officialName: "اهرمی کاریزما",
  symbol: "اهرم",
  tradingInstrumentId: "inst-1",
  aliases: ["اهرم"],
};

function preview(overrides: Partial<FundImportPreview> = {}): FundImportPreview {
  return {
    previewId: "preview-1",
    expiresAtUtc: "2026-12-02T11:00:00Z",
    originalFileName: "ahrom.xlsx",
    sizeBytes: 160_151,
    fileSha256: "ABC",
    fundNameInReport: "صندوق سرمایه گذاری اهرمی کاریزما",
    periodEndJalali: "1405/08/30",
    periodEndDate: "2026-11-21",
    totalAssets: 480_985_188_738_522,
    totalAssetsSource: "FormulaDenominator",
    proposedFund: fund,
    alreadyImported: null,
    existingMonth: null,
    previousMonthOnFile: false,
    sections: {
      equityRows: 112,
      heldAtMonthEnd: 104,
      shares: 108,
      rights: 3,
      options: 1,
      commodityCertificates: 0,
      fundUnits: 0,
      fixedIncome: 1,
      deposits: 9,
    },
    changes: { newEntries: 6, fullExits: 8, increases: 41, decreases: 47, unchanged: 10 },
    checks: [
      {
        code: "ROW_RECONCILIATION",
        status: "ok",
        message: "اول دوره + خرید − فروش = پایان دوره در همهٔ 113 ردیف",
        count: 113,
      },
      {
        code: "BONUS_SHARES",
        status: "warning",
        message: "خرید با بهای صفر: صنعتی مینو",
        count: 1,
      },
    ],
    issues: [],
    unresolved: [
      {
        rawName: "بیمه زندگی کاریزما",
        normalizedName: "بیمه زندگی کاریزما",
        kind: "OrdinaryEquity",
        change: "NewEntry",
        endingWeight: 0.003,
        endingValue: 1_560_000_000_000,
      },
      {
        rawName: "بیمه زندگی کاریزما50%تادیه",
        normalizedName: "بیمه زندگی کاریزما50%تادیه",
        kind: "OrdinaryEquity",
        change: "FullExit",
        endingWeight: null,
        endingValue: null,
      },
    ],
    sheets: ["سهام", "سپرده"],
    canConfirm: true,
    ...overrides,
  };
}

function chooseFile() {
  const input = screen.getByTestId("fund-portfolio-file");
  fireEvent.change(input, { target: { files: [new File(["x"], "ahrom.xlsx")] } });
}

describe("FundPortfolioAdminPage", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    window.localStorage.clear();
    vi.mocked(fundPortfolioAdminApi.funds).mockResolvedValue([
      {
        fund,
        monthsOnFile: 1,
        lastPeriodEnd: "2026-11-21",
        lastPeriodEndJalali: "1405/08/30",
        unresolvedLinesInLastReport: 2,
      },
    ]);
  });

  it("shows the preview with its checks and the names that need a symbol", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
    render(<FundPortfolioAdminPage />);
    chooseFile();

    expect(await screen.findByTestId("fund-portfolio-preview")).toBeInTheDocument();
    expect(screen.getByText(/۴۸٬۰۹۹ میلیارد تومان/)).toBeInTheDocument();
    expect(screen.getByText(/خرید با بهای صفر/)).toBeInTheDocument();
    expect(screen.getByText("نام‌های بدون نماد (۲)")).toBeInTheDocument();
    // The partly paid line starts as a link to its main name.
    expect(screen.getByLabelText("نام اصلی بیمه زندگی کاریزما50%تادیه")).toHaveValue(
      "بیمه زندگی کاریزما",
    );
    expect(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" })).toBeEnabled();
  });

  it("accepts old .xls workbooks as well as .xlsx (BUG-116)", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
    render(<FundPortfolioAdminPage />);

    const input = screen.getByTestId("fund-portfolio-file");
    expect(input.getAttribute("accept")?.split(",")).toEqual(
      expect.arrayContaining([".xlsx", ".xls", "application/vnd.ms-excel"]),
    );
    expect(screen.getByText(/فایل ‎.xlsx‎ یا ‎.xls‎ را اینجا رها کنید/)).toBeInTheDocument();
    fireEvent.change(input, { target: { files: [new File(["x"], "hoorsan.xls")] } });
    expect(await screen.findByTestId("fund-portfolio-preview")).toBeInTheDocument();
  });

  it("sends the fund and the link choice, then shows the outcome", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
    vi.mocked(fundPortfolioAdminApi.confirm).mockResolvedValue({
      outcome: "Imported",
      reportId: "report-1",
      fundId: "fund-1",
      revision: 1,
      lineCount: 113,
      unresolvedCount: 1,
      message: null,
    });
    render(<FundPortfolioAdminPage />);
    chooseFile();
    fireEvent.click(await screen.findByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

    await waitFor(() => expect(fundPortfolioAdminApi.confirm).toHaveBeenCalled());
    expect(fundPortfolioAdminApi.confirm).toHaveBeenCalledWith("preview-1", {
      fundId: "fund-1",
      newFund: null,
      unlistedFund: null,
      mappings: [
        {
          rawName: "بیمه زندگی کاریزما50%تادیه",
          tradingInstrumentId: null,
          linkedName: "بیمه زندگی کاریزما",
        },
      ],
      replaceExisting: false,
    });
    expect(await screen.findByRole("status")).toHaveTextContent("گزارش ثبت شد: ۱۱۳ ردیف");
  });

  it("BUG-095: a commodity line starts as «نماد بورسی ندارد», and the choice is sent as such", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(
      preview({
        unresolved: [
          {
            rawName: "شمش طلا",
            normalizedName: "شمش طلا",
            kind: "CommodityCertificate",
            change: "NewEntry",
            endingWeight: 0.01,
            endingValue: 1_000,
            noListedSymbolByDefault: true,
          },
          {
            rawName: "سهم بی نماد",
            normalizedName: "سهم بی نماد",
            kind: "OrdinaryEquity",
            change: "NewEntry",
            endingWeight: 0.01,
            endingValue: 1_000,
          },
        ],
      }),
    );
    vi.mocked(fundPortfolioAdminApi.confirm).mockResolvedValue({
      outcome: "Imported",
      reportId: "report-1",
      fundId: "fund-1",
      revision: 1,
      lineCount: 2,
      unresolvedCount: 0,
      message: null,
    });
    render(<FundPortfolioAdminPage />);
    chooseFile();

    expect(await screen.findByLabelText("نوع نگاشت شمش طلا")).toHaveValue("none");
    expect(screen.getByLabelText("نوع نگاشت سهم بی نماد")).toHaveValue("symbol");
    fireEvent.change(screen.getByLabelText("نوع نگاشت سهم بی نماد"), {
      target: { value: "none" },
    });
    fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

    await waitFor(() => expect(fundPortfolioAdminApi.confirm).toHaveBeenCalled());
    expect(vi.mocked(fundPortfolioAdminApi.confirm).mock.calls[0][1].mappings).toEqual([
      { rawName: "شمش طلا", tradingInstrumentId: null, linkedName: null, noListedSymbol: true },
      { rawName: "سهم بی نماد", tradingInstrumentId: null, linkedName: null, noListedSymbol: true },
    ]);
  });

  it("asks for a replace when the month already exists", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
    vi.mocked(fundPortfolioAdminApi.confirm)
      .mockRejectedValueOnce(
        new FinancialCopilotApiError(
          "گزارش این ماه ثبت شده است.",
          409,
          undefined,
          undefined,
          "MONTH_EXISTS",
        ),
      )
      .mockResolvedValueOnce({
        outcome: "Replaced",
        reportId: "r2",
        fundId: "fund-1",
        revision: 2,
        lineCount: 113,
        unresolvedCount: 0,
        message: null,
      });
    render(<FundPortfolioAdminPage />);
    chooseFile();
    fireEvent.click(await screen.findByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

    const replace = await screen.findByRole("button", { name: "جایگزینی گزارش آبان ۱۴۰۵" });
    fireEvent.click(replace);
    await waitFor(() =>
      expect(fundPortfolioAdminApi.confirm).toHaveBeenLastCalledWith(
        "preview-1",
        expect.objectContaining({ replaceExisting: true }),
      ),
    );
    expect(await screen.findByRole("status")).toHaveTextContent("گزارش جایگزین شد");
  });

  describe("change unlisted-funds", () => {
    const pishro = "صندوق سرمایه گذاری مشترک پیشرو مفید";
    const unlistedPreview = () =>
      preview({
        fundNameInReport: pishro,
        proposedFund: null,
        suggestedShortName: "پیشرو مفید",
      });

    it("«این صندوق نماد بورسی ندارد» swaps the symbol search for name, Codal symbol and other names", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(unlistedPreview());
      vi.mocked(fundPortfolioAdminApi.fundContext).mockResolvedValue({
        fundId: null,
        existingMonth: null,
        previousMonthOnFile: false,
        checks: [],
        issues: [],
      });
      vi.mocked(fundPortfolioAdminApi.confirm).mockResolvedValue({
        outcome: "Imported",
        reportId: "r1",
        fundId: "fund-9",
        revision: 1,
        lineCount: 113,
        unresolvedCount: 0,
        message: null,
      });
      render(<FundPortfolioAdminPage />);
      chooseFile();

      fireEvent.click(await screen.findByLabelText("این صندوق نماد بورسی ندارد"));
      expect(screen.getByTestId("unlisted-fund-fields")).toBeInTheDocument();
      expect(screen.getByLabelText("نام صندوق")).toHaveValue(pishro);
      expect(screen.getByLabelText("نام‌های دیگر")).toHaveValue("پیشرو مفید");
      fireEvent.change(screen.getByLabelText("نماد کدال"), { target: { value: "پیشرو سهام" } });
      fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

      await waitFor(() => expect(fundPortfolioAdminApi.confirm).toHaveBeenCalled());
      expect(fundPortfolioAdminApi.confirm).toHaveBeenCalledWith(
        "preview-1",
        expect.objectContaining({
          fundId: null,
          newFund: null,
          unlistedFund: {
            fundName: pishro,
            codalSymbol: "پیشرو سهام",
            officialName: null,
            aliases: ["پیشرو مفید"],
          },
        }),
      );
    });

    it("a fund already registered is offered instead", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(unlistedPreview());
      vi.mocked(fundPortfolioAdminApi.fundContext).mockResolvedValue({
        fundId: "fund-1",
        existingMonth: null,
        previousMonthOnFile: false,
        checks: [],
        issues: [],
      });
      vi.mocked(fundPortfolioAdminApi.confirm).mockRejectedValueOnce(
        new FinancialCopilotApiError(
          "این صندوق از قبل با نام «اهرم» ثبت شده؛ آن را انتخاب کنید.",
          409,
          undefined,
          undefined,
          "FUND_EXISTS",
          { existingFundId: "fund-1" },
        ),
      );
      render(<FundPortfolioAdminPage />);
      chooseFile();
      fireEvent.click(await screen.findByLabelText("این صندوق نماد بورسی ندارد"));
      fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

      fireEvent.click(await screen.findByRole("button", { name: "انتخاب همین صندوق" }));

      expect(screen.getByRole("combobox", { name: "صندوق" })).toHaveValue("fund-1");
      await waitFor(() =>
        expect(fundPortfolioAdminApi.fundContext).toHaveBeenCalledWith("preview-1", "fund-1"),
      );
    });
  });

  describe("change fund-selection-by-symbol (BUG-101)", () => {
    const sibling = {
      ...fund,
      fundId: "fund-2",
      officialName: "اهرمی کاریزما ۲",
      symbol: "اهرم۲",
      tradingInstrumentId: "inst-2",
      aliases: [],
    };
    const summary = (item: typeof fund) => ({
      fund: item,
      monthsOnFile: 1,
      lastPeriodEnd: "2026-11-21",
      lastPeriodEndJalali: "1405/08/30",
      unresolvedLinesInLastReport: 0,
    });
    const existingMonth = {
      reportId: "r1",
      fundId: "fund-1",
      periodEndJalali: "1405/08/30",
      periodEndDate: "2026-11-21",
      revision: 1,
      isActive: true,
      fileSha256: "OLD",
    };

    beforeEach(() => {
      vi.mocked(fundPortfolioAdminApi.funds).mockResolvedValue([summary(fund), summary(sibling)]);
    });

    it("a fund chosen by hand drops the other fund's «replace» and is sent as chosen", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview({ existingMonth }));
      vi.mocked(fundPortfolioAdminApi.fundContext).mockResolvedValue({
        fundId: "fund-2",
        existingMonth: null,
        previousMonthOnFile: true,
        checks: [
          {
            code: "PREVIOUS_MONTH",
            status: "ok",
            message: "ابتدای این گزارش با پایان گزارش ماه قبل یکی است",
            count: null,
          },
        ],
        issues: [],
      });
      vi.mocked(fundPortfolioAdminApi.confirm).mockResolvedValue({
        outcome: "Imported",
        reportId: "report-2",
        fundId: "fund-2",
        revision: 1,
        lineCount: 113,
        unresolvedCount: 0,
        message: null,
      });
      render(<FundPortfolioAdminPage />);
      chooseFile();
      expect(
        await screen.findByRole("button", { name: "جایگزینی گزارش آبان ۱۴۰۵" }),
      ).toBeInTheDocument();
      await screen.findAllByRole("option", { name: /اهرم۲/u });

      fireEvent.change(screen.getByRole("combobox", { name: "صندوق" }), {
        target: { value: "fund-2" },
      });

      const register = await screen.findByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" });
      expect(fundPortfolioAdminApi.fundContext).toHaveBeenCalledWith("preview-1", "fund-2");
      expect(
        screen.getByText("انتخاب دستی: گزارش برای همین صندوق ثبت می‌شود."),
      ).toBeInTheDocument();
      expect(
        screen.getByText("ابتدای این گزارش با پایان گزارش ماه قبل یکی است"),
      ).toBeInTheDocument();
      fireEvent.click(register);
      await waitFor(() =>
        expect(fundPortfolioAdminApi.confirm).toHaveBeenCalledWith(
          "preview-1",
          expect.objectContaining({ fundId: "fund-2", newFund: null, replaceExisting: false }),
        ),
      );
    });

    it("several funds with the report's name: nothing is chosen until the admin picks a symbol", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(
        preview({ proposedFund: null, fundCandidates: [fund, sibling] }),
      );
      render(<FundPortfolioAdminPage />);
      chooseFile();

      expect(await screen.findByText(/نام این گزارش با چند صندوق یکی است/u)).toHaveTextContent(
        "اهرم، اهرم۲",
      );
      expect(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" })).toBeDisabled();
      expect(screen.queryByRole("button", { name: /جایگزینی/u })).not.toBeInTheDocument();
    });
  });

  it("does not let a blocked file be confirmed", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(
      preview({
        canConfirm: false,
        unresolved: [],
        checks: [
          {
            code: "PERIOD_NOT_FOUND",
            status: "error",
            message: "تاریخ «برای ماه منتهی به …» پیدا نشد.",
            count: null,
          },
        ],
      }),
    );
    render(<FundPortfolioAdminPage />);
    chooseFile();

    expect(await screen.findByText(/پیدا نشد\./)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /ثبت گزارش/ })).toBeDisabled();
  });

  it("shows the reader's refusal of a file that is not a workbook", async () => {
    vi.mocked(fundPortfolioAdminApi.preview).mockRejectedValue(
      new FinancialCopilotApiError("The file is not a readable .xlsx workbook.", 400),
    );
    render(<FundPortfolioAdminPage />);
    chooseFile();

    expect(await screen.findByRole("alert")).toHaveTextContent("not a readable");
  });

  describe("BUG-093: the admin's choices survive", () => {
    const confirmed = {
      outcome: "Imported" as const,
      reportId: "report-1",
      fundId: "fund-1",
      revision: 1,
      lineCount: 113,
      unresolvedCount: 0,
      message: null,
    };
    const mainLine = "نام اصلی بیمه زندگی کاریزما50%تادیه";

    it("an expired preview: the same file is previewed again and confirmed with the choices", async () => {
      vi.mocked(fundPortfolioAdminApi.preview)
        .mockResolvedValueOnce(preview())
        .mockResolvedValueOnce(preview({ previewId: "preview-2" }));
      vi.mocked(fundPortfolioAdminApi.confirm)
        .mockRejectedValueOnce(
          new FinancialCopilotApiError(
            "مهلت پیش‌نمایش (۳۰ دقیقه) تمام شده است؛ فایل را دوباره بارگذاری کنید.",
            410,
            undefined,
            undefined,
            "PREVIEW_EXPIRED",
          ),
        )
        .mockResolvedValueOnce(confirmed);
      render(<FundPortfolioAdminPage />);
      chooseFile();
      fireEvent.change(await screen.findByLabelText(mainLine), {
        target: { value: "بیمه زندگی" },
      });
      fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

      expect(await screen.findByRole("status")).toHaveTextContent("گزارش ثبت شد");
      expect(fundPortfolioAdminApi.preview).toHaveBeenCalledTimes(2);
      expect(fundPortfolioAdminApi.confirm).toHaveBeenLastCalledWith(
        "preview-2",
        expect.objectContaining({
          mappings: [
            {
              rawName: "بیمه زندگی کاریزما50%تادیه",
              tradingInstrumentId: null,
              linkedName: "بیمه زندگی",
            },
          ],
        }),
      );
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("another refusal is not retried and the choices stay on the page", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
      vi.mocked(fundPortfolioAdminApi.confirm).mockRejectedValueOnce(
        new FinancialCopilotApiError(
          "نام مستعار تکراری است.",
          409,
          undefined,
          undefined,
          "ALIAS_TAKEN",
        ),
      );
      render(<FundPortfolioAdminPage />);
      chooseFile();
      fireEvent.change(await screen.findByLabelText(mainLine), {
        target: { value: "بیمه زندگی" },
      });
      fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));

      expect(await screen.findByRole("alert")).toHaveTextContent("نام مستعار تکراری است.");
      expect(fundPortfolioAdminApi.preview).toHaveBeenCalledTimes(1);
      expect(screen.getByLabelText(mainLine)).toHaveValue("بیمه زندگی");
    });

    it("the same file again restores the saved choices, and a confirm clears them", async () => {
      vi.mocked(fundPortfolioAdminApi.preview).mockResolvedValue(preview());
      vi.mocked(fundPortfolioAdminApi.confirm).mockResolvedValue(confirmed);
      const first = render(<FundPortfolioAdminPage />);
      chooseFile();
      fireEvent.change(await screen.findByLabelText(mainLine), {
        target: { value: "بیمه زندگی" },
      });
      first.unmount(); // the page is closed or reloaded

      render(<FundPortfolioAdminPage />);
      chooseFile();
      expect(await screen.findByLabelText(mainLine)).toHaveValue("بیمه زندگی");
      expect(screen.getByText(/انتخاب قبلی شما برای این فایل برگردانده شد/)).toBeInTheDocument();

      fireEvent.click(screen.getByRole("button", { name: "ثبت گزارش آبان ۱۴۰۵" }));
      expect(await screen.findByRole("status")).toHaveTextContent("گزارش ثبت شد");
      expect(loadChoiceDraft("ABC")).toEqual({});
    });
  });
});

describe("import choices", () => {
  it("guesses the main name of a partly paid line", () => {
    expect(guessMainName("بیمه زندگی کاریزما50%تادیه")).toBe("بیمه زندگی کاریزما");
    expect(guessMainName("فولاد (۵۰٪ تادیه)")).toBe("فولاد");
    expect(guessMainName("فولاد مبارکه")).toBe("فولاد مبارکه");
  });

  it("starts partly paid lines as links and others as symbol pickers", () => {
    const choices = initialChoices(preview().unresolved);
    expect(choices["بیمه زندگی کاریزما"]).toEqual({ mode: "symbol", instrument: null });
    expect(choices["بیمه زندگی کاریزما50%تادیه"]).toEqual({
      mode: "link",
      linkedName: "بیمه زندگی کاریزما",
    });
  });
});
