// BUG-150: a silent token refresh for the same user must not be reported as a session change.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  completeTahlilAppLaunch,
  logout,
  sessionIdentityKey,
  subscribeToAuthChanges,
  type AuthChange,
} from "../auth";

function token(claims: Record<string, unknown>) {
  const encode = (value: unknown) =>
    btoa(JSON.stringify(value)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  return `${encode({ alg: "none" })}.${encode({
    exp: Math.floor(Date.now() / 1000) + 900,
    "financial_copilot:tenant_id": "tenant-1",
    sub: "user-1",
    role: ["User"],
    "financial_copilot:permission": ["chat:ask", "alerts:read"],
    ...claims,
  })}.signature`;
}

function sessionResponse(accessToken: string) {
  return new Response(JSON.stringify({ accessToken, accessTokenExpiresAt: "", user: {} }), {
    status: 200,
    headers: { "Content-Type": "application/json" },
  });
}

describe("auth-changed identity", () => {
  const changes: AuthChange[] = [];
  let unsubscribe: () => void;

  beforeEach(() => {
    changes.length = 0;
    unsubscribe = subscribeToAuthChanges((change) => changes.push(change));
  });

  afterEach(async () => {
    unsubscribe();
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 204 })));
    await logout();
    vi.unstubAllGlobals();
    sessionStorage.clear();
  });

  async function signInWith(accessToken: string) {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(sessionResponse(accessToken)));
    await completeTahlilAppLaunch("code");
  }

  it("first sign-in, same-identity renewal, changed role, another user, sign-out", async () => {
    await signInWith(token({}));
    await signInWith(token({ exp: Math.floor(Date.now() / 1000) + 1800 }));
    await signInWith(token({ role: ["User", "Admin"] }));
    await signInWith(token({ sub: "user-2", role: ["User", "Admin"] }));
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 204 })));
    await logout();

    expect(changes.map((change) => change.identityChanged)).toEqual([
      true,
      false,
      true,
      true,
      true,
    ]);
  });

  it("an event without a detail counts as a change", () => {
    window.dispatchEvent(new Event("financial-copilot-auth-changed"));
    expect(changes).toEqual([{ identityChanged: true }]);
  });

  it("the identity key ignores claim order and expiry, and is null without a valid token", () => {
    const a = token({ "financial_copilot:permission": ["alerts:read", "chat:ask"] });
    const b = token({ exp: 1 });
    expect(sessionIdentityKey(a)).toBe(sessionIdentityKey(b));
    expect(sessionIdentityKey(null)).toBeNull();
    expect(sessionIdentityKey("not-a-jwt")).toBeNull();
  });
});
