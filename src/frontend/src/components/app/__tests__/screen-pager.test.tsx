import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { OptionAnswerMessageContext } from "@/components/app/option-answer-refresh-context";
import { ScreenPageContext, type OpenScreenPage } from "@/components/app/screen-page-context";
import { parseScreenPage, screenPageFailure } from "@/lib/chat/screen-paging";
import {
  parseTechnicalScreenCard,
  type TechnicalScreenCard as Card,
} from "@/lib/chat/technical-screen";
import { TechnicalScreenCard } from "../technical-screen-card";

// Feature 210 slice 2: «X نماد بعدی (۲ اعتبار)» appends the next saved rows to the same card.
const row = (symbol: string) => ({
  symbol,
  name: `${symbol} شرکت`,
  tradingDate: "2026-12-14",
  summaryLabel: "Positive",
  explanations: [`دلیل ${symbol}`],
});
const card = parseTechnicalScreenCard({
  titleFa: "فیلتر تکنیکال بازار",
  asOf: "2026-12-14",
  scope: "Market",
  conditions: ["RSI روزانه زیر ۳۰"],
  rows: [row("فولاد")],
  total: 12,
  ineligible: 0,
  disclaimer: "فقط برای آگاهی است.",
})!;
const page = parseScreenPage({
  rowsShown: 1,
  storedRows: 2,
  totalMatches: 12,
  hasMore: true,
  expired: false,
  creditsPerPage: 2,
  pageSize: 10,
})!;

function renderWith(open: OpenScreenPage | null, data: Card = card) {
  return render(
    <ScreenPageContext.Provider value={open}>
      <OptionAnswerMessageContext.Provider value="11111111-1111-4111-8111-111111111111">
        <TechnicalScreenCard data={data} screenPage={page} />
      </OptionAnswerMessageContext.Provider>
    </ScreenPageContext.Provider>,
  );
}

describe("screen pager", () => {
  it("parses the paging state and names the failures", () => {
    expect(page.pageSize).toBe(10);
    expect(parseScreenPage({ rowsShown: "1" })).toBeNull();
    expect(screenPageFailure(402)).toBe("insufficient_credit");
    expect(screenPageFailure(410)).toBe("expired");
    expect(screenPageFailure(409, "No more rows")).toBe("no_more");
    expect(screenPageFailure(409, "Page already opened")).toBe("conflict");
    expect(screenPageFailure(500)).toBe("failed");
  });

  it("appends the next rows to the same card", async () => {
    const open = vi.fn<OpenScreenPage>().mockResolvedValue({
      ok: true,
      rankFrom: 2,
      screenPage: { ...page, rowsShown: 2, hasMore: false },
      technicalScreen: {
        ...card,
        rows: [parseTechnicalScreenCard({ ...card, rows: [row("خودرو")] })!.rows[0]],
      },
    });
    renderWith(open);
    expect(screen.getByText(/۱–۱ از ۱۲ نماد/)).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: /۱ نماد بعدی \(۲ اعتبار\)/ }));

    await waitFor(() => expect(screen.getAllByText("خودرو").length).toBeGreaterThan(0));
    expect(screen.getAllByText("فولاد").length).toBeGreaterThan(0);
    expect(screen.getByText(/۱–۲ از ۱۲ نماد/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /نماد بعدی/ })).toBeNull();
    expect(open).toHaveBeenCalledTimes(1);
  });

  it("appends nothing on a refusal, and a retry after a failure reuses the key", async () => {
    const open = vi
      .fn<OpenScreenPage>()
      .mockResolvedValueOnce({ ok: false, failure: "failed" })
      .mockResolvedValueOnce({ ok: false, failure: "insufficient_credit" });
    renderWith(open);
    const button = screen.getByRole("button", { name: /نماد بعدی/ });

    fireEvent.click(button);
    await waitFor(() => expect(screen.getByText(/اعتباری کسر نشده است/)).toBeTruthy());
    fireEvent.click(screen.getByRole("button", { name: /نماد بعدی/ }));
    await waitFor(() =>
      expect(screen.getByText(/اعتبار کافی برای نمادهای بعدی نیست/)).toBeTruthy(),
    );

    expect(open.mock.calls[0][1]).toBe(open.mock.calls[1][1]);
    expect(screen.queryAllByText("خودرو")).toHaveLength(0);
  });

  it("offers no button where pages cannot be opened (read-only)", () => {
    renderWith(null);
    expect(screen.getByText(/۱–۱ از ۱۲ نماد/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /نماد بعدی/ })).toBeNull();
  });
});
