import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { OptionAnswerRefreshScopeContext } from "@/components/app/option-answer-refresh-context";
import type { AssistantChatBlock, ChatMessage } from "@/lib/chat.functions";
import { OPTION_REFRESH_LABEL } from "@/lib/chat/option-answer-refresh";
import type { OptionComparison } from "@/lib/chat/option-comparison";
import { MessageList, ReadOnlyAssistantAnswer } from "../message-list";

// Change 168 «option-answer-refresh», AC-07: which views give an option card its refresh. The scope itself (what the
// API allows) is tested with the card; here it is replaced by one that records the conversation it was given.

const scope = vi.hoisted(() => ({ threads: [] as string[], refresh: vi.fn() }));

vi.mock("@/components/app/option-answer-refresh-scope", () => ({
  OptionAnswerRefreshScopeProvider: ({
    threadId,
    children,
  }: {
    threadId: string;
    children: ReactNode;
  }) => {
    scope.threads.push(threadId);
    return (
      <OptionAnswerRefreshScopeContext.Provider
        value={{
          refresh: scope.refresh,
          gapSeconds: 15,
          capabilities: {
            optionComparison: true,
            optionContractAnalysis: true,
            optionVolatility: true,
            optionScreen: true,
            optionScenario: true,
          },
        }}
      >
        {children}
      </OptionAnswerRefreshScopeContext.Provider>
    );
  },
}));

const THREAD = "0d6f1c0e-6a0b-4b0e-9f43-0d2f3a2f9a11";
const ANSWER = "7f0e2f7c-0f5b-4a57-8a4b-51c3a3f7c9d2";

const comparison: OptionComparison = {
  version: 3,
  underlyingSymbol: "اخابر",
  underlyingClass: "Share",
  underlyingPrice: 1654,
  underlyingTradingDate: "2026-12-02",
  underlyingObservedAt: "2026-12-02T08:30:00Z",
  quantityInContracts: 1,
  requestedView: "Call",
  availableExpiryDates: ["2026-12-09"],
  fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-12-02T08:30:00Z",
  openInterestObservedAt: "2026-12-02T08:30:00Z",
  views: [
    {
      view: "Call",
      expiries: [
        {
          expiryDate: "2026-12-09",
          daysToExpiry: 7,
          rows: [
            {
              symbol: "ضمخا9021",
              strikePrice: 1000,
              contractSize: 1000,
              openInterest: 100,
              state: "Fillable",
              fillPrice: 544,
              availableVolume: 10,
              isNearestToMoney: true,
              isRequestedContract: false,
              highlights: [],
              effectivePurchaseCost: 1545,
            },
          ],
        },
      ],
    },
  ],
};

const block: AssistantChatBlock = {
  message: "مقایسهٔ هزینهٔ خرید از مسیر اختیار خرید — اخابر",
  intent: "OptionComparison",
  creditsUsed: 1,
  suggestedQuestions: [],
  suggestedActions: [],
  filters: [],
  citations: [],
  optionComparison: comparison,
};

const messages: ChatMessage[] = [
  {
    id: "5a0b7f43-7f0b-4e0e-8b9b-3f3a0c1d2e4f",
    role: "user",
    content: { text: "اختیار خرید اخابر" },
    created_at: "2026-12-02T08:30:00Z",
  },
  { id: ANSWER, role: "assistant", content: block, created_at: "2026-12-02T08:30:01Z" },
];

const renderInApp = (ui: ReactNode) =>
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      {ui}
    </QueryClientProvider>,
  );

beforeEach(() => {
  scope.threads.length = 0;
  scope.refresh.mockReset();
  scope.refresh.mockResolvedValue({
    ok: true,
    optionComparison: comparison,
    optionAnalytics: null,
  });
});

describe("option answer refresh: where the button is", () => {
  it("is on the option card of the viewer's conversation and asks for that answer", async () => {
    renderInApp(
      <MessageList
        threadId={THREAD}
        messages={messages}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: OPTION_REFRESH_LABEL }));

    await waitFor(() => expect(scope.refresh).toHaveBeenCalledWith(ANSWER));
    expect(scope.threads).toContain(THREAD);
  });

  it("is absent where the list is not given its conversation", () => {
    renderInApp(
      <MessageList messages={messages} loading={false} streaming={false} onSuggested={vi.fn()} />,
    );

    expect(screen.getByTestId("option-comparison-card")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: OPTION_REFRESH_LABEL })).not.toBeInTheDocument();
    expect(scope.threads).toEqual([]);
  });

  it("is absent in the read-only view of a stored answer", () => {
    renderInApp(
      <OptionAnswerRefreshScopeContext.Provider
        value={{
          refresh: scope.refresh,
          gapSeconds: 15,
          capabilities: {
            optionComparison: true,
            optionContractAnalysis: true,
            optionVolatility: true,
            optionScreen: true,
            optionScenario: true,
          },
        }}
      >
        <ReadOnlyAssistantAnswer block={block} />
      </OptionAnswerRefreshScopeContext.Provider>,
    );

    expect(screen.getByTestId("option-comparison-card")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: OPTION_REFRESH_LABEL })).not.toBeInTheDocument();
    expect(screen.getByText(/زمان عمق سفارش/)).toBeInTheDocument();
  });
});
