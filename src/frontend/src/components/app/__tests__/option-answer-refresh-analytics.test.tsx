import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { useState, type ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { OptionAnalyticsCard } from "@/components/app/option-analytics-card";
import {
  OptionAnswerMessageContext,
  OptionAnswerRefreshScopeContext,
  type OptionAnswerCapability,
  type OptionAnswerRefreshScope,
} from "@/components/app/option-answer-refresh-context";
import { OptionScreenCard } from "@/components/app/option-screen-card";
import {
  OPTION_REFRESH_LABEL,
  OPTION_REFRESH_NOTICE_TEXT,
  type OptionAnswerRefreshResult,
} from "@/lib/chat/option-answer-refresh";
import {
  optionContractAnalysisDataTime,
  optionScreenDataTime,
  optionVolatilityDataTime,
  type OptionAnalytics,
  type OptionScreenAnalysis,
} from "@/lib/chat/option-analytics";
import { formatOptionDateTime } from "@/lib/chat/option-comparison";
import { screenDataTimes } from "@/lib/chat/option-screen";
import { contractAnalysis, volatilityAnalysis } from "./option-analytics-fixture";
import { screenAnalysis, screenRows } from "./option-screen-fixture";

// Change 168 «option-answer-refresh», step 2: the «به‌روزرسانی» button of the contract analysis, volatility and screen
// cards (AC-12).

const MESSAGE = "3e2c6f0a-7b1d-4c55-9a0e-2b8f6d4c1a77";
const GAP_SECONDS = 15;
const ALL_ON: Record<OptionAnswerCapability, boolean> = {
  optionComparison: true,
  optionContractAnalysis: true,
  optionVolatility: true,
  optionScreen: true,
};

const refreshCall = vi.fn<(messageId: string) => Promise<OptionAnswerRefreshResult>>();

const analytics = (payload: Omit<OptionAnalytics, "version">): OptionAnalytics => ({
  version: 4,
  ...payload,
});

const refreshed = (payload: Omit<OptionAnalytics, "version">): OptionAnswerRefreshResult => ({
  ok: true,
  optionComparison: null,
  optionAnalytics: analytics(payload),
});

function InConversation({
  children,
  capabilities = ALL_ON,
  picture = false,
}: {
  children: ReactNode;
  capabilities?: Record<OptionAnswerCapability, boolean>;
  picture?: boolean;
}) {
  const scope: OptionAnswerRefreshScope = {
    refresh: refreshCall,
    gapSeconds: GAP_SECONDS,
    capabilities,
  };
  const [client] = useState(
    () => new QueryClient({ defaultOptions: { queries: { retry: false } } }),
  );
  return (
    <QueryClientProvider client={client}>
      <AnswerDensityContext.Provider value="default">
        <AnswerPictureContext.Provider value={picture}>
          <OptionAnswerRefreshScopeContext.Provider value={scope}>
            <OptionAnswerMessageContext.Provider value={MESSAGE}>
              {children}
            </OptionAnswerMessageContext.Provider>
          </OptionAnswerRefreshScopeContext.Provider>
        </AnswerPictureContext.Provider>
      </AnswerDensityContext.Provider>
    </QueryClientProvider>
  );
}

const button = () =>
  within(screen.getByTestId("option-answer-refresh")).getByRole("button") as HTMLButtonElement;
const status = () => screen.getByTestId("option-answer-refresh-status");
const dataTime = () => screen.queryByTestId("option-answer-data-time")?.textContent ?? null;

beforeEach(() => {
  refreshCall.mockReset();
});

describe("option answer refresh: data times of the analytics cards", () => {
  it("changes with any newer time a card shows", () => {
    const contract = contractAnalysis();
    expect(optionContractAnalysisDataTime(contract)).not.toBe(
      optionContractAnalysisDataTime({
        ...contract,
        inputs: { ...contract.inputs, orderBookObservedAt: "2026-11-28T06:31:00Z" },
      }),
    );
    expect(optionContractAnalysisDataTime(contract)).not.toBe(
      optionContractAnalysisDataTime({ ...contract, underlyingObservedAt: "2026-11-28T06:31:00Z" }),
    );
    const volatility = volatilityAnalysis();
    expect(optionVolatilityDataTime(volatility)).not.toBe(
      optionVolatilityDataTime({ ...volatility, underlyingObservedAt: "2026-11-28T06:31:00Z" }),
    );
    const screened = screenAnalysis();
    for (const change of [
      { snapshotComputedAt: "2026-11-30T14:05:00Z" },
      { orderBookObservedAt: "2026-11-30T08:42:00Z" },
      { openInterestObservedAt: "2026-11-30T08:31:00Z" },
    ])
      expect(optionScreenDataTime(screened)).not.toBe(
        optionScreenDataTime({ ...screened, ...change }),
      );
  });
});

describe("option answer refresh: contract analysis card", () => {
  const saved = () => analytics({ kind: "ContractAnalysis", contract: contractAnalysis() });

  it("offers the button with the time of the order book, which then leaves the footer", async () => {
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });
    expect(dataTime()).toContain(formatOptionDateTime("2026-11-28T06:30:00Z"));
    expect(screen.queryByText(/زمان عمق سفارش/)).not.toBeInTheDocument();
  });

  it("shows the newer figures for the same contract and quantity", async () => {
    refreshCall.mockResolvedValue(
      refreshed({
        kind: "ContractAnalysis",
        contract: contractAnalysis({
          quantity: 1,
          underlyingPrice: 10200,
          underlyingObservedAt: "2026-11-28T06:45:00Z",
          inputs: { ...contractAnalysis().inputs, orderBookObservedAt: "2026-11-28T06:45:00Z" },
        }),
      }),
    );
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(refreshCall).toHaveBeenCalledWith(MESSAGE);
    const card = screen.getByTestId("option-contract-analysis-card");
    expect(within(card).getByText("۱۰٬۲۰۰")).toBeInTheDocument();
    expect(dataTime()).toContain(formatOptionDateTime("2026-11-28T06:45:00Z"));
  });

  it("keeps the figures when the answer is of another kind", async () => {
    refreshCall.mockResolvedValue(
      refreshed({ kind: "Volatility", volatility: volatilityAnalysis() }),
    );
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.failed)).toBeVisible();
    expect(screen.getByTestId("option-contract-analysis-card")).toBeInTheDocument();
  });

  it("says that the contract is no longer listed with the words of a symbol without contracts", async () => {
    refreshCall.mockResolvedValue({ ok: false, code: "no_option_contracts" });
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.no_option_contracts)).toBeVisible();
    expect(screen.getByTestId("option-contract-analysis-card")).toBeInTheDocument();
  });

  it("offers nothing while its capability is off, nor in a picture of the answer", () => {
    const { unmount } = render(
      <InConversation capabilities={{ ...ALL_ON, optionContractAnalysis: false }}>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
    unmount();

    render(
      <InConversation picture>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });
});

describe("option answer refresh: volatility card", () => {
  const saved = () => analytics({ kind: "Volatility", volatility: volatilityAnalysis() });

  it("names the time of the underlying's price and keeps the order book time in the footer", async () => {
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });
    expect(dataTime()).toContain(formatOptionDateTime("2026-11-28T06:30:00Z"));
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });

  it("says so when nothing newer is stored", async () => {
    refreshCall.mockResolvedValueOnce(
      refreshed({ kind: "Volatility", volatility: volatilityAnalysis() }),
    );
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));
    expect(await screen.findByText(OPTION_REFRESH_NOTICE_TEXT.no_newer_data)).toBeVisible();
    expect(refreshCall).toHaveBeenCalledTimes(1);
  });

  it("draws the refreshed figures", async () => {
    refreshCall.mockResolvedValue(
      refreshed({
        kind: "Volatility",
        volatility: volatilityAnalysis({
          underlyingPrice: 10350,
          underlyingObservedAt: "2026-11-28T07:00:00Z",
        }),
      }),
    );
    render(
      <InConversation>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(
      within(screen.getByTestId("option-volatility-card")).getByText("۱۰٬۳۵۰"),
    ).toBeInTheDocument();
    expect(dataTime()).toContain(formatOptionDateTime("2026-11-28T07:00:00Z"));
  });

  it("offers nothing while its capability is off", () => {
    render(
      <InConversation capabilities={{ ...ALL_ON, optionVolatility: false }}>
        <OptionAnalyticsCard data={saved()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
  });
});

describe("option answer refresh: screen card", () => {
  // Few rows keep the tests fast; the table and its order are the same as with fifty.
  const smallScreen = () => screenAnalysis({ rows: screenRows(5), totalMatches: 5 });
  const later = (data: OptionScreenAnalysis, overrides: Partial<OptionScreenAnalysis> = {}) => ({
    ...data,
    orderBookObservedAt: "2026-11-30T08:55:00Z",
    ...overrides,
  });
  const header = (key: string) => screen.getByTestId(`screen-sort-${key}`).closest("th")!;

  it("offers the button and leaves the data times to the card's own group", async () => {
    render(
      <InConversation>
        <OptionScreenCard data={smallScreen()} />
      </InConversation>,
    );

    await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });
    expect(dataTime()).toBeNull();
    expect(screen.getByTestId("screen-data-times")).toHaveTextContent(
      screenDataTimes(smallScreen()).book,
    );
  });

  it("shows the newer book time and keeps the order the person chose", async () => {
    const saved = smallScreen();
    const fresh = later(saved);
    refreshCall.mockResolvedValue(refreshed({ kind: "Screen", screen: fresh }));
    render(
      <InConversation>
        <OptionScreenCard data={saved} />
      </InConversation>,
    );
    await screen.findByRole("button", { name: OPTION_REFRESH_LABEL });

    fireEvent.click(screen.getByTestId("screen-sort-days_to_expiry"));
    expect(header("days_to_expiry").getAttribute("aria-sort")).toBe("ascending");
    fireEvent.click(button());

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(header("days_to_expiry").getAttribute("aria-sort")).toBe("ascending");
    expect(screen.getByTestId("screen-data-times")).toHaveTextContent(screenDataTimes(fresh).book);
  });

  it("says that nothing matches when no contract passes the filters any more", async () => {
    const saved = smallScreen();
    refreshCall.mockResolvedValue(
      refreshed({ kind: "Screen", screen: later(saved, { rows: [], totalMatches: 0 }) }),
    );
    render(
      <InConversation>
        <OptionScreenCard data={saved} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    expect(await screen.findByTestId("screen-empty")).toBeInTheDocument();
    expect(screen.getByTestId("screen-filters")).toBeInTheDocument();
  });

  it("draws the refreshed screen through the analytics card too", async () => {
    const saved = screenAnalysis({ rows: screenRows(3), totalMatches: 3 });
    refreshCall.mockResolvedValue(
      refreshed({ kind: "Screen", screen: later(saved, { rows: screenRows(5), totalMatches: 5 }) }),
    );
    render(
      <InConversation>
        <OptionAnalyticsCard data={analytics({ kind: "Screen", screen: saved })} />
      </InConversation>,
    );

    fireEvent.click(await screen.findByRole("button", { name: OPTION_REFRESH_LABEL }));

    await waitFor(() => expect(status()).toHaveAttribute("data-notice", "refreshed"));
    expect(screen.getByTestId("screen-counts").textContent).toContain("۵");
  });

  it("offers nothing while its capability is off, nor in a picture of the answer", () => {
    const { unmount } = render(
      <InConversation capabilities={{ ...ALL_ON, optionScreen: false }}>
        <OptionScreenCard data={smallScreen()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
    unmount();

    render(
      <InConversation picture>
        <OptionScreenCard data={smallScreen()} />
      </InConversation>,
    );
    expect(screen.queryByTestId("option-answer-refresh")).not.toBeInTheDocument();
  });
});
