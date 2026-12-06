import { describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactElement } from "react";
import { MessageList } from "../message-list";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import type { AssistantChatBlock, ChatMessage } from "@/lib/chat.functions";

// Feature 185: the fund fair-use line sits under the answer's credit line when the server sends one.

const overLimit =
  "از سقف استفادهٔ منصفانهٔ امروز در بخش صندوق‌ها گذشته‌اید؛ این پاسخ ۳ اعتبار کسر کرد. سقف ساعت ۰۰:۰۰ به وقت تهران نو می‌شود.";

function renderMessageList(ui: ReactElement) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
}

function block(overrides: Partial<AssistantChatBlock>): AssistantChatBlock {
  return {
    message: "پرتفوی اهرم",
    intent: "FundPortfolio",
    replyLanguage: "fa",
    creditsUsed: 3,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...overrides,
  } as AssistantChatBlock;
}

function messagesOf(content: AssistantChatBlock): ChatMessage[] {
  return [{ id: "a1", role: "assistant", content, created_at: "2026-12-06T00:00:00Z" }];
}

function list(content: AssistantChatBlock) {
  return (
    <MessageList
      messages={messagesOf(content)}
      loading={false}
      streaming={false}
      onSuggested={vi.fn()}
    />
  );
}

describe("Feature 185 fund fair-use note", () => {
  it("maps the note from the usage of the response", () => {
    const mapped = mapAssistantBlock(
      {
        textAnswer: "پرتفوی اهرم",
        usage: { creditsCharged: 3, fundFairUseNote: overLimit },
      } as never,
      "x",
    );

    expect(mapped.creditsUsed).toBe(3);
    expect(mapped.fundFairUseNote).toBe(overLimit);
  });

  it("shows the note under the answer", () => {
    renderMessageList(list(block({ fundFairUseNote: overLimit })));

    expect(screen.getByTestId("fund-fair-use-note")).toHaveTextContent(overLimit);
  });

  it("shows nothing without a note", () => {
    renderMessageList(list(block({})));

    expect(screen.queryByTestId("fund-fair-use-note")).toBeNull();
  });
});
