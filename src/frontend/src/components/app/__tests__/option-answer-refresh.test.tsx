import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { AnswerDensityContext } from "@/components/app/answer-density";
import {
  OptionAnswerMessageContext,
  OptionAnswerRefreshScopeContext,
  type OptionAnswerRefreshScope,
} from "@/components/app/option-answer-refresh-context";
import { OptionAnswerRefreshScopeProvider } from "@/components/app/option-answer-refresh-scope";
import { OptionComparisonCard } from "@/components/app/option-comparison-card";
import {
  OPTION_REFRESH_BUSY,
  OPTION_REFRESH_FREE_HINT,
  OPTION_REFRESH_IDLE,
  OPTION_REFRESH_LABEL,
  OPTION_REFRESH_NOTICE_TEXT,
  OPTION_REFRESH_TIMEOUT_MS,
  OPTION_REFRESH_WORDING,
  optionRefreshAfterAnswer,
  optionRefreshFailureCode,
  optionRefreshWaitMs,
  type OptionAnswerRefreshResult,
  type OptionRefreshFailureCode,
} from "@/lib/chat/option-answer-refresh";
import {
  formatOptionDateTime,
  formatOptionMoney,
  optionComparisonDataTime,
  type OptionComparison,
  type OptionComparisonRow,
} from "@/lib/chat/option-comparison";

// Change 168 «option-answer-refresh», step 1: the «به‌روزرسانی» button of the comparison card.

const api = vi.hoisted(() => ({
  refreshOptionAnswer: vi.fn(),
  recalculateOptionSelection: vi.fn(),
  getChatCapabilityAvailability: vi.fn(),
}));

vi.mock("@/lib/chat.functions", () => api);
vi.mock("@tanstack/react-start", () => ({ useServerFn: (fn: unknown) => fn }));

const THREAD = "0d6f1c0e-6a0b-4b0e-9f43-0d2f3a2f9a11";
const MESSAGE = "7f0e2f7c-0f5b-4a57-8a4b-51c3a3f7c9d2";
const GAP_SECONDS = 15;

const row = (
  overrides: Partial<OptionComparisonRow> & { symbol: string },
): OptionComparisonRow => ({
  strikePrice: 1000,
  contractSize: 1000,
  openInterest: 100,
  state: "Fillable",
  fillPrice: 544,
  availableVolume: 10,
  topVolume: 10,
  tradedVolume: 50,
  lastPrice: 540,
  isNearestToMoney: false,
  isRequestedContract: false,
  highlights: [],
  effectivePurchaseCost: 1545,
  ...overrides,
});

const comparison = (overrides: Partial<OptionComparison> = {}): OptionComparison => ({
  version: 3,
  underlyingSymbol: "اخابر",
  underlyingClass: "Share",
  underlyingPrice: 1654,
  underlyingTradingDate: "2026-12-02",
  underlyingObservedAt: "2026-12-02T08:30:00Z",
  quantityInContracts: 1,
  requestedView: "Call",
  availableExpiryDates: ["2026-12-09", "2027-01-13"],
  fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-12-02T08:30:00Z",
  openInterestObservedAt: "2026-12-02T08:30:00Z",
  views: [
    {
      view: "Call",
      expiries: [
        { expiryDate: "2026-12-09", daysToExpiry: 7, rows: [row({ symbol: "ضمخا9021" })] },
        {
          expiryDate: "2027-01-13",
          daysToExpiry: 42,
          rows: [row({ symbol: "ضمخا1051", strikePrice: 1200, fillPrice: 454 })],
        },
      ],
    },
    {
      view: "Put",
      expiries: [
        {
          expiryDate: "2026-12-09",
          daysToExpiry: 7,
          rows: [row({ symbol: "طمخا9025", fillPrice: 20, effectiveSalePrice: 1372 })],
        },
      ],
    },
  ],
  ...overrides,
});

/** The same question answered a minute later: a new best ask and a new price of the underlying. */
const newer = (overrides: Partial<OptionComparison> = {}): OptionComparison => {
  const base = comparison();
  return {
    ...base,
    underlyingPrice: 1670,
    underlyingObservedAt: "2026-12-02T08:31:00Z",
    orderBookObservedAt: "2026-12-02T08:31:00Z",
    views: [
      {
        view: "Call",
        expiries: [
          {
            expiryDate: "2026-12-09",
            daysToExpiry: 7,
            rows: [row({ symbol: "ضمخا9021", fillPrice: 561, effectivePurchaseCost: 1562 })],
          },
          base.views[0].expiries[1],
        ],
      },
      base.views[1],
    ],
    ...overrides,
  };
};

const refreshed = (data: OptionComparison): OptionAnswerRefreshResult => ({
  ok: true,
  optionComparison: data,
  optionAnalytics: null,
});

const refused = (code: OptionRefreshFailureCode): OptionAnswerRefreshResult => ({
  ok: false,
  code,
});

function newClient() {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

/** What the message list gives its option cards; the call is the mocked server function of this file. */
const scope = (overrides: Partial<OptionAnswerRefreshScope> = {}): OptionAnswerRefreshScope => ({
  refresh: (messageId) => api.refreshOptionAnswer({ data: { threadId: THREAD, messageId } }),
  gapSeconds: GAP_SECONDS,
  capabilities: {
    optionComparison: true,
    optionContractAnalysis: true,
    optionVolatility: true,
    optionScreen: true,
    optionScenario: true,
  },
  ...overrides,
});

function InConversation({
  client,
  children,
  messageId = MESSAGE,
  density = "default",
  value = scope(),
}: {
  client: QueryClient;
  children: ReactNode;
  messageId?: string;
  density?: "default" | "compact";
  value?: OptionAnswerRefreshScope | null;
}) {
  return (
    <QueryClientProvider client={client}>
      <AnswerDensityContext.Provider value={density}>
        <OptionAnswerRefreshScopeContext.Provider value={value}>
          <OptionAnswerMessageContext.Provider value={messageId}>
            {children}
          </OptionAnswerMessageContext.Provider>
        </OptionAnswerRefreshScopeContext.Provider>
      </AnswerDensityContext.Provider>
    </QueryClientProvider>
  );
}

async function renderCard(data = comparison(), client = newClient()) {
  const view = render(
    <InConversation client={client}>
      <OptionComparisonCard data={data} />
    </InConversation>,
  );
  await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });
  return { ...view, client };
}

const button = () =>
  within(screen.getByTestId("option-answer-refresh")).getByRole("button") as HTMLButtonElement;
const status = () => screen.getByTestId("option-answer-refresh-status");
const dataTime = () => screen.getByTestId("option-answer-data-time").textContent;

beforeEach(() => {
  api.refreshOptionAnswer.mockReset();
  api.getChatCapabilityAvailability.mockReset();
  api.getChatCapabilityAvailability.mockResolvedValue({
    optionComparison: true,
    optionAnswerRefresh: true,
    optionAnswerRefreshGapSeconds: GAP_SECONDS,
  });
});

afterEach(() => {
  vi.useRealTimers();
});

describe("option answer refresh: rules", () => {
  it("names a refusal of the API by its status and code", () => {
    expect(optionRefreshFailureCode(429, null)).toBe("too_many_requests");
    expect(optionRefreshFailureCode(404, null)).toBe("not_found");
    expect(optionRefreshFailureCode(503, "switched_off")).toBe("switched_off");
    expect(optionRefreshFailureCode(409, "expiry_not_listed")).toBe("expiry_not_listed");
    expect(optionRefreshFailureCode(409, "no_option_contracts")).toBe("no_option_contracts");
    expect(optionRefreshFailureCode(409, "no_option_answer")).toBe("no_option_answer");
    expect(optionRefreshFailureCode(409, "something else")).toBe("failed");
    expect(optionRefreshFailureCode(500, "expiry_not_listed")).toBe("failed");
  });

  it("waits for the gap after an answer, and not before the first one", () => {
    expect(optionRefreshWaitMs(OPTION_REFRESH_IDLE, 15, 1_000)).toBe(0);
    const answered = { ...OPTION_REFRESH_IDLE, lastAnswerAt: 1_000 };
    expect(optionRefreshWaitMs(answered, 15, 1_000)).toBe(15_000);
    expect(optionRefreshWaitMs(answered, 15, 10_000)).toBe(6_000);
    expect(optionRefreshWaitMs(answered, 15, 16_000)).toBe(0);
  });

  it("keeps the payload on screen on every outcome but a success", () => {
    const shown = comparison();
    const pick = (payload: { optionComparison?: OptionComparison | null }) =>
      payload.optionComparison;
    const busy = { ...OPTION_REFRESH_IDLE, busy: true };

    const success = optionRefreshAfterAnswer(
      busy,
      refreshed(newer()),
      shown,
      pick,
      optionComparisonDataTime,
      5,
    );
    const same = optionRefreshAfterAnswer(
      busy,
      refreshed(comparison()),
      shown,
      pick,
      optionComparisonDataTime,
      5,
    );
    const failure = optionRefreshAfterAnswer(
      { ...busy, fresh: { optionComparison: shown } },
      refused("expiry_not_listed"),
      shown,
      pick,
      optionComparisonDataTime,
      5,
    );
    const otherKind = optionRefreshAfterAnswer(
      busy,
      { ok: true, optionComparison: null, optionAnalytics: null },
      shown,
      pick,
      optionComparisonDataTime,
      5,
    );

    expect(success).toMatchObject({ busy: false, lastAnswerAt: 5, notice: "refreshed" });
    expect(success.fresh?.optionComparison?.underlyingPrice).toBe(1670);
    expect(same.notice).toBe("no_newer_data");
    expect(failure).toMatchObject({ notice: "expiry_not_listed", busy: false, lastAnswerAt: 5 });
    expect(failure.fresh?.optionComparison).toBe(shown);
    expect(otherKind).toMatchObject({ notice: "failed", fresh: null });
  });

  it("never uses recommending words and spells «به‌روزرسانی» as the product does", () => {
    for (const text of OPTION_REFRESH_WORDING) {
      for (const banned of ["بهترین", "مناسب", "پیشنهاد", "فرصت"])
        expect(text).not.toContain(banned);
      expect(text).not.toContain("بروزرسانی");
    }
    expect(OPTION_REFRESH_FREE_HINT).toBe("به‌روزرسانی اعتباری کم نمی‌کند.");
  });
});

describe("option answer refresh: comparison card", () => {
  it("shows no button outside a conversation of the viewer and keeps the data time in the footer", () => {
    render(<OptionComparisonCard data={comparison()} />);

    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });

  it("shows no button without a refresh scope or while the card's capability is off", () => {
    const { unmount } = render(
      <InConversation client={newClient()} value={null}>
        <OptionComparisonCard data={comparison()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    unmount();

    render(
      <InConversation
        client={newClient()}
        value={scope({ capabilities: { ...scope().capabilities, optionComparison: false } })}
      >
        <OptionComparisonCard data={comparison()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });

  it("offers the button with the data time and says that it is free", async () => {
    await renderCard();

    expect(button()).toBeEnabled();
    expect(button()).toHaveAccessibleDescription(OPTION_REFRESH_FREE_HINT);
    expect(screen.getByText(OPTION_REFRESH_FREE_HINT)).toBeVisible();
    expect(dataTime()).toContain(formatOptionDateTime("2026-12-02T08:30:00Z"));
    expect(screen.queryByText(/زمان عمق سفارش/)).not.toBeInTheDocument();
    expect(status()).toHaveTextContent("");
  });

  it("shows the newer figures, the new price of the share and the new data time", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    await renderCard();

    fireEvent.click(button());

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(api.refreshOptionAnswer).toHaveBeenCalledWith({
      data: { threadId: THREAD, messageId: MESSAGE },
    });
    const card = screen.getByTestId("option-comparison-card");
    expect(within(card).getAllByText(formatOptionMoney(561)).length).toBeGreaterThan(0);
    expect(within(card).queryByText(formatOptionMoney(544))).not.toBeInTheDocument();
    expect(within(card).getByText(formatOptionMoney(1670))).toBeInTheDocument();
    expect(dataTime()).toContain(formatOptionDateTime("2026-12-02T08:31:00Z"));
    // Read to screen readers only: the data time already shows it.
    expect(status()).toHaveClass("sr-only");
    expect(status()).toHaveTextContent(OPTION_REFRESH_NOTICE_TEXT.refreshed);
  });

  it("says so when no newer data is stored, and keeps the figures", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(comparison()));
    await renderCard();

    fireEvent.click(button());

    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.no_newer_data)).toBeVisible();
    expect(status()).not.toHaveClass("sr-only");
    expect(screen.getAllByText(formatOptionMoney(544)).length).toBeGreaterThan(0);
  });

  it.each<[OptionRefreshFailureCode, string]>([
    ["failed", "به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود."],
    ["switched_off", "به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود."],
    ["too_many_requests", "کمی بعد دوباره امتحان کنید."],
    ["expiry_not_listed", "این سررسید دیگر در فهرست نیست."],
    ["no_option_contracts", "برای این نماد دیگر قرارداد فعالی فهرست نیست."],
  ])("keeps the figures and names what happened on %s", async (code, text) => {
    api.refreshOptionAnswer.mockResolvedValue(refused(code));
    await renderCard();

    fireEvent.click(button());

    expect(await screen.findByText(text)).toBeVisible();
    expect(screen.getAllByText(formatOptionMoney(544)).length).toBeGreaterThan(0);
    expect(dataTime()).toContain(formatOptionDateTime("2026-12-02T08:30:00Z"));
  });

  it("treats a thrown call as a failure", async () => {
    api.refreshOptionAnswer.mockRejectedValue(new Error("network"));
    await renderCard();

    fireEvent.click(button());

    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.failed)).toBeVisible();
    expect(screen.getAllByText(formatOptionMoney(544)).length).toBeGreaterThan(0);
  });

  it("keeps the figures while it loads and sends one request for two presses", async () => {
    let answer: (result: OptionAnswerRefreshResult) => void = () => {};
    api.refreshOptionAnswer.mockReturnValue(
      new Promise<OptionAnswerRefreshResult>((resolve) => {
        answer = resolve;
      }),
    );
    await renderCard();

    // The second press comes before the card has drawn the busy state; the request is still sent once.
    fireEvent.click(button());
    fireEvent.click(button());

    await waitFor(() => expect(button()).toBeDisabled());
    expect(button()).toHaveAttribute("aria-busy", "true");
    expect(button()).toHaveTextContent(OPTION_REFRESH_BUSY);
    expect(screen.getAllByText(formatOptionMoney(544)).length).toBeGreaterThan(0);
    expect(api.refreshOptionAnswer).toHaveBeenCalledTimes(1);

    await act(async () => answer(refreshed(newer())));
    await waitFor(() => expect(button()).toHaveTextContent(OPTION_REFRESH_LABEL));
  });

  it("offers the next refresh only after the gap", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    await renderCard();

    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));

    expect(button()).toBeDisabled();
    fireEvent.click(button());
    await act(async () => vi.advanceTimersByTime((GAP_SECONDS - 1) * 1000));
    expect(button()).toBeDisabled();
    expect(api.refreshOptionAnswer).toHaveBeenCalledTimes(1);

    await act(async () => vi.advanceTimersByTime(1_500));
    expect(button()).toBeEnabled();
    fireEvent.click(button());
    expect(api.refreshOptionAnswer).toHaveBeenCalledTimes(2);
  });

  it("stops waiting after ten seconds and keeps the figures", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    api.refreshOptionAnswer.mockReturnValue(new Promise<OptionAnswerRefreshResult>(() => {}));
    await renderCard();

    fireEvent.click(button());
    await act(async () => vi.advanceTimersByTime(OPTION_REFRESH_TIMEOUT_MS - 100));
    expect(button()).toHaveAttribute("aria-busy", "true");

    await act(async () => vi.advanceTimersByTime(200));
    // The timed-out answer settles a few promise steps after the clock passes the limit.
    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.failed)).toBeVisible();
    expect(screen.getAllByText(formatOptionMoney(544)).length).toBeGreaterThan(0);
  });

  it("keeps the chosen view, expiry and «بدون سفارش» choice through a refresh", async () => {
    const withEmpty = (data: OptionComparison): OptionComparison => ({
      ...data,
      views: [
        {
          view: "Call",
          expiries: [
            data.views[0].expiries[0],
            {
              ...data.views[0].expiries[1],
              rows: [
                ...data.views[0].expiries[1].rows,
                row({ symbol: "ضمخا1059", state: "NoOrder", fillPrice: null, availableVolume: 0 }),
              ],
            },
          ],
        },
        data.views[1],
      ],
    });
    api.refreshOptionAnswer.mockResolvedValue(refreshed(withEmpty(newer())));
    await renderCard(withEmpty(comparison()));

    fireEvent.click(screen.getByRole("tab", { name: /۱۴۰۵\/۱۰\/۲۳/ }));
    fireEvent.click(screen.getByRole("button", { name: /نمایش بدون سفارش‌ها/ }));
    expect(screen.getAllByText("ضمخا۱۰۵۹").length).toBeGreaterThan(0);

    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));

    expect(screen.getByRole("tab", { name: /۱۴۰۵\/۱۰\/۲۳/ })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(screen.getAllByText("ضمخا۱۰۵۹").length).toBeGreaterThan(0);
    expect(screen.getByRole("button", { name: /پنهان‌کردن بدون سفارش‌ها/ })).toBeInTheDocument();
  });

  it("keeps the put view through a refresh", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    await renderCard();

    fireEvent.click(screen.getByRole("tab", { name: "اختیار فروش" }));
    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));

    expect(screen.getByRole("tab", { name: "اختیار فروش" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(screen.getAllByText("طمخا۹۰۲۵").length).toBeGreaterThan(0);
  });

  it("falls back to the nearest expiry when the chosen one is gone", async () => {
    const withoutLater = newer();
    withoutLater.views[0].expiries = [withoutLater.views[0].expiries[0]];
    api.refreshOptionAnswer.mockResolvedValue(refreshed(withoutLater));
    await renderCard();

    fireEvent.click(screen.getByRole("tab", { name: /۱۴۰۵\/۱۰\/۲۳/ }));
    expect(screen.getAllByText("ضمخا۱۰۵۱").length).toBeGreaterThan(0);
    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));

    expect(screen.queryByText("ضمخا۱۰۵۱")).not.toBeInTheDocument();
    expect(screen.getAllByText("ضمخا۹۰۲۱").length).toBeGreaterThan(0);
  });

  it("draws a saved version 1 answer with today's columns after a refresh", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    await renderCard(comparison({ version: 1 }));
    expect(screen.queryByText("حجم معاملات")).not.toBeInTheDocument();

    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));

    expect(screen.getAllByText("حجم معاملات").length).toBeGreaterThan(0);
  });

  it("keeps the refreshed figures of a message while the page is open, per message", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    const { unmount, client } = await renderCard();
    fireEvent.click(button());
    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    unmount();

    render(
      <InConversation client={client}>
        <OptionComparisonCard data={comparison()} />
      </InConversation>,
    );
    expect(screen.getByText(formatOptionMoney(1670))).toBeInTheDocument();
    unmount();
    document.body.innerHTML = "";

    render(
      <InConversation client={client} messageId="1b0f9c3e-2f0a-4a8e-8b89-6f6d5d2f7c10">
        <OptionComparisonCard data={comparison()} />
      </InConversation>,
    );
    expect(screen.getByText(formatOptionMoney(1654))).toBeInTheDocument();
    expect(screen.queryByText(formatOptionMoney(1670))).not.toBeInTheDocument();
  });

  it("has a touch target of 44 px in the phone layout and keeps the contract cards", async () => {
    render(
      <InConversation client={newClient()} density="compact">
        <OptionComparisonCard data={comparison()} />
      </InConversation>,
    );

    await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });
    expect(button().className).toContain("min-h-11");
    expect(button().className).not.toContain("md:min-h-8");
    expect(screen.getByRole("list", { name: "قراردادها" })).toBeInTheDocument();
  });
});

describe("option answer refresh: what a conversation gives its cards", () => {
  function Probe() {
    return (
      <OptionAnswerMessageContext.Provider value={MESSAGE}>
        <OptionComparisonCard data={comparison()} />
      </OptionAnswerMessageContext.Provider>
    );
  }

  const renderInThread = () =>
    render(
      <QueryClientProvider client={newClient()}>
        <OptionAnswerRefreshScopeProvider threadId={THREAD}>
          <Probe />
        </OptionAnswerRefreshScopeProvider>
      </QueryClientProvider>,
    );

  it("offers the refresh the API reports, with its gap, and asks for the message of the card", async () => {
    api.refreshOptionAnswer.mockResolvedValue(refreshed(newer()));
    renderInThread();

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(api.refreshOptionAnswer).toHaveBeenCalledWith({
      data: { threadId: THREAD, messageId: MESSAGE },
    });
    expect(button()).toBeDisabled();
  });

  it.each([
    ["the refresh is off", { optionComparison: true, optionAnswerRefresh: false }],
    ["the API is older", { optionComparison: true }],
    [
      "the API sends no gap",
      { optionComparison: true, optionAnswerRefresh: true, optionAnswerRefreshGapSeconds: 0 },
    ],
    [
      "the card's capability is off",
      { optionComparison: false, optionAnswerRefresh: true, optionAnswerRefreshGapSeconds: 15 },
    ],
  ])("offers nothing when %s", async (_name, availability) => {
    api.getChatCapabilityAvailability.mockResolvedValue(availability);
    renderInThread();

    await waitFor(() => expect(api.getChatCapabilityAvailability).toHaveBeenCalled());
    await act(async () => {});
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });

  it("offers nothing when the availability cannot be read", async () => {
    api.getChatCapabilityAvailability.mockRejectedValue(new Error("offline"));
    renderInThread();

    await waitFor(() => expect(api.getChatCapabilityAvailability).toHaveBeenCalled());
    await act(async () => {});
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
  });
});
