import { describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactElement } from "react";
import { MessageList } from "../message-list";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import type { AssistantChatBlock, ChatMessage } from "@/lib/chat.functions";

// Feature 178 slice 2: an answer computed for a rewritten question says how the question was understood.

function renderMessageList(ui: ReactElement) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
}

function block(overrides: Partial<AssistantChatBlock>): AssistantChatBlock {
  return {
    message: "روند فروش ماهانه نماد فولاد",
    intent: "MonthlyActivityTrend",
    replyLanguage: "fa",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...overrides,
  } as AssistantChatBlock;
}

function renderBlock(content: AssistantChatBlock) {
  const messages: ChatMessage[] = [
    { id: "a1", role: "assistant", content, created_at: "2026-12-02T00:00:00Z" },
  ];
  renderMessageList(
    <MessageList messages={messages} loading={false} streaming={false} onSuggested={vi.fn()} />,
  );
}

describe("Feature 178 slice 2 question rewrite notice", () => {
  it("says how the question was understood, before the answer", () => {
    renderBlock(
      block({ questionRewrite: { original: "فولاد چه خبر؟", rewritten: "روند فروش فولاد" } }),
    );

    expect(screen.getByTestId("question-rewrite-notice")).toHaveTextContent(
      "پرسش را این‌طور فهمیدم: «روند فروش فولاد»",
    );
  });

  it("shows the correction first and the rewrite after it", () => {
    renderBlock(
      block({
        entityCorrection: { typed: "ثبهسار", symbol: "ثبهساز", companyName: "بهساز کاشانه تهران" },
        questionRewrite: { original: "ثبهسار چه خبر", rewritten: "روند فروش ثبهساز" },
      }),
    );

    const correction = screen.getByTestId("entity-correction-notice");
    const rewrite = screen.getByTestId("question-rewrite-notice");
    expect(
      correction.compareDocumentPosition(rewrite) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it("renders an old stored answer without the field unchanged (AC-11)", () => {
    const mapped = mapAssistantBlock(
      { intent: "MonthlyActivityTrend", clarificationRequired: false, textAnswer: "پاسخ" },
      "پاسخ",
    );
    renderBlock(mapped);

    expect(mapped.questionRewrite).toBeUndefined();
    expect(screen.queryByTestId("question-rewrite-notice")).toBeNull();
    expect(screen.getByText("پاسخ")).toBeInTheDocument();
  });

  it("carries the rewrite from the API answer into the block", () => {
    const mapped = mapAssistantBlock(
      {
        intent: "MonthlyActivityTrend",
        clarificationRequired: false,
        textAnswer: "پاسخ",
        questionRewrite: { original: "فولاد چه خبر؟", rewritten: "روند فروش فولاد" },
      },
      "پاسخ",
    );

    expect(mapped.questionRewrite).toEqual({
      original: "فولاد چه خبر؟",
      rewritten: "روند فروش فولاد",
    });
  });
});
