import { render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

const auth = vi.hoisted(() => ({
  getAuthenticatedUser: vi.fn(),
  signInWithMiniApp: vi.fn(),
  linkFromMiniApp: vi.fn(),
}));

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock("@/routes/auth", () => ({
  AuthScreen: ({ redirect }: { redirect: string }) => (
    <div data-testid="auth-screen">{redirect}</div>
  ),
}));
vi.mock("@/integrations/financial-copilot/auth", () => {
  class FinancialCopilotAuthError extends Error {
    constructor(
      message: string,
      public status: number,
      public type?: string,
    ) {
      super(message);
    }
  }
  return { ...auth, FinancialCopilotAuthError };
});

import { FinancialCopilotAuthError } from "@/integrations/financial-copilot/auth";
import { resetBaleScriptForTests } from "@/lib/messenger-mini-app/bale-mini-app";
import { MessengerMiniAppEntry } from "../messenger-mini-app-entry";

const SIGNED = "query_id=AAbale&user=%7B%22id%22%3A42%7D&auth_date=1765483200&hash=abc";

afterEach(() => {
  window.sessionStorage.clear();
  delete window.Bale;
  resetBaleScriptForTests();
  vi.clearAllMocks();
});

describe("Feature 202 Bale Mini App entry (/bale)", () => {
  it("asks for a Bale update when Bale says this client cannot run Mini Apps", async () => {
    window.Bale = { WebApp: { initData: "", isMiniAppSupported: false } };
    render(<MessengerMiniAppEntry messenger="bale" />);
    expect(await screen.findByText("نسخهٔ بله را به‌روز کنید")).toBeInTheDocument();
    expect(auth.signInWithMiniApp).not.toHaveBeenCalled();
  });

  it("outside Bale points to the Sapio bot on Bale", async () => {
    window.Bale = { WebApp: { initData: "" } };
    render(<MessengerMiniAppEntry messenger="bale" />);
    expect(await screen.findByText("این صفحه برای بله است")).toBeInTheDocument();
    expect(screen.getByText("باز کردن بازوی ساپیو").getAttribute("href")).toBe(
      "https://ble.ir/SapioBot",
    );
  });

  it("signs a linked Bale user in with Bale's signed data and goes to the start target", async () => {
    window.Bale = { WebApp: { initData: SIGNED, ready: vi.fn() } };
    auth.getAuthenticatedUser.mockResolvedValue(null);
    auth.signInWithMiniApp.mockResolvedValue({ startParameter: "market" });
    const replace = vi.fn();
    vi.spyOn(window, "location", "get").mockReturnValue({
      ...window.location,
      hash: "",
      replace,
    } as Location);

    render(<MessengerMiniAppEntry messenger="bale" />);

    await waitFor(() => expect(replace).toHaveBeenCalledWith("/m/market"));
    expect(auth.signInWithMiniApp).toHaveBeenCalledWith("bale", SIGNED);
    expect(window.Bale.WebApp?.ready).toHaveBeenCalled();
    vi.restoreAllMocks();
  });

  it("shows the password form with the Bale link step for an unlinked Bale user", async () => {
    window.Bale = { WebApp: { initData: SIGNED } };
    auth.getAuthenticatedUser.mockResolvedValue(null);
    auth.signInWithMiniApp.mockRejectedValue(
      new FinancialCopilotAuthError("x", 404, "https://financialcopilot/errors/bale-not-linked"),
    );

    render(<MessengerMiniAppEntry messenger="bale" />);

    expect(await screen.findByText("این بله هنوز به حساب ساپیو وصل نیست.")).toBeInTheDocument();
    expect(screen.getByTestId("auth-screen").textContent).toBe("/bale?link=1");
  });
});
