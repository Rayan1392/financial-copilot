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
  /**
   * Change 174 broker-style-terminal (OQ-267): the newest stored trade price, for an estimate beside the end-of-day value;
   * it is in no balance or total. Null without a quote.
   */
  latestPrice: number | null;
  latestTradingDate: string | null;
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
  /** Change 174 broker-style-terminal: for the estimate with the latest price, which takes off a sale's fee. */
  tradeFeeRate: number;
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

/** `orders`: decided orders; `trades` (Change 174 broker-style-terminal): filled orders only. */
export type PracticeHistoryKind = "orders" | "trades" | "events" | "ledger" | "records";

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

// Change 174 broker-style-terminal: the shared two-sided chain. A missing figure is null, never 0.

const price = z.number().nullable();
const depth = z.number().int().nullable();
const isoDate = z.string().regex(/^\d{4}-\d{2}-\d{2}$/);

const chainContractSchema = z.object({
  symbol: z.string().min(1).max(64),
  side: z.enum(["call", "put"]),
  strike: z.number().positive(),
  contractSize: z.number().int().positive(),
  lastPrice: price,
  /** (last − yesterday's price) ÷ yesterday's price of `sessionDate`, in percent. */
  lastChangePercent: price,
  closingPrice: price,
  closingChangePercent: price,
  /** Session of the stored prices: the contract's last trade. */
  sessionDate: isoDate.nullable(),
  bid: price,
  bidDepth: depth,
  ask: price,
  askDepth: depth,
  openInterest: depth,
  theoreticalValue: price,
  /** A fraction: 0.42 is 42%. */
  impliedVolatility: price,
});

const chainSchema = z.object({
  underlyingSymbol: z.string().min(1),
  underlyingPrice: price,
  underlyingTradingDate: isoDate.nullable(),
  underlyingChangePercent: price,
  expiry: isoDate,
  expiries: z.array(isoDate).max(64),
  /** The listed strike nearest the underlying's price; the table opens there. */
  atTheMoneyStrike: price,
  rows: z
    .array(
      z.object({
        strike: z.number().positive(),
        call: chainContractSchema.nullable(),
        put: chainContractSchema.nullable(),
      }),
    )
    .max(2_000),
  /** Time of the stored order books. */
  orderBookObservedAt: z.string().nullable(),
  /** False: the model figures failed or were slow and are left out. */
  figuresAvailable: z.boolean(),
  /** When the shared chain was read on the server. */
  computedAt: z.string(),
});

const underlyingsSchema = z.object({
  symbols: z.array(z.string().min(1).max(64)).max(1_000),
  /** The one with the largest option trade value in the newest end-of-day snapshot. */
  suggested: z.string().nullable(),
  /** The company's name of each symbol, by symbol; absent from an API older than the search. */
  names: z.record(z.string(), z.string().max(300)).default({}),
});

export type PracticeChainContract = z.infer<typeof chainContractSchema>;
export type PracticeChain = z.infer<typeof chainSchema>;
export type PracticeChainRow = PracticeChain["rows"][number];
export type PracticeUnderlyings = z.infer<typeof underlyingsSchema>;

export const practiceChainInput = z.object({
  underlying: z.string().trim().min(1).max(64),
  expiry: isoDate.optional(),
});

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
  kind: z.enum(["orders", "trades", "events", "ledger", "records"]),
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

/** Underlyings with a listed option. The answer is checked before it reaches the page. */
export const getPracticeUnderlyings = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    coded(async () =>
      underlyingsSchema.parse(
        await financialCopilotServerApi<unknown>(context, `${BASE}/underlyings`),
      ),
    ),
  );

/** The chain of an underlying and expiry (the nearest when absent). The answer is checked before it reaches the page. */
export const getPracticeChain = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => practiceChainInput.parse(data))
  .handler(async ({ context, data }) =>
    coded(async () =>
      chainSchema.parse(
        await financialCopilotServerApi<unknown>(
          context,
          `${BASE}/chain?underlying=${encodeURIComponent(data.underlying)}` +
            (data.expiry ? `&expiry=${data.expiry}` : ""),
        ),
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
