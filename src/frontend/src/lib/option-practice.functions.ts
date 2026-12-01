import { createServerFn } from "@tanstack/react-start";
import { z } from "zod";
import {
  FinancialCopilotApiError,
  financialCopilotServerApi,
  requireFinancialCopilotAuth,
} from "@/integrations/financial-copilot/api-client.server";

// Feature 174: amounts are whole virtual rial, prices rial per share, dates `YYYY-MM-DD`.

export interface PracticePosition {
  id: string;
  contractSymbol: string;
  underlyingSymbol: string;
  side: "call" | "put";
  strike: number;
  contractSize: number;
  expiry: string;
  quantity: number;
  /** Contracts an order placed now may offer. */
  sellableQuantity: number;
  cost: number;
  openedOn: string;
  lastPrice: number | null;
  lastPriceDate: string | null;
  value: number | null;
  exerciseRequested: boolean;
  /** The request can no longer be filed or withdrawn. */
  exerciseClosed: boolean;
}

export interface PracticeOrder {
  id: string;
  cycle: number;
  action: "buy" | "sell";
  contractSymbol: string;
  underlyingSymbol: string;
  side: "call" | "put";
  strike: number;
  expiry: string;
  quantity: number;
  limitPrice: number;
  reserve: number;
  reason: string | null;
  createdAt: string;
  tradingDate: string;
  status: "pending" | "filled" | "unfilled" | "cancelled";
  outcome: string | null;
  sessionCheckedAt: string | null;
  sessionOutcome: string | null;
  decidedOn: string | null;
  fillPrice: number | null;
  fee: number | null;
  cancellable: boolean | null;
}

export interface PracticeRecord {
  date: string;
  cycle: number;
  cash: number;
  positionsValue: number;
  positionsNotCurrent: number;
}

export interface PracticeAccount {
  accountId: string;
  cycle: number;
  today: string;
  orderTradingDate: string;
  cash: number;
  reserved: number;
  freeCash: number;
  lastProcessedDate: string | null;
  positionsValue: number | null;
  positions: PracticePosition[];
  pendingOrders: PracticeOrder[];
  decidedOrders: PracticeOrder[];
  /** Newest first, of this cycle. */
  records: PracticeRecord[];
  nextResetAt: string | null;
  resetAllowed: boolean;
  sessionCheckOn: boolean;
  endOfDayOn: boolean;
}

export interface PracticeQuote {
  contractSymbol: string;
  underlyingSymbol: string;
  side: "call" | "put";
  strike: number;
  contractSize: number;
  expiry: string;
  bid: number | null;
  bidDepth: number | null;
  ask: number | null;
  askDepth: number | null;
  orderBookObservedAt: string | null;
  underlyingPrice: number | null;
  underlyingTradingDate: string | null;
  orderTradingDate: string;
  tradeFeeRate: number;
  /** Break-even at expiry = `breakEvenAtZero` + `breakEvenPerRial` × the price paid per share. */
  breakEvenAtZero: number;
  breakEvenPerRial: number;
  underlyingRecentlyQuoted: boolean;
  theoreticalValue: number | null;
  impliedVolatility: number | null;
  delta: number | null;
}

export interface PracticeTerms {
  strike: number;
  contractSize: number;
  expiry: string;
}

export interface PracticeEvent {
  id: string;
  date: string;
  kind: string;
  contractSymbol: string;
  underlyingSymbol: string;
  side: "call" | "put";
  quantity: number | null;
  cost: number | null;
  amount: number | null;
  underlyingPrice: number | null;
  before: PracticeTerms | null;
  after: PracticeTerms | null;
}

export interface PracticeLedgerEntry {
  sequence: number;
  cycle: number;
  date: string;
  kind: string;
  amount: number;
  balanceAfter: number;
}

export type PracticeHistoryKind = "orders" | "events" | "ledger" | "records";

export interface PracticeHistoryPage {
  kind: PracticeHistoryKind;
  orders: PracticeOrder[];
  events: PracticeEvent[];
  ledger: PracticeLedgerEntry[];
  records: PracticeRecord[];
  next: string | null;
}

export interface PracticeExercise {
  positionId: string;
  exerciseRequested: boolean;
  estimate: number | null;
}

/**
 * A refusal with its stable code: only an error's message would survive the trip to the browser. `estimate` is the loss
 * a request to exercise would mean, when that is the reason of the refusal.
 */
export type PracticeResult<T> =
  | { ok: true; value: T }
  | { ok: false; code: string; estimate?: number | null };

const BASE = "/api/v1/option-practice/me";

const id = z.string().uuid();
const quoteInput = z.object({ contract: z.string().trim().min(1).max(64) });

export const practiceOrderInput = z.object({
  action: z.enum(["buy", "sell"]),
  contractSymbol: z.string().trim().min(1).max(64),
  quantity: z.number().int(),
  limitPrice: z.number(),
  reason: z.string().max(500).optional(),
  idempotencyKey: z.string().min(8).max(64),
});

export const practiceHistoryInput = z.object({
  kind: z.enum(["orders", "events", "ledger", "records"]),
  cursor: z.string().max(64).optional(),
});

async function coded<T>(call: () => Promise<T>): Promise<PracticeResult<T>> {
  try {
    return { ok: true, value: await call() };
  } catch (error) {
    if (error instanceof FinancialCopilotApiError) {
      if (error.status === 429) return { ok: false, code: "too_many_requests" };
      if (error.problemCode && [404, 409, 422, 503].includes(error.status)) {
        const estimate = error.problem?.estimate;
        return {
          ok: false,
          code: error.problemCode,
          ...(typeof estimate === "number" ? { estimate } : {}),
        };
      }
    }
    throw error;
  }
}

export const getPractice = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    coded(() => financialCopilotServerApi<PracticeAccount>(context, BASE)),
  );

export const startPractice = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    coded(() =>
      financialCopilotServerApi<PracticeAccount>(context, `${BASE}/account`, { method: "POST" }),
    ),
  );

export const getPracticeQuote = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => quoteInput.parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeQuote>(
        context,
        `${BASE}/quote?contract=${encodeURIComponent(data.contract)}`,
      ),
    ),
  );

export const placePracticeOrder = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => practiceOrderInput.parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeOrder>(context, `${BASE}/orders`, {
        method: "POST",
        body: JSON.stringify(data),
      }),
    ),
  );

export const cancelPracticeOrder = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ orderId: id }).parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeOrder>(context, `${BASE}/orders/${data.orderId}`, {
        method: "DELETE",
      }),
    ),
  );

export const requestPracticeExercise = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ positionId: id, acceptLoss: z.boolean() }).parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeExercise>(
        context,
        `${BASE}/positions/${data.positionId}/exercise-request`,
        { method: "PUT", body: JSON.stringify({ acceptLoss: data.acceptLoss }) },
      ),
    ),
  );

export const withdrawPracticeExercise = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ positionId: id }).parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeExercise>(
        context,
        `${BASE}/positions/${data.positionId}/exercise-request`,
        { method: "DELETE" },
      ),
    ),
  );

export const getPracticeHistory = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => practiceHistoryInput.parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeHistoryPage>(
        context,
        `${BASE}/history?kind=${data.kind}` +
          (data.cursor ? `&cursor=${encodeURIComponent(data.cursor)}` : ""),
      ),
    ),
  );

export const resetPractice = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ cycle: z.number().int().min(1) }).parse(data))
  .handler(async ({ context, data }) =>
    coded(() =>
      financialCopilotServerApi<PracticeAccount>(context, `${BASE}/reset`, {
        method: "POST",
        body: JSON.stringify(data),
      }),
    ),
  );

export const erasePractice = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ confirmation: z.string().max(16) }).parse(data))
  .handler(async ({ context, data }) =>
    coded(async () => {
      await financialCopilotServerApi<void>(context, BASE, {
        method: "DELETE",
        body: JSON.stringify(data),
      });
      return true;
    }),
  );
