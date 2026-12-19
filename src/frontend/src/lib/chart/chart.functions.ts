/**
 * Feature 215 C1: server functions for the Sapio chart. They read `GET /api/v1/charts/status` and
 * `GET /api/v1/charts/bars` with the signed-in user's token. The chart is free (no credit).
 */
import { createServerFn } from "@tanstack/react-start";
import { z } from "zod";
import {
  FinancialCopilotApiError,
  financialCopilotServerApi,
  requireFinancialCopilotAuth,
} from "@/integrations/financial-copilot/api-client.server";
import type { ChartBarsOutcome, ChartBarsPage } from "./types";

export const getChartStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) => {
    try {
      return await financialCopilotServerApi<{ enabled: boolean; advancedDrawings?: boolean }>(
        context,
        "/api/v1/charts/status",
      );
    } catch {
      // An older API without the endpoint, or a failure: the chart stays hidden rather than breaking the page.
      return { enabled: false, advancedDrawings: false };
    }
  });

const barsInput = z.object({
  priceSource: z.enum(["Close", "Last"]).default("Close"),
  symbol: z.string().trim().min(1).max(40).optional(),
  insCode: z
    .union([z.number().int().positive(), z.string().regex(/^[1-9][0-9]{0,18}$/)])
    .optional(),
  tf: z.enum(["D", "W", "M"]).default("D"),
  basis: z.enum(["adjusted", "raw"]).default("adjusted"),
  before: z
    .string()
    .regex(/^\d{4}-\d{2}-\d{2}$/)
    .optional(),
  limit: z.number().int().min(1).max(1500).optional(),
});

export type ChartBarsInput = z.input<typeof barsInput>;

export const getChartBars = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: ChartBarsInput) => barsInput.parse(data))
  .handler(async ({ context, data }): Promise<ChartBarsOutcome> => {
    const params = new URLSearchParams({
      tf: data.tf,
      basis: data.basis,
      priceSource: data.priceSource,
    });
    if (data.insCode) params.set("insCode", String(data.insCode));
    else if (data.symbol) params.set("symbol", data.symbol);
    if (data.before) params.set("before", data.before);
    if (data.limit) params.set("limit", String(data.limit));
    try {
      const page = await financialCopilotServerApi<ChartBarsPage>(
        context,
        `/api/v1/charts/bars?${params}`,
      );
      if ((page.priceSource ?? "Close") !== data.priceSource)
        throw new Error("Chart source mismatch");
      return { kind: "ok", page };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 404)
        return {
          kind: "notFound",
          reason:
            error.problemCode === "UnknownSymbol"
              ? "unknownSymbol"
              : error.problemCode === "NoBars"
                ? "noBars"
                : "closed",
        };
      throw error;
    }
  });

export const getStructureStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{ enabled: boolean; creditsPerSymbolPerDay: number }>(
      context,
      "/api/v1/charts/structure/status",
    ),
  );

const structureInput = z.object({
  priceSource: z.enum(["Close", "Last"]).default("Close"),
  symbol: z.string().trim().min(1).max(40),
  version: z.string().length(16),
});

export const openStructure = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof structureInput>) => structureInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./structure").StructureResult>(
        context,
        "/api/v1/charts/structure",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getDivergenceStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{ enabled: boolean; credits: number }>(
      context,
      "/api/v1/charts/divergences/status",
    ),
  );

const divergenceInput = z.object({
  priceSource: z.enum(["Close", "Last"]).default("Close"),
  symbol: z.string().trim().min(1).max(40),
  version: z.string().length(16),
  timeframe: z.enum(["Daily", "Weekly", "Monthly"]),
  basis: z.literal("Adjusted"),
});

export const scanDivergences = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./divergences").ScanResult>(
        context,
        "/api/v1/charts/divergences",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getPatternStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{ enabled: boolean; credits: number }>(
      context,
      "/api/v1/charts/patterns/status",
    ),
  );

export const scanPatterns = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./patterns").PatternResponse>(
        context,
        "/api/v1/charts/patterns",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const layoutRequest = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: { action: string; body: string }) =>
    z
      .object({
        action: z.enum([
          "list",
          "open",
          "slot",
          "create",
          "autosave",
          "replace",
          "delete",
          "rename",
          "choose",
        ]),
        body: z.string().max(100000),
      })
      .parse(data),
  )
  .handler(async ({ context, data }) => {
    try {
      const value = await financialCopilotServerApi<unknown>(context, "/api/v1/charts/layouts", {
        method: "POST",
        body: JSON.stringify({ ...JSON.parse(data.body), action: data.action }),
      });
      return { code: 200, json: JSON.stringify(value) };
    } catch (error) {
      return { code: error instanceof FinancialCopilotApiError ? error.status : 503, json: "" };
    }
  });

export const getTriangleStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{
      enabled: boolean;
      credits: number;
      kinds: import("./triangles").TriangleKind[];
    }>(context, "/api/v1/charts/triangles/status"),
  );

export const scanTriangles = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./triangles").TriangleResponse>(
        context,
        "/api/v1/charts/triangles",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getFlagStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{
      enabled: boolean;
      credits: number;
      kinds: import("./triangles").TriangleKind[];
    }>(context, "/api/v1/charts/flags/status"),
  );

export const scanFlags = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./triangles").TriangleResponse>(
        context,
        "/api/v1/charts/flags",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getRectangleStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{
      enabled: boolean;
      credits: number;
      kinds: import("./triangles").TriangleKind[];
    }>(context, "/api/v1/charts/rectangles/status"),
  );

export const scanRectangles = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./triangles").TriangleResponse>(
        context,
        "/api/v1/charts/rectangles",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getShoulderStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{
      enabled: boolean;
      credits: number;
      kinds: import("./triangles").TriangleKind[];
    }>(context, "/api/v1/charts/shoulders/status"),
  );

export const scanShoulders = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./triangles").TriangleResponse>(
        context,
        "/api/v1/charts/shoulders",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });

export const getWedgeStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<{
      enabled: boolean;
      credits: number;
      kinds: import("./triangles").TriangleKind[];
    }>(context, "/api/v1/charts/wedges/status"),
  );

export const scanWedges = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: z.input<typeof divergenceInput>) => divergenceInput.parse(data))
  .handler(async ({ context, data }) => {
    try {
      return await financialCopilotServerApi<import("./triangles").TriangleResponse>(
        context,
        "/api/v1/charts/wedges",
        { method: "POST", body: JSON.stringify(data) },
      );
    } catch (error) {
      if (error instanceof FinancialCopilotApiError && error.status === 402)
        return { status: "Insufficient" as const, data: null };
      throw error;
    }
  });
