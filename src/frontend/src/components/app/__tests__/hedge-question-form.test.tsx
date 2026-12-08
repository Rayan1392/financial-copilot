import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import type { OptionUnderlyingsAnalysis } from "@/lib/chat/option-underlyings";

vi.mock("@tanstack/react-start", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-start")>()),
  useServerFn: (fn: unknown) => fn,
}));
const searchSymbolMetadata = vi.fn();
vi.mock("@/lib/metadata.functions", () => ({ searchSymbolMetadata }));
const getOptionUnderlyingsDetail = vi.fn();
vi.mock("@/lib/chat.functions", () => ({ getOptionUnderlyingsDetail }));

const { HedgeQuestionForm } = await import("../hedge-question-form");

const underlyings: OptionUnderlyingsAnalysis = {
  side: "Any",
  totalUnderlyings: 3,
  rows: [
    {
      symbol: "وبملت",
      underlyingClass: "Share",
      activeCalls: 6,
      activePuts: 5,
      nearestExpiry: "2026-12-24",
      farthestExpiry: "2027-03-17",
      putOpenInterest: 900,
      putsWithAsk: 2,
      lastPrice: 2_480,
      priceDate: "2026-12-07",
    },
    {
      symbol: "شستا",
      underlyingClass: "Share",
      activeCalls: 6,
      activePuts: 0,
      nearestExpiry: "2026-12-24",
      farthestExpiry: "2027-03-17",
      putOpenInterest: 0,
      putsWithAsk: null,
      lastPrice: 1_000,
      priceDate: "2026-12-07",
    },
    {
      symbol: "اخابر",
      underlyingClass: "Share",
      activeCalls: 6,
      activePuts: 3,
      nearestExpiry: "2026-12-24",
      farthestExpiry: "2027-03-17",
      putOpenInterest: 400,
      putsWithAsk: 1,
      lastPrice: null,
      priceDate: null,
    },
  ],
};

beforeAll(() => {
  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  };
  Element.prototype.scrollIntoView ??= () => {};
});

beforeEach(() => {
  getOptionUnderlyingsDetail.mockReset().mockResolvedValue(underlyings);
  searchSymbolMetadata.mockReset().mockResolvedValue([]);
});

function renderForm(disabled = false) {
  const onAsk = vi.fn();
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <HedgeQuestionForm disabled={disabled} onAsk={onAsk} />
    </QueryClientProvider>,
  );
  return { onAsk };
}

const send = () => screen.getByRole("button", { name: "ارسال پرسش به چت" });

// Change 188 hedge-input-form, AC-1..AC-4.
describe("the hedge form", () => {
  it("offers only underlyings with puts and sends the share-count question", async () => {
    const { onAsk } = renderForm();

    expect(await screen.findByRole("option", { name: /وبملت/ })).toBeInTheDocument();
    expect(screen.getByRole("option", { name: /اخابر/ })).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: /شستا/ })).toBeNull();
    expect(send()).toBeDisabled();
    expect(screen.getByText("هر پاسخ پوشش ریسک ۳ اعتبار")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("option", { name: /وبملت/ }));
    expect(screen.getByTestId("hedge-form-price")).toHaveTextContent("آخرین قیمت: ۲٬۴۸۰ ریال");
    fireEvent.change(screen.getByLabelText("تعداد سهم"), { target: { value: "۲۰۰ هزار" } });

    expect(screen.getByTestId("hedge-form-preview")).toHaveTextContent(
      "«پوشش ریسک ۲۰۰٬۰۰۰ سهم وبملت با اختیار فروش»",
    );
    fireEvent.click(send());
    expect(onAsk).toHaveBeenCalledWith("پوشش ریسک ۲۰۰٬۰۰۰ سهم وبملت با اختیار فروش");
  });

  it("turns an amount into an approximate share count, in toman by default or in rial", async () => {
    const { onAsk } = renderForm();
    fireEvent.click(await screen.findByRole("option", { name: /وبملت/ }));
    fireEvent.click(screen.getByRole("radio", { name: "مبلغ" }));

    expect(screen.getByRole("radio", { name: "تومان" })).toHaveAttribute("aria-checked", "true");
    fireEvent.change(screen.getByLabelText("مبلغ"), { target: { value: "۵۰ میلیون" } });
    expect(screen.getByTestId("hedge-form-note")).toHaveTextContent(
      "حدود ۲۰۰٬۰۰۰ سهم با آخرین قیمت و کارمزد خرید حدود ۰٫۴٪",
    );

    fireEvent.click(screen.getByRole("radio", { name: "ریال" }));
    expect(screen.getByTestId("hedge-form-note")).toHaveTextContent("حدود ۲۰٬۰۰۰ سهم");
    fireEvent.click(send());
    expect(onAsk).toHaveBeenCalledWith("پوشش ریسک ۲۰٬۰۰۰ سهم وبملت با اختیار فروش");
  });

  it("keeps the amount mode off for a symbol without a price, and sends nothing below one share", async () => {
    renderForm();
    fireEvent.click(await screen.findByRole("option", { name: /اخابر/ }));

    expect(screen.getByTestId("hedge-form-price")).toHaveTextContent("قیمت این نماد در دست نیست");
    fireEvent.click(screen.getByRole("radio", { name: "مبلغ" }));
    expect(screen.getByRole("radio", { name: "تعداد سهم" })).toHaveAttribute(
      "aria-checked",
      "true",
    );

    fireEvent.click(screen.getByRole("button", { name: "تغییر نماد اخابر" }));
    fireEvent.click(await screen.findByRole("option", { name: /وبملت/ }));
    fireEvent.click(screen.getByRole("radio", { name: "مبلغ" }));
    fireEvent.change(screen.getByLabelText("مبلغ"), { target: { value: "۱۰۰" } });
    expect(screen.getByTestId("hedge-form-note")).toHaveTextContent(
      "این مبلغ با آخرین قیمت از یک سهم کمتر است.",
    );
    expect(send()).toBeDisabled();
  });

  it("finds a symbol by company name through the symbol search", async () => {
    searchSymbolMetadata.mockResolvedValue([
      { externalCompanyId: "1", symbolCode: "وبملت", companyName: "بانک ملت" },
      { externalCompanyId: "2", symbolCode: "شستا", companyName: "سرمایه گذاری تامین اجتماعی" },
    ]);
    renderForm();
    await screen.findByRole("option", { name: /وبملت/ });

    fireEvent.change(screen.getByPlaceholderText("نماد یا نام شرکت…"), {
      target: { value: "بانک" },
    });

    await waitFor(() =>
      expect(screen.getByRole("option", { name: /بانک ملت/ })).toBeInTheDocument(),
    );
    expect(screen.queryByRole("option", { name: /اخابر/ })).toBeNull();
  });

  it("says so when the list cannot be read, and is disabled while a question is being sent", async () => {
    getOptionUnderlyingsDetail.mockRejectedValue(new Error("down"));
    renderForm(true);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "فهرست نمادهای دارای اختیار فروش گرفته نشد.",
    );
    expect(send()).toBeDisabled();
  });
});
