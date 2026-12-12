import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type {
  McpCallPage,
  McpClientView,
} from "@/integrations/financial-copilot/data-tools-admin-client";

const listMcpClients = vi.fn<() => Promise<McpClientView[]>>();
const createMcpClient = vi.fn();
const revokeMcpClient = vi.fn();
const listMcpCalls = vi.fn<(query: unknown) => Promise<McpCallPage>>();

vi.mock("@/integrations/financial-copilot/data-tools-admin-client", () => ({
  listMcpClients: () => listMcpClients(),
  createMcpClient: (input: unknown) => createMcpClient(input),
  revokeMcpClient: (id: string) => revokeMcpClient(id),
  listMcpCalls: (query: unknown) => listMcpCalls(query),
}));

const { DataToolsMcpPage } = await import("../data-tools-mcp-page");
const { describeMcpError } = await import("../data-tools-mcp-format");

function client(overrides: Partial<McpClientView> = {}): McpClientView {
  return {
    id: "c1",
    name: "Noavaran pilot",
    profile: "noavaran-demo",
    tokenPrefix: "AbCdEf",
    createdAt: "2026-12-11T20:00:00Z",
    createdBy: "owner",
    expiresAt: "2027-01-10T20:00:00Z",
    revokedAt: null,
    revokedBy: null,
    requestsPerMinute: 30,
    callsPerDay: 2000,
    maxConcurrent: 2,
    lastUsedAt: null,
    status: "active",
    ...overrides,
  };
}

afterEach(() => vi.clearAllMocks());

describe("DataToolsMcpPage (Feature 204)", () => {
  it("lists clients with Persian profile and status labels", async () => {
    listMcpClients.mockResolvedValue([
      client(),
      client({ id: "c2", name: "old", status: "revoked", profile: "internal-test" }),
    ]);
    listMcpCalls.mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 50 });

    render(<DataToolsMcpPage />);

    const table = await screen.findByRole("table");
    expect(within(table).getByText("Noavaran pilot")).toBeInTheDocument();
    expect(within(table).getByText("دموی نوآوران امین")).toBeInTheDocument();
    expect(within(table).getByText("آزمایش داخلی")).toBeInTheDocument();
    expect(within(table).getByText("باطل‌شده")).toBeInTheDocument();
    // Only an active client can be revoked.
    expect(within(table).getAllByRole("button", { name: "باطل کردن" })).toHaveLength(1);
  });

  it("shows the new token once after creating a client", async () => {
    listMcpClients.mockResolvedValue([]);
    createMcpClient.mockResolvedValue({
      client: client({ name: "demo" }),
      token: "sapio_mcp_secret-token",
    });

    render(<DataToolsMcpPage />);
    await screen.findByText("هنوز کلاینتی ساخته نشده است");

    fireEvent.change(screen.getByLabelText("نام"), { target: { value: " demo " } });
    fireEvent.click(screen.getByRole("button", { name: /ساخت کلاینت و توکن/ }));

    expect(await screen.findByTestId("mcp-token")).toHaveTextContent("sapio_mcp_secret-token");
    expect(createMcpClient).toHaveBeenCalledWith(
      expect.objectContaining({ name: "demo", profile: "noavaran-demo", expiryDays: 30 }),
    );
    expect(screen.getByText(/فقط همین یک بار/)).toBeInTheDocument();
  });

  it("shows the API's refusal text", () => {
    const error = new FinancialCopilotApiError("bad", 400, undefined, undefined, undefined, {
      error: "name must be 1–100 characters.",
    });
    expect(describeMcpError(error)).toBe("name must be 1–100 characters.");
    expect(describeMcpError(new FinancialCopilotApiError("x", 403))).toBe(
      "دسترسی مدیریت داده لازم است.",
    );
  });

  it("filters the call audit by outcome", async () => {
    listMcpClients.mockResolvedValue([client()]);
    listMcpCalls.mockResolvedValue({
      items: [
        {
          id: 1,
          clientId: "c1",
          clientName: "Noavaran pilot",
          tool: "screen_market",
          argumentSummary: '{"expression":"volume > 1"}',
          calledAt: "2026-12-11T21:00:00Z",
          durationMs: 120,
          rows: 37,
          outcome: "ok",
          errorCode: null,
          correlationId: "x",
        },
      ],
      total: 1,
      page: 1,
      pageSize: 50,
    });

    render(<DataToolsMcpPage />);
    fireEvent.mouseDown(screen.getByRole("tab", { name: "فراخوانی‌ها" }));
    const table = await screen.findByRole("table");
    expect(within(table).getByText("screen_market")).toBeInTheDocument();
    expect(within(table).getByText("موفق")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("نتیجه"), { target: { value: "error" } });
    await waitFor(() =>
      expect(listMcpCalls).toHaveBeenLastCalledWith(
        expect.objectContaining({ outcome: "error", page: 1 }),
      ),
    );
  });
});
