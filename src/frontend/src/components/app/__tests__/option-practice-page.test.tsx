import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type {
  PracticeAccount,
  PracticeOrder,
  PracticePosition,
  PracticeQuote,
} from "@/lib/option-practice.functions";
import { readWholeNumber } from "@/lib/option-practice/input";
import { tradeFee } from "@/lib/option-practice/cost";
import { daysBetween } from "@/lib/option-practice/format";
import {
  ALL_PRACTICE_TEXTS,
  PRACTICE_LABEL,
  PRACTICE_LIMITS,
  PRACTICE_TEXT,
  eventText,
  failureText,
  ledgerText,
  outcomeText,
} from "@/lib/option-practice/wording";
import { OptionPracticePage } from "../option-practice/option-practice-page";

const api = vi.hoisted(() => ({
  getPractice: vi.fn(),
  startPractice: vi.fn(),
  getPracticeQuote: vi.fn(),
  placePracticeOrder: vi.fn(),
  cancelPracticeOrder: vi.fn(),
  requestPracticeExercise: vi.fn(),
  withdrawPracticeExercise: vi.fn(),
  getPracticeHistory: vi.fn(),
  resetPractice: vi.fn(),
  erasePractice: vi.fn(),
  getPracticeUnderlyings: vi.fn(),
  getPracticeChain: vi.fn(),
}));

const auth = vi.hoisted(() => ({
  user: { tenantId: "t", userId: "u" } as { tenantId: string; userId: string } | null,
  listeners: new Set<() => void>(),
}));

vi.mock("@/lib/option-practice.functions", () => api);
vi.mock("@/integrations/financial-copilot/auth", () => ({
  getStoredAuthenticatedUser: () => auth.user,
  subscribeToAuthChanges: (listener: () => void) => {
    auth.listeners.add(listener);
    return () => auth.listeners.delete(listener);
  },
}));
vi.mock("@tanstack/react-start", () => ({ useServerFn: (fn: unknown) => fn }));

const account: PracticeAccount = {
  accountId: "a",
  cycle: 1,
  today: "2026-12-01",
  orderTradingDate: "2026-12-01",
  cash: 1_000_000_000,
  reserved: 0,
  freeCash: 1_000_000_000,
  lastProcessedDate: null,
  positionsValue: null,
  positions: [],
  pendingOrders: [],
  decidedOrders: [],
  records: [],
  nextResetAt: null,
  resetAllowed: true,
  sessionCheckOn: true,
  endOfDayOn: true,
};

const quote: PracticeQuote = {
  contractSymbol: "ضمخا9025",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  expiry: "2027-01-30",
  bid: null,
  bidDepth: null,
  ask: 140,
  askDepth: 10,
  orderBookObservedAt: null,
  underlyingPrice: 1_480,
  underlyingTradingDate: "2026-12-01",
  orderTradingDate: "2026-12-02",
  tradeFeeRate: 0.001,
  breakEvenAtZero: 1_400,
  breakEvenPerRial: 1.002,
  underlyingRecentlyQuoted: true,
  theoreticalValue: 131.6,
  impliedVolatility: 0.412,
  delta: 0.63,
};

const order: PracticeOrder = {
  id: "o",
  cycle: 1,
  action: "buy",
  side: "call",
  strike: 1_400,
  expiry: "2027-01-30",
  contractSymbol: "ضمخا9025",
  underlyingSymbol: "اخابر",
  quantity: 2,
  limitPrice: 150,
  reserve: 300_300,
  reason: null,
  createdAt: "2026-12-01T06:30:00Z",
  tradingDate: "2026-12-01",
  status: "pending",
  sessionCheckedAt: null,
  sessionOutcome: null,
  cancellable: true,
  outcome: null,
  decidedOn: null,
  fillPrice: null,
  fee: null,
};

const position: PracticePosition = {
  id: "p",
  contractSymbol: "ضمخا9025",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  expiry: "2027-01-30",
  quantity: 2,
  sellableQuantity: 2,
  cost: 280_280,
  openedOn: "2026-11-28",
  lastPrice: 138,
  lastPriceDate: "2026-12-01",
  value: 276_000,
  exerciseRequested: false,
  exerciseClosed: false,
};

const started = (change: Partial<PracticeAccount> = {}) =>
  api.getPractice.mockResolvedValue({ ok: true, value: { ...account, ...change } });

const held = (change: Partial<PracticePosition> = {}, rest: Partial<PracticeAccount> = {}) =>
  started({
    lastProcessedDate: "2026-12-01",
    positionsValue: 276_000,
    positions: [{ ...position, ...change }],
    ...rest,
  });

function open() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <OptionPracticePage />
    </QueryClientProvider>,
  );
  return client;
}

/** What `AuthSync` does after a refresh or a login, then the page's own listener. */
function authChanged(client: QueryClient) {
  act(() => {
    client.clear();
    auth.listeners.forEach((listener) => listener());
  });
}

async function fillForm(quantity: string, limit: string) {
  fireEvent.change(await screen.findByLabelText("نماد قرارداد"), { target: { value: "ضمخا9025" } });
  fireEvent.click(screen.getByRole("button", { name: "نمایش قرارداد" }));
  fireEvent.change(await screen.findByLabelText("تعداد قرارداد"), { target: { value: quantity } });
  fireEvent.change(screen.getByLabelText("سقف قیمت هر سهم (ریال)"), { target: { value: limit } });
}

const figure = (label: string) => screen.getByText(label).nextElementSibling?.textContent;

const button = (name: string) => screen.findByRole("button", { name });

beforeEach(() => {
  Object.values(api).forEach((fn) => fn.mockReset());
  api.getPracticeQuote.mockResolvedValue({ ok: true, value: quote });
  api.getPracticeUnderlyings.mockResolvedValue({
    ok: true,
    value: { symbols: [], suggested: null },
  });
  auth.user = { tenantId: "t", userId: "u" };
  auth.listeners.clear();
});

describe("option practice page", () => {
  it.each([
    ["loading", () => new Promise(() => {})],
    ["failed", () => Promise.reject(new Error("x"))],
    ["off", () => Promise.resolve({ ok: false, code: "option_practice_off" })],
    ["not started", () => Promise.resolve({ ok: false, code: "not_started" })],
    ["started", () => Promise.resolve({ ok: true, value: account })],
  ])("shows the fixed label while %s", async (_state, answer) => {
    api.getPractice.mockImplementation(answer);
    open();
    expect(await screen.findByText(PRACTICE_LABEL)).toBeTruthy();
  });

  it("starts the account and then shows the balance", async () => {
    api.getPractice.mockResolvedValue({ ok: false, code: "not_started" });
    api.startPractice.mockResolvedValue({ ok: true, value: account });
    open();
    fireEvent.click(await screen.findByRole("button", { name: "شروع تمرین" }));
    expect((await screen.findAllByText("۱٬۰۰۰٬۰۰۰٬۰۰۰ ریال")).length).toBe(2);
  });

  it("loads again when a token refresh drops the first answer", async () => {
    api.getPractice.mockImplementation(() => new Promise(() => {}));
    const client = open();
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    authChanged(client);
    expect(await screen.findByText("موجودی مجازی")).toBeTruthy();
  });

  it("keeps a half-written order through a token refresh", async () => {
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    const client = open();
    await fillForm("2", "150");
    authChanged(client);
    expect((screen.getByLabelText("تعداد قرارداد") as HTMLInputElement).value).toBe("2");
  });

  it("never shows one person's practice to the next one", async () => {
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    const client = open();
    await screen.findByText("موجودی مجازی");
    api.getPractice.mockImplementation(() => new Promise(() => {}));
    auth.user = { tenantId: "t", userId: "other" };
    authChanged(client);
    expect(screen.queryByText("موجودی مجازی")).toBeNull();
  });

  it("offers a retry after a failed load", async () => {
    api.getPractice.mockRejectedValueOnce(new Error("x"));
    open();
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    fireEvent.click(await screen.findByRole("button", { name: "تلاش دوباره" }));
    expect(await screen.findByText("موجودی مجازی")).toBeTruthy();
  });

  it("places an order with Persian digits and shows the largest possible loss", async () => {
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    api.placePracticeOrder.mockResolvedValue({ ok: true, value: order });
    open();
    await fillForm("۲", "۱۵۰");
    expect(figure("بیشترین زیان ممکن (با کارمزد)")).toBe("۳۰۰٬۳۰۰ ریال");
    expect(figure("سربه‌سر در سررسید (دارایی پایه بالاتر از)")).toBe("۱٬۵۵۰ ریال");
    fireEvent.click(screen.getByRole("button", { name: "ثبت سفارش مجازی" }));
    expect((await screen.findByRole("status")).textContent).toContain("۱۴۰۵/۰۹/۱۰");
    expect(api.placePracticeOrder.mock.calls[0][0].data).toMatchObject({
      contractSymbol: "ضمخا9025",
      quantity: 2,
      limitPrice: 150,
    });
  });

  it("sends the same key again after a lost answer and a new one after a change", async () => {
    api.getPractice.mockResolvedValue({ ok: true, value: account });
    api.placePracticeOrder.mockRejectedValue(new Error("lost"));
    open();
    await fillForm("2", "150");
    const submit = screen.getByRole("button", { name: "ثبت سفارش مجازی" });
    fireEvent.click(submit);
    await screen.findByRole("alert");
    fireEvent.click(submit);
    await waitFor(() => expect(api.placePracticeOrder).toHaveBeenCalledTimes(2));
    await screen.findByRole("alert");
    fireEvent.change(screen.getByLabelText("تعداد قرارداد"), { target: { value: "3" } });
    fireEvent.click(submit);
    await waitFor(() => expect(api.placePracticeOrder).toHaveBeenCalledTimes(3));
    const keys = api.placePracticeOrder.mock.calls.map((call) => call[0].data.idempotencyKey);
    expect(keys[0]).toBe(keys[1]);
    expect(keys[2]).not.toBe(keys[0]);
  });

  it("says why an order was refused and why an order was not filled", async () => {
    api.getPractice.mockResolvedValue({
      ok: true,
      value: {
        ...account,
        decidedOrders: [
          { ...order, status: "unfilled", outcome: "no_seller", decidedOn: "2026-12-01" },
        ] satisfies PracticeOrder[],
      },
    });
    api.placePracticeOrder.mockResolvedValue({ ok: false, code: "insufficient_cash" });
    open();
    expect(await screen.findByText(/فروشنده نبود/)).toBeTruthy();
    await fillForm("2", "150");
    fireEvent.click(screen.getByRole("button", { name: "ثبت سفارش مجازی" }));
    expect((await screen.findByRole("alert")).textContent).toBe(failureText("insufficient_cash"));
  });

  it("shows a position with its loss and the date of an old price", async () => {
    api.getPractice.mockResolvedValue({
      ok: true,
      value: {
        ...account,
        lastProcessedDate: "2026-12-02",
        positionsValue: 276_000,
        positions: [position],
      },
    });
    open();
    await screen.findByText("سود یا زیان");
    expect(figure("سود یا زیان")).toBe("−۴٬۲۸۰ ریال");
    expect(screen.getByText(/آخرین قیمت نشان داده شده است/).textContent).toContain("۱۴۰۵/۰۹/۱۰");
  });

  it.each([
    ["12", 12],
    ["۱٬۰۰۰", 1000],
    ["1,000", 1000],
    ["1.5", null],
    ["-1", null],
    ["", null],
    ["abc", null],
  ])("reads %s as a whole number", (text, expected) => {
    expect(readWholeNumber(text)).toBe(expected);
  });

  it("uses none of the banned words", () => {
    for (const text of ALL_PRACTICE_TEXTS)
      for (const word of ["بهترین", "مناسب", "پیشنهاد", "فرصت"]) expect(text).not.toContain(word);
  });
});

describe("order form", () => {
  it("names the figures, the reference date and the missing side of the book", async () => {
    started();
    open();
    await fillForm("2", "150");
    expect(figure("بیشترین قیمت خریدار")).toBe(PRACTICE_TEXT.noBuyer);
    expect(figure("کمترین قیمت فروشنده")).toBe("۱۴۰ ریال (۱۰ قرارداد)");
    expect(figure("ارزش نظری (رقم مدل)")).toBe("۱۳۲ ریال");
    expect(figure("نوسان ضمنی سالانه")).toBe("۴۱٫۲٪");
    expect(figure("دلتا")).toBe("۰٫۶۳");
    expect(screen.getByText(/روز بررسی: ۱۴۰۵\/۰۹\/۱۱/)).toBeTruthy();
    expect(screen.getByText(PRACTICE_TEXT.mayNotFill)).toBeTruthy();
  });

  it("promises no session check while it is off and leaves out missing model figures", async () => {
    started({ sessionCheckOn: false });
    api.getPracticeQuote.mockResolvedValue({
      ok: true,
      value: {
        ...quote,
        side: "put",
        theoreticalValue: null,
        impliedVolatility: null,
        delta: null,
        underlyingRecentlyQuoted: false,
      },
    });
    open();
    await fillForm("2", "150");
    expect(screen.getByText(PRACTICE_TEXT.mayNotFillCloseOnly)).toBeTruthy();
    expect(screen.queryByText("دلتا")).toBeNull();
    expect(screen.getByText("سربه‌سر در سررسید (دارایی پایه پایین‌تر از)")).toBeTruthy();
    expect(screen.getByText(PRACTICE_TEXT.notRecentlyQuoted)).toBeTruthy();
  });

  it.each([
    ["0", "150", "quantity_out_of_range"],
    ["1001", "150", "quantity_out_of_range"],
    ["1", "0", "price_out_of_range"],
    ["1", "1.5", "price_out_of_range"],
  ])("refuses %s contracts at %s before asking the API", async (quantity, limit, code) => {
    started();
    open();
    await fillForm(quantity, limit);
    fireEvent.click(await button("ثبت سفارش مجازی"));
    expect((await screen.findByRole("alert")).textContent).toBe(failureText(code));
    expect(api.placePracticeOrder).not.toHaveBeenCalled();
  });

  it("rounds the fee up to whole rial without a floating point step", () => {
    expect(tradeFee(300_000, 0.001)).toBe(300);
    expect(tradeFee(1_000_000, 0.00103)).toBe(1_030);
    expect(tradeFee(1, 0.001)).toBe(1);
  });
});

describe("orders", () => {
  it("cancels a pending order and loads the account again", async () => {
    started({ pendingOrders: [order] });
    api.cancelPracticeOrder.mockResolvedValue({ ok: true, value: order });
    open();
    fireEvent.click(await button("لغو سفارش خرید ضمخا9025"));
    expect((await screen.findByRole("status")).textContent).toBe("سفارش لغو شد.");
    expect(api.cancelPracticeOrder).toHaveBeenCalledWith({ data: { orderId: "o" } });
    await waitFor(() => expect(api.getPractice).toHaveBeenCalledTimes(3));
  });

  it("shows what the session check saw and that the order can no longer be cancelled", async () => {
    started({
      pendingOrders: [
        {
          ...order,
          action: "sell",
          cancellable: false,
          sessionCheckedAt: "2026-12-01T06:45:00Z",
          sessionOutcome: "beyond_limit",
        },
      ],
    });
    open();
    const line = await screen.findByText(/بررسی در ساعت بازار/);
    expect(line.textContent).toContain("۱۰:۱۵");
    expect(line.textContent).toContain(outcomeText("beyond_limit", "sell"));
    expect(screen.getByText(PRACTICE_TEXT.cancelClosed)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /لغو سفارش/ })).toBeNull();
  });

  it("says when the daily check is off", async () => {
    started({ endOfDayOn: false });
    open();
    expect(await screen.findByText(PRACTICE_TEXT.endOfDayOff)).toBeTruthy();
  });
});

describe("positions", () => {
  it("sells part of a position and shows the least it brings", async () => {
    held();
    api.placePracticeOrder.mockResolvedValue({ ok: true, value: { ...order, action: "sell" } });
    open();
    fireEvent.click(await button("فروش"));
    fireEvent.change(screen.getByLabelText("تعداد برای فروش"), { target: { value: "۱" } });
    fireEvent.change(screen.getByLabelText("کف قیمت هر سهم (ریال)"), { target: { value: "130" } });
    await screen.findByText("کمترین دریافتی در صورت انجام (پس از کارمزد)");
    expect(figure("کمترین دریافتی در صورت انجام (پس از کارمزد)")).toBe("۱۲۹٬۸۷۰ ریال");
    fireEvent.click(await button("ثبت سفارش فروش مجازی"));
    expect((await screen.findByRole("status")).textContent).toContain("سفارش فروش ثبت شد");
    expect(api.placePracticeOrder.mock.calls[0][0].data).toMatchObject({
      action: "sell",
      contractSymbol: "ضمخا9025",
      quantity: 1,
      limitPrice: 130,
    });
  });

  it("refuses to offer more than can be sold", async () => {
    held();
    open();
    fireEvent.click(await button("فروش"));
    fireEvent.change(screen.getByLabelText("تعداد برای فروش"), { target: { value: "3" } });
    fireEvent.change(screen.getByLabelText("کف قیمت هر سهم (ریال)"), { target: { value: "130" } });
    fireEvent.click(await button("ثبت سفارش فروش مجازی"));
    expect((await screen.findByRole("alert")).textContent).toBe(failureText("not_sellable"));
    expect(api.placePracticeOrder).not.toHaveBeenCalled();
  });

  it("offers no sale of contracts bought today", async () => {
    held({ sellableQuantity: 0 });
    open();
    expect(await screen.findByText(PRACTICE_TEXT.nothingSellable)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "فروش" })).toBeNull();
  });

  it.each([
    ["2026-12-08", true],
    ["2026-12-09", false],
    ["2026-12-01", true],
  ])("reminds of the lapse within seven days (expiry %s: %s)", async (expiry, shown) => {
    held({ expiry });
    open();
    await screen.findByText("سود یا زیان");
    expect(screen.queryByText(PRACTICE_TEXT.lapses) !== null).toBe(shown);
  });

  it("asks before a request to exercise that loses, then sends it as accepted", async () => {
    held();
    api.requestPracticeExercise
      .mockResolvedValueOnce({ ok: false, code: "loss_not_accepted", estimate: -120_000 })
      .mockResolvedValue({ ok: true, value: { positionId: "p", exerciseRequested: true } });
    open();
    fireEvent.click(await button("ثبت درخواست اعمال"));
    const question = await screen.findByRole("group", { name: "نتیجهٔ برآوردی اعمال" });
    expect(question.textContent).toContain("−۱۲۰٬۰۰۰ ریال");
    held({ exerciseRequested: true });
    fireEvent.click(within(question).getByRole("button", { name: "با این حال ثبت شود" }));
    expect(await screen.findByText(PRACTICE_TEXT.exerciseRequested)).toBeTruthy();
    expect(api.requestPracticeExercise.mock.calls.map((call) => call[0].data)).toEqual([
      { positionId: "p", acceptLoss: false },
      { positionId: "p", acceptLoss: true },
    ]);
  });

  it("says when the result of exercising is unknown and lets the user step back", async () => {
    held();
    api.requestPracticeExercise.mockResolvedValue({ ok: false, code: "loss_not_accepted" });
    open();
    fireEvent.click(await button("ثبت درخواست اعمال"));
    expect((await screen.findByRole("alert")).textContent).toBe(PRACTICE_TEXT.lossUnknown);
    fireEvent.click(await button("انصراف"));
    expect(await button("ثبت درخواست اعمال")).toBeTruthy();
    expect(api.requestPracticeExercise).toHaveBeenCalledTimes(1);
  });

  it("withdraws a request, and neither files nor withdraws after the cut-off", async () => {
    held({ exerciseRequested: true });
    api.withdrawPracticeExercise.mockResolvedValue({
      ok: true,
      value: { positionId: "p", exerciseRequested: false, estimate: null },
    });
    open();
    const withdraw = await button("پس گرفتن درخواست اعمال");
    held({ exerciseRequested: true, exerciseClosed: true });
    fireEvent.click(withdraw);
    await waitFor(() =>
      expect(api.withdrawPracticeExercise).toHaveBeenCalledWith({ data: { positionId: "p" } }),
    );
    expect(await screen.findByText(new RegExp(PRACTICE_TEXT.exerciseClosed))).toBeTruthy();
    expect(screen.queryByRole("button", { name: /درخواست اعمال/ })).toBeNull();
  });

  it("leaves an expired position to the daily run", async () => {
    held({ expiry: "2026-11-30" });
    open();
    expect(await screen.findByText(PRACTICE_TEXT.awaitingExpiry)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "فروش" })).toBeNull();
    expect(screen.queryByRole("button", { name: /اعمال/ })).toBeNull();
  });
});

describe("balance", () => {
  const record = { cycle: 1, cash: 999_719_720, positionsNotCurrent: 0 };

  it("shows the change since the previous processed day and what is not current", async () => {
    started({
      lastProcessedDate: "2026-12-01",
      positionsValue: 276_000,
      records: [
        { ...record, date: "2026-12-01", positionsValue: 276_000, positionsNotCurrent: 1 },
        { ...record, date: "2026-11-30", positionsValue: 280_000 },
      ],
    });
    open();
    await screen.findByText("موجودی مجازی");
    expect(figure("جمع در آخرین روز پردازش‌شده")).toBe("۹۹۹٬۹۹۵٬۷۲۰ ریال");
    expect(figure("تغییر نسبت به روز پردازش‌شدهٔ قبل")).toBe("−۴٬۰۰۰ ریال");
    expect(screen.getByText(/قرارداد با قیمت روزهای قبل/).textContent).toContain("۱");
  });

  it("shows no change on the first processed day", async () => {
    started({ records: [{ ...record, date: "2026-12-01", positionsValue: 276_000 }] });
    open();
    await screen.findByText("موجودی مجازی");
    expect(screen.queryByText(/تغییر نسبت/)).toBeNull();
  });

  it("keeps the last answer and says it is old when a refresh fails", async () => {
    started();
    const client = open();
    await screen.findByText("موجودی مجازی");
    api.getPractice.mockRejectedValue(new Error("x"));
    await act(() => client.invalidateQueries());
    expect(await screen.findByText(PRACTICE_TEXT.stale)).toBeTruthy();
    expect(screen.getByText("موجودی مجازی")).toBeTruthy();
  });

  it("names every limit of the simulation", async () => {
    started();
    open();
    await screen.findByText("موجودی مجازی");
    for (const text of PRACTICE_LIMITS) expect(screen.getByText(text)).toBeTruthy();
  });

  it("leaves the title to the phone's top bar", async () => {
    started();
    render(
      <QueryClientProvider client={new QueryClient()}>
        <OptionPracticePage showTitle={false} />
      </QueryClientProvider>,
    );
    expect(await screen.findByText(PRACTICE_LABEL)).toBeTruthy();
    expect(screen.queryByRole("heading", { level: 1 })).toBeNull();
  });
});

describe("history", () => {
  const empty = { orders: [], events: [], ledger: [], records: [], next: null };
  const event = {
    id: "e",
    date: "2026-12-01",
    kind: "terms_changed",
    contractSymbol: "ضمخا9025",
    underlyingSymbol: "اخابر",
    side: "call",
    quantity: 2,
    cost: 280_280,
    amount: null,
    underlyingPrice: null,
    before: { strike: 1_400, contractSize: 1_000, expiry: "2027-01-30" },
    after: { strike: 700, contractSize: 2_000, expiry: "2027-01-30" },
  };

  it("loads nothing until a part is chosen, then goes on from the cursor", async () => {
    started();
    api.getPracticeHistory
      .mockResolvedValueOnce({
        ok: true,
        value: { ...empty, kind: "events", events: [event], next: "c1" },
      })
      .mockResolvedValueOnce({
        ok: true,
        value: { ...empty, kind: "events", events: [{ ...event, id: "f", kind: "lapsed" }] },
      });
    open();
    const tab = await button("قراردادها");
    expect(api.getPracticeHistory).not.toHaveBeenCalled();
    fireEvent.click(tab);
    expect((await screen.findByText(/پس از تعدیل/)).textContent).toContain("۷۰۰ ریال");
    fireEvent.click(await button("نمایش بیشتر"));
    expect(await screen.findByText(new RegExp(eventText("lapsed")))).toBeTruthy();
    expect(api.getPracticeHistory.mock.calls.map((call) => call[0].data.cursor)).toEqual([
      undefined,
      "c1",
    ]);
    expect(screen.queryByRole("button", { name: "نمایش بیشتر" })).toBeNull();
  });

  it.each([
    [
      "سفارش‌ها",
      { orders: [{ ...order, status: "cancelled", outcome: "cancelled", reason: "دلیل من" }] },
      /دلیل من/,
    ],
    [
      "گردش موجودی",
      {
        ledger: [
          { sequence: 1, cycle: 1, date: "2026-12-01", kind: "fee", amount: -280, balanceAfter: 5 },
        ],
      },
      /کارمزد معامله/,
    ],
    [
      "روزها",
      {
        records: [
          { date: "2026-12-01", cycle: 1, cash: 10, positionsValue: 5, positionsNotCurrent: 2 },
        ],
      },
      /۱۵ ریال/,
    ],
  ])("shows %s", async (tab, page, text) => {
    started();
    api.getPracticeHistory.mockResolvedValue({ ok: true, value: { ...empty, ...page } });
    open();
    fireEvent.click(await button(tab));
    expect(await screen.findByText(text)).toBeTruthy();
    expect(screen.getByText("دورهٔ ۱")).toBeTruthy();
  });

  it("says when there is nothing and offers a retry after a failure", async () => {
    started();
    api.getPracticeHistory.mockResolvedValueOnce({ ok: false, code: "option_practice_off" });
    api.getPracticeHistory.mockResolvedValue({ ok: true, value: { ...empty, kind: "ledger" } });
    open();
    fireEvent.click(await button("گردش موجودی"));
    fireEvent.click(await button("تلاش دوباره"));
    expect(await screen.findByText(PRACTICE_TEXT.noHistory)).toBeTruthy();
  });
});

describe("settings", () => {
  it("asks before a reset and sends the cycle the user saw", async () => {
    started({ cycle: 3 });
    api.resetPractice.mockResolvedValue({ ok: true, value: account });
    open();
    fireEvent.click(await button("شروع دوباره"));
    expect(api.resetPractice).not.toHaveBeenCalled();
    fireEvent.click(await button("بله، دوباره شروع شود"));
    expect((await screen.findByRole("status")).textContent).toBe("دورهٔ تازه شروع شد.");
    expect(api.resetPractice).toHaveBeenCalledWith({ data: { cycle: 3 } });
  });

  it.each([
    ["2099-01-01T08:00:00Z", /زمان بعدی/],
    [null, new RegExp(PRACTICE_TEXT.resetWaiting)],
  ])("says why a reset is not possible (next: %s)", async (nextResetAt, text) => {
    started({ resetAllowed: false, nextResetAt });
    open();
    expect(await screen.findByText(text)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "شروع دوباره" })).toBeNull();
  });

  it("erases only after the word is typed, then shows the start", async () => {
    started();
    api.erasePractice.mockResolvedValue({ ok: true, value: true });
    open();
    const erase = await button("پاک کردن همیشگی");
    fireEvent.click(erase);
    expect((await screen.findByRole("alert")).textContent).toBe(failureText("confirmation_needed"));
    expect(api.erasePractice).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText("واژهٔ «حذف»"), { target: { value: " حذف " } });
    api.getPractice.mockResolvedValue({ ok: false, code: "not_started" });
    fireEvent.click(erase);
    expect(await button("شروع تمرین")).toBeTruthy();
    expect(api.erasePractice).toHaveBeenCalledWith({ data: { confirmation: "حذف" } });
  });
});

describe("wording", () => {
  it.each([
    [
      "outcome",
      outcomeText,
      [
        "filled",
        "no_seller",
        "no_buyer",
        "beyond_limit",
        "depth_too_small",
        "halted",
        "no_data",
        "contract_changed",
        "expired",
        "cancelled",
        "reset",
      ],
      "نامشخص",
    ],
    [
      "event",
      eventText,
      [
        "opened",
        "added",
        "sold",
        "terms_changed",
        "exercise_requested",
        "exercise_withdrawn",
        "exercised",
        "lapsed",
        "lapsed_insufficient_cash",
        "closed_without_data",
        "reset",
      ],
      "رویداد",
    ],
    [
      "ledger",
      ledgerText,
      [
        "start",
        "buy",
        "sell",
        "fee",
        "exercise_paid",
        "exercise_received",
        "exercise_fee",
        "transfer_tax",
        "refund",
        "reset",
      ],
      "تغییر موجودی",
    ],
    [
      "failure",
      failureText,
      [
        "quantity_out_of_range",
        "price_out_of_range",
        "reason_too_long",
        "contract_expired",
        "expires_on_trading_date",
        "underlying_not_quoted",
        "too_many_orders",
        "order_already_pending",
        "insufficient_cash",
        "no_open_position",
        "not_sellable",
        "order_not_found",
        "order_decided",
        "awaiting_judgement",
        "exercise_closed",
        "loss_not_accepted",
        "reset_too_soon",
        "confirmation_needed",
        "unknown_contract",
        "not_started",
        "try_again",
        "too_many_requests",
        "idempotency_key_reused",
        "option_practice_off",
      ],
      "انجام نشد. دوباره تلاش کنید.",
    ],
  ] as const)("has a text for every %s code", (_name, textOf, codes, fallback) => {
    for (const code of codes) expect((textOf as (code: string) => string)(code)).not.toBe(fallback);
    expect((textOf as (code: string) => string)("unknown")).toBe(fallback);
  });

  it("counts whole days between dates", () => {
    expect(daysBetween("2026-12-01", "2026-12-08")).toBe(7);
    expect(daysBetween("2026-12-02", "2026-12-01")).toBe(-1);
  });
});
