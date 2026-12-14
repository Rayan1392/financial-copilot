import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type {
  ImeCoverage,
  ImeProducerDetail,
  ImeProducerListItem,
  ImeProducerListPage,
} from "@/integrations/financial-copilot/ime-admin-client";

const listImeProducers = vi.fn<(filter: unknown) => Promise<ImeProducerListPage>>();
const getImeProducer = vi.fn<(id: string) => Promise<ImeProducerDetail>>();
const getImeCoverage = vi.fn<() => Promise<ImeCoverage>>();
const mapImeProducer = vi.fn();
const reviewImeConflict = vi.fn();
const importImeTrades = vi.fn();
const listImeBulkSuggestions = vi.fn();
const bulkMapImeProducers = vi.fn();

vi.mock("@/integrations/financial-copilot/ime-admin-client", () => ({
  listImeProducers: (filter: unknown) => listImeProducers(filter),
  getImeProducer: (id: string) => getImeProducer(id),
  getImeCoverage: () => getImeCoverage(),
  searchImeCompanies: vi.fn().mockResolvedValue([]),
  mapImeProducer: (id: string, companyId: string) => mapImeProducer(id, companyId),
  disableImeMapping: vi.fn(),
  reviewImeConflict: (id: string, decision: string, note?: string) =>
    reviewImeConflict(id, decision, note),
  importImeTrades: (from: string, to: string, market?: string) => importImeTrades(from, to, market),
  startImeBackfill: vi.fn(),
  listImeBulkSuggestions: () => listImeBulkSuggestions(),
  bulkMapImeProducers: (items: unknown) => bulkMapImeProducers(items),
  IME_BULK_MAPPING_LIMIT: 100,
  cancelImeBackfill: vi.fn(),
}));

const { ImeDataPage } = await import("../ime-data-page");
const { faBillionToman } = await import("../ime-data-format");

function producer(overrides: Partial<ImeProducerListItem> = {}): ImeProducerListItem {
  return {
    id: "p1",
    code: "MSC",
    displayName: "فولاد مبارکه اصفهان",
    status: "Unmapped",
    lastSymbol: "MSC-SLAB-00",
    firstSeenAt: "2026-12-01T10:00:00Z",
    lastSeenAt: "2026-12-13T10:00:00Z",
    company: null,
    soldValueLast90DaysThousandRial: 650_000_000_000,
    tradesLast90Days: 120,
    suggestionCount: 1,
    ...overrides,
  };
}

function detail(item: ImeProducerListItem): ImeProducerDetail {
  return {
    producer: item,
    names: [
      {
        sourceName: item.displayName,
        normalizedName: "فولاد مبارکه اصفهان",
        accepted: item.status !== "Conflict",
        firstSeenAt: item.firstSeenAt,
        lastSeenAt: item.lastSeenAt,
      },
    ],
    mappings: [],
    reviews: [],
    products: [],
    suggestions: [
      {
        companyId: "c1",
        name: "فولاد مبارکه اصفهان",
        companySymbol: "فولاد",
        providerName: "Noavaran",
        externalCompanyId: "123",
        tseSymbol: "فولاد",
      },
    ],
  };
}

function coverage(): ImeCoverage {
  return {
    coverage: {
      firstTradeDate: "2021-03-21",
      lastTradeDate: "2026-12-13",
      lastSuccessfulScheduledDay: "2026-12-13",
      totalTrades: 300_000,
      producers: 410,
      mappedProducers: 35,
      conflictProducers: 2,
      lastDays: [
        {
          tradeDate: "2026-12-13",
          rows: 180,
          soldRows: 120,
          soldValueThousandRial: 90_000_000_000,
          mappedValueThousandRial: 60_000_000_000,
        },
      ],
      recentRequests: [],
      backfillRuns: [],
      backfillMonths: [],
      topUnmappedProducers: [],
    },
    scheduleEnabled: false,
    backfillEnabled: false,
    afternoonRead: "15:00",
    morningRead: "08:00",
    rawBodyRetentionDays: 90,
  };
}

afterEach(() => vi.clearAllMocks());

describe("ImeDataPage (Feature 205 Slice A)", () => {
  it("lists producers and maps one to a suggested company", async () => {
    const item = producer();
    listImeProducers.mockResolvedValue({ total: 1, page: 1, pageSize: 50, items: [item] });
    getImeProducer.mockResolvedValue(detail(item));
    mapImeProducer.mockResolvedValue({ status: "done", reResolvedTrades: 120 });
    render(<ImeDataPage />);

    fireEvent.click(await screen.findByRole("button", { name: "فولاد مبارکه اصفهان" }));
    const mapButton = await screen.findByRole("button", { name: /نگاشت$/ });
    fireEvent.click(mapButton);
    await waitFor(() => expect(mapImeProducer).toHaveBeenCalledWith("p1", "c1"));
    expect(await screen.findByText(/۱۲۰ معامله دوباره نسبت داده شد/)).toBeInTheDocument();
  });

  it("blocks mapping while a name conflict waits and needs a note for «another producer»", async () => {
    const item = producer({ status: "Conflict" });
    listImeProducers.mockResolvedValue({ total: 1, page: 1, pageSize: 50, items: [item] });
    getImeProducer.mockResolvedValue(detail(item));
    reviewImeConflict.mockResolvedValue({ status: "done", reResolvedTrades: 0 });
    render(<ImeDataPage />);

    fireEvent.click(await screen.findByRole("button", { name: "فولاد مبارکه اصفهان" }));
    expect(await screen.findByRole("button", { name: /نگاشت$/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: "تولیدکنندهٔ دیگر" })).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "همان تولیدکننده" }));
    await waitFor(() => expect(reviewImeConflict).toHaveBeenCalledWith("p1", "SameProducer", ""));
  });

  it("shows coverage and imports a typed Shamsi day with Persian digits", async () => {
    listImeProducers.mockResolvedValue({ total: 0, page: 1, pageSize: 50, items: [] });
    getImeCoverage.mockResolvedValue(coverage());
    importImeTrades.mockResolvedValue({
      requestId: "r1",
      status: "Succeeded",
      counts: { rowsReceived: 180, rowsInserted: 180, rowsExisting: 0, rowsRejected: 0 },
      error: null,
    });
    render(<ImeDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "پوشش داده" }));
    fireEvent.click(screen.getByRole("tab", { name: "پوشش داده" }));
    expect(await screen.findByText(/خواندن زمان‌بندی‌شده خاموش است/)).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("از تاریخ"), { target: { value: "۱۴۰۵/۰۹/۲۲" } });
    fireEvent.click(screen.getByRole("button", { name: /بخوان/ }));
    await waitFor(() =>
      expect(importImeTrades).toHaveBeenCalledWith("1405/09/22", "1405/09/22", "Physical"),
    );

    // The export statistics are read through the same form.
    fireEvent.change(screen.getAllByLabelText("بازار")[0], { target: { value: "Export" } });
    fireEvent.click(screen.getByRole("button", { name: /بخوان/ }));
    await waitFor(() =>
      expect(importImeTrades).toHaveBeenLastCalledWith("1405/09/22", "1405/09/22", "Export"),
    );
    expect(await screen.findByText(/^صادراتی:/)).toBeInTheDocument();
  });

  it("confirms the ticked single suggestions in one request", async () => {
    listImeProducers.mockResolvedValue({ total: 0, page: 1, pageSize: 50, items: [] });
    const item = producer();
    listImeBulkSuggestions.mockResolvedValue([
      { producer: item, company: detail(item).suggestions[0] },
    ]);
    bulkMapImeProducers.mockResolvedValue({
      done: 1,
      failed: 0,
      results: [{ producerId: "p1", outcome: "Done", error: null, reResolvedTrades: 120 }],
    });
    render(<ImeDataPage />);

    fireEvent.mouseDown(screen.getByRole("tab", { name: "تأیید گروهی" }));
    fireEvent.click(screen.getByRole("tab", { name: "تأیید گروهی" }));
    fireEvent.click(await screen.findByLabelText("انتخاب همه"));
    fireEvent.click(screen.getByRole("button", { name: /تأیید ۱ نگاشت/ }));
    fireEvent.click(await screen.findByRole("button", { name: "تأیید" }));
    await waitFor(() =>
      expect(bulkMapImeProducers).toHaveBeenCalledWith([{ producerId: "p1", companyId: "c1" }]),
    );
    expect(await screen.findByText(/۱ نگاشت ثبت شد/)).toBeInTheDocument();
  });

  it("shows thousand-rial values in billion toman", () => {
    expect(faBillionToman(650_000_000_000)).toBe("۶۵٬۰۰۰ میلیارد تومان");
    expect(faBillionToman(null)).toBe("—");
  });
});
