import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type {
  ShareholderBackfill,
  ShareholderInstrument,
  ShareholderRun,
  ShareholderStatus,
} from "@/integrations/financial-copilot/shareholders-admin-client";

// Change 181 «history-backfill»: the block «دریافت فهرست‌های گذشته» of the major shareholders admin page.

const startShareholderBackfill = vi.fn();
const stopShareholderBackfill = vi.fn();
const resumeShareholderBackfill = vi.fn();

vi.mock("@/integrations/financial-copilot/shareholders-admin-client", () => ({
  startShareholderBackfill: (days: number, code?: string) => startShareholderBackfill(days, code),
  stopShareholderBackfill: (id: string) => stopShareholderBackfill(id),
  resumeShareholderBackfill: (id: string) => resumeShareholderBackfill(id),
}));

const { ShareholderBackfillSection } = await import("../major-shareholders-backfill");
const { backfillEstimate, backfillEstimateText, describeBackfillError } =
  await import("../major-shareholders-format");

// Beyond Number.MAX_SAFE_INTEGER: the block must pass it on as the string it received.
const FOOLAD = "46348559193224090";
const RUN_ID = "22222222-2222-2222-2222-222222222222";
const foolad: ShareholderInstrument = {
  instrumentCode: FOOLAD,
  symbol: "فولاد",
  name: "فولاد مبارکه اصفهان",
  isin: "IRO1FOLD0009",
};

function run(overrides: Partial<ShareholderRun> = {}): ShareholderRun {
  return {
    id: RUN_ID,
    trigger: "Manual",
    scope: "Backfill",
    instrumentCode: null,
    slot: null,
    requestedBy: "User:admin",
    status: "Running",
    publishedFor: null,
    afterSession: null,
    planned: 700,
    processed: 120,
    changed: 100,
    unchanged: 15,
    empty: 2,
    refused: 0,
    failed: 3,
    rowsDropped: 0,
    requestedAt: "2026-12-03T14:00:00Z",
    startedAt: "2026-12-03T14:00:10Z",
    completedAt: null,
    lastError: null,
    ...overrides,
  };
}

function backfill(overrides: Partial<ShareholderRun> = {}): ShareholderBackfill {
  return {
    run: run(overrides),
    from: "2026-10-19",
    lastInstrumentCode: FOOLAD,
    attempts: 0,
    snapshotsStored: 840,
  };
}

function status(overrides: Partial<ShareholderStatus> = {}): ShareholderStatus {
  return {
    enabled: true,
    scheduleEnabled: true,
    scheduleTehran: ["Saturday 19:00"],
    nextAttempt: null,
    lastPublishedFor: null,
    lastAfterSession: null,
    activeRun: null,
    recentRuns: [],
    backfill: null,
    ordinaryShares: 700,
    delayBetweenRequestsMilliseconds: 300,
    backfillMaxDays: 400,
    ...overrides,
  };
}

function show(state: ShareholderStatus, selected: ShareholderInstrument | null = null) {
  const onChanged = vi.fn().mockResolvedValue(undefined);
  render(<ShareholderBackfillSection status={state} selected={selected} onChanged={onChanged} />);
  return onChanged;
}

describe("ShareholderBackfillSection", () => {
  afterEach(() => {
    startShareholderBackfill.mockReset();
    stopShareholderBackfill.mockReset();
    resumeShareholderBackfill.mockReset();
  });

  it("shows the estimate for the chosen depth and starts all symbols after a confirmation", async () => {
    startShareholderBackfill.mockResolvedValue(
      backfill({ status: "Queued", planned: 0, processed: 0 }),
    );
    const onChanged = show(status());

    expect(
      screen.getByText(/همهٔ نمادها \(۷۰۰ سهم\): حدود ۱۲ تا ۲۳ هزار درخواست · ۱٫۵ تا ۲٫۹ ساعت/),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "دریافت گذشتهٔ این نماد" })).toBeDisabled();

    fireEvent.change(screen.getByRole("combobox", { name: "چند روز به عقب" }), {
      target: { value: "90" },
    });
    expect(screen.getByText(/حدود ۲۳ تا ۴۶ هزار درخواست/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "شروع دریافت برای همه نمادها" }));
    expect(startShareholderBackfill).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole("button", { name: "بله، شروع کن" }));

    await waitFor(() => expect(startShareholderBackfill).toHaveBeenCalledWith(90, undefined));
    expect(
      await screen.findByText(
        "دریافت فهرست‌های گذشتهٔ همهٔ نمادها در صف پردازش پس‌زمینه قرار گرفت.",
      ),
    ).toBeInTheDocument();
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it("offers only the depths the server allows", () => {
    show(status({ backfillMaxDays: 120 }));

    const options = screen.getAllByRole("option").map((option) => option.textContent);
    expect(options).toEqual(["۴۵ روز (حدود ۳۰ روز معاملاتی)", "۹۰ روز"]);
  });

  it("starts one symbol with its code as a string", async () => {
    startShareholderBackfill.mockResolvedValue(
      backfill({ status: "Queued", planned: 0, processed: 0, instrumentCode: FOOLAD }),
    );
    show(status(), foolad);

    expect(
      screen.getByText(/فقط فولاد: حدود ۱۷ تا ۳۳ درخواست · کمتر از دو دقیقه/),
    ).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "دریافت گذشتهٔ فولاد" }));

    await waitFor(() => expect(startShareholderBackfill).toHaveBeenCalledWith(45, FOOLAD));
    expect(
      await screen.findByText("دریافت فهرست‌های گذشتهٔ فولاد در صف قرار گرفت."),
    ).toBeInTheDocument();
  });

  it("says so when another backfill was already active", async () => {
    startShareholderBackfill.mockResolvedValue(backfill());
    show(status(), foolad);

    fireEvent.click(screen.getByRole("button", { name: "دریافت گذشتهٔ فولاد" }));

    expect(await screen.findByText(/از قبل فعال است/)).toBeInTheDocument();
  });

  it("shows the progress of a running backfill and stops it after a confirmation", async () => {
    stopShareholderBackfill.mockResolvedValue(backfill({ status: "Aborted" }));
    const onChanged = show(status({ backfill: backfill() }));

    expect(screen.getByText("در حال دریافت فهرست‌های گذشته")).toBeInTheDocument();
    expect(screen.getByText("۱۲۰ از ۷۰۰ نماد · ۸۴۰ فهرست ذخیره شد · ۳ خطا")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "شروع دریافت برای همه نمادها" })).toBeDisabled();
    expect(screen.getByRole("combobox", { name: "چند روز به عقب" })).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "توقف" }));
    fireEvent.click(await screen.findByRole("button", { name: "بله، متوقف کن" }));

    await waitFor(() => expect(stopShareholderBackfill).toHaveBeenCalledWith(RUN_ID));
    expect(await screen.findByText(/دریافت متوقف شد/)).toBeInTheDocument();
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it("tells a pause for the daily run from a run that has not started", () => {
    const { unmount } = render(
      <ShareholderBackfillSection
        status={status({ backfill: backfill({ status: "Queued" }) })}
        selected={null}
        onChanged={vi.fn()}
      />,
    );
    expect(screen.getByText("مکث برای اجرای روزانه؛ از همان‌جا ادامه می‌دهد")).toBeInTheDocument();
    unmount();

    show(status({ backfill: backfill({ status: "Queued", planned: 0, processed: 0 }) }));
    expect(screen.getByText("دریافت فهرست‌های گذشته در صف است")).toBeInTheDocument();
    expect(screen.getByText(/هنوز شروع نشده/)).toBeInTheDocument();
  });

  it("shows why a backfill was aborted and continues it", async () => {
    resumeShareholderBackfill.mockResolvedValue(backfill({ status: "Queued" }));
    show(
      status({
        backfill: backfill({
          status: "Aborted",
          completedAt: "2026-12-03T15:00:00Z",
          lastError: "Stopped after 20 failed instruments in a row. Last: فولاد: status 403",
        }),
      }),
    );

    expect(screen.getByText(/Stopped after 20 failed instruments in a row/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "شروع دریافت برای همه نمادها" })).toBeEnabled();
    fireEvent.click(screen.getByRole("button", { name: "ادامه" }));

    await waitFor(() => expect(resumeShareholderBackfill).toHaveBeenCalledWith(RUN_ID));
    expect(await screen.findByText(/دوباره در صف قرار گرفت/)).toBeInTheDocument();
  });

  it("names a stop by the admin in Persian", () => {
    show(
      status({
        backfill: backfill({ status: "Aborted", lastError: "Stopped by User:42." }),
      }),
    );

    expect(screen.getByText("با دستور مدیر متوقف شد.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "ادامه" })).toBeEnabled();
  });

  it("offers no continuation for a completed backfill", () => {
    show(status({ backfill: backfill({ status: "Completed", processed: 700 }) }));

    expect(screen.getByText("آخرین دریافت فهرست‌های گذشته")).toBeInTheDocument();
    expect(screen.getByText(/۷۰۰ از ۷۰۰ نماد/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "ادامه" })).not.toBeInTheDocument();
  });

  it("starts nothing while the feature is switched off", () => {
    show(status({ enabled: false }), foolad);

    expect(screen.getByRole("button", { name: "شروع دریافت برای همه نمادها" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "دریافت گذشتهٔ فولاد" })).toBeDisabled();
  });

  it("explains a refused continuation", async () => {
    resumeShareholderBackfill.mockRejectedValue(new FinancialCopilotApiError("Conflict", 409));
    const onChanged = show(status({ backfill: backfill({ status: "Abandoned" }) }));

    fireEvent.click(screen.getByRole("button", { name: "ادامه" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "فقط دریافتِ متوقف‌شده یا نیمه‌کاره ادامه پیدا می‌کند",
    );
    await waitFor(() => expect(onChanged).toHaveBeenCalledTimes(1));
  });
});

describe("backfill estimate", () => {
  it("counts one request for two consecutive sessions at best and one per session at worst", () => {
    // 45 days: 32 sessions → 17 to 33 requests a share, 0.45 s each.
    expect(backfillEstimate(45, 700, 300)).toEqual({
      minRequests: 11_900,
      maxRequests: 23_100,
      minSeconds: 5355,
      maxSeconds: 10_395,
    });
  });

  it("is written in requests and in the unit of time that fits", () => {
    expect(backfillEstimateText(backfillEstimate(45, 700, 300))).toBe(
      "حدود ۱۲ تا ۲۳ هزار درخواست · ۱٫۵ تا ۲٫۹ ساعت",
    );
    expect(backfillEstimateText(backfillEstimate(45, 1, 300))).toBe(
      "حدود ۱۷ تا ۳۳ درخواست · کمتر از دو دقیقه",
    );
    expect(backfillEstimateText(backfillEstimate(365, 10, 300))).toBe(
      "حدود ۱٬۳۲۰ تا ۲٬۶۲۰ درخواست · ۱۰ تا ۲۰ دقیقه",
    );
  });
});

describe("describeBackfillError", () => {
  it("reads a refusal by the action that was refused", () => {
    expect(describeBackfillError(new FinancialCopilotApiError("Bad Request", 400), "start")).toBe(
      "این عمق دریافت مجاز نیست.",
    );
    expect(describeBackfillError(new FinancialCopilotApiError("Conflict", 409), "stop")).toBe(
      "این دریافت پیش از این تمام شده است.",
    );
    expect(describeBackfillError(new FinancialCopilotApiError("Not Found", 404), "resume")).toBe(
      "این دریافت پیدا نشد.",
    );
    // A switched-off feature or an unknown symbol on start reads as on the rest of the page.
    expect(describeBackfillError(new FinancialCopilotApiError("Conflict", 409), "start")).toContain(
      "TsetmcShareholders__Enabled",
    );
    expect(describeBackfillError(new FinancialCopilotApiError("Not Found", 404), "start")).toBe(
      "این نماد سهم عادیِ فعال در فهرست نمادها نیست.",
    );
  });
});
