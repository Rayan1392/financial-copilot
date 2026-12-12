import { afterEach, describe, expect, it } from "vitest";
import {
  BALE_SCRIPT_URL,
  baleClientSupported,
  currentBaleInitData,
  isBaleMiniApp,
  loadBaleWebApp,
  readBaleLaunchInitData,
  rememberBaleLaunch,
  resetBaleScriptForTests,
} from "../bale-mini-app";
import {
  currentMiniAppMessenger,
  isMessengerMiniApp,
  miniAppEntryPath,
} from "../messenger-mini-app";

const SIGNED = "query_id=AAbale&user=%7B%22id%22%3A42%7D&auth_date=1765483200&hash=abc";

afterEach(() => {
  window.sessionStorage.clear();
  delete window.Bale;
  delete window.Telegram;
  document.head.querySelectorAll("script").forEach((script) => script.remove());
  resetBaleScriptForTests();
});

describe("Feature 202 Bale Mini App adapter", () => {
  it("is inactive in a normal browser and never loads Bale's script there", async () => {
    expect(isBaleMiniApp()).toBe(false);
    expect(currentMiniAppMessenger()).toBeNull();
    await expect(loadBaleWebApp({ timeoutMs: 10 })).resolves.toBeNull();
    expect(document.head.querySelector(`script[src="${BALE_SCRIPT_URL}"]`)).toBeNull();
  });

  it("counts a launch only when Bale hands over signed data, and remembers it for later pages", () => {
    expect(rememberBaleLaunch("")).toBe(false);
    expect(rememberBaleLaunch("a".repeat(5000))).toBe(false);
    expect(isBaleMiniApp()).toBe(false);

    expect(rememberBaleLaunch(SIGNED)).toBe(true);
    expect(isBaleMiniApp()).toBe(true);
    expect(currentBaleInitData()).toBe(SIGNED);
    expect(currentMiniAppMessenger()).toBe("bale");
    expect(isMessengerMiniApp()).toBe(true);
    expect(miniAppEntryPath("bale")).toBe("/bale");
  });

  it("prefers the live Bale initData over the launch copy", () => {
    rememberBaleLaunch(SIGNED);
    window.Bale = { WebApp: { initData: "fresh" } };
    expect(currentBaleInitData()).toBe("fresh");
  });

  it("reads signed data from a launch fragment when Bale passes one", () => {
    expect(readBaleLaunchInitData(`#tgWebAppData=${encodeURIComponent(SIGNED)}`)).toBe(SIGNED);
    expect(readBaleLaunchInitData("#guide")).toBeNull();
    expect(readBaleLaunchInitData("")).toBeNull();
  });

  it("on the entry page loads Bale's script once and gives up after the timeout", async () => {
    const first = loadBaleWebApp({ force: true, timeoutMs: 10 });
    const second = loadBaleWebApp({ force: true, timeoutMs: 10 });
    expect(document.head.querySelectorAll(`script[src="${BALE_SCRIPT_URL}"]`)).toHaveLength(1);
    await expect(first).resolves.toBeNull();
    await expect(second).resolves.toBeNull();
  });

  it("returns the already loaded Bale object without a script", async () => {
    window.Bale = { WebApp: { initData: SIGNED } };
    await expect(loadBaleWebApp({ force: true })).resolves.toBe(window.Bale.WebApp);
    expect(document.head.querySelector("script")).toBeNull();
  });

  it("reports an outdated Bale client only when Bale says so", () => {
    expect(baleClientSupported(null)).toBe(true);
    expect(baleClientSupported({})).toBe(true);
    expect(baleClientSupported({ isMiniAppSupported: true })).toBe(true);
    expect(baleClientSupported({ isMiniAppSupported: false })).toBe(false);
    expect(baleClientSupported({ isMiniAppSupported: () => false })).toBe(false);
    expect(
      baleClientSupported({
        isMiniAppSupported: () => {
          throw new Error("old");
        },
      }),
    ).toBe(true);
  });

  it("tells Telegram first when both flags exist", () => {
    rememberBaleLaunch(SIGNED);
    window.Telegram = { WebApp: { initData: "tg", ready() {}, expand() {} } };
    expect(currentMiniAppMessenger()).toBe("telegram");
    expect(miniAppEntryPath("telegram")).toBe("/tg");
  });
});
