import { afterEach, describe, expect, it } from "vitest";
import {
  captureTelegramLaunch,
  currentInitData,
  externalLinkKind,
  isTelegramMiniApp,
  miniAppDestination,
  readLaunchInitData,
  startParameterTarget,
} from "../telegram-mini-app";

const SIGNED = "query_id=AAE&user=%7B%22id%22%3A42%7D&auth_date=1765483200&signature=abc&hash=def";
const LAUNCH_HASH = `#tgWebAppData=${encodeURIComponent(SIGNED)}&tgWebAppVersion=10.1&tgWebAppPlatform=android`;

afterEach(() => {
  window.sessionStorage.clear();
  delete window.Telegram;
});

describe("Feature 200 Telegram Mini App adapter", () => {
  it("reads the signed initData from Telegram's launch hash only", () => {
    expect(readLaunchInitData(LAUNCH_HASH)).toBe(SIGNED);
    expect(readLaunchInitData("#guide")).toBeNull();
    expect(readLaunchInitData("")).toBeNull();
    expect(readLaunchInitData(`#tgWebAppData=${"a".repeat(5000)}`)).toBeNull();
  });

  it("is inactive in a normal browser and remembers a Telegram launch for later pages", () => {
    expect(captureTelegramLaunch({ hash: "" })).toBe(false);
    expect(isTelegramMiniApp()).toBe(false);

    expect(captureTelegramLaunch({ hash: LAUNCH_HASH })).toBe(true);
    expect(captureTelegramLaunch({ hash: "" })).toBe(true);
    expect(currentInitData()).toBe(SIGNED);
  });

  it("prefers the live Telegram initData over the launch copy", () => {
    captureTelegramLaunch({ hash: LAUNCH_HASH });
    window.Telegram = { WebApp: { initData: "fresh", ready() {}, expand() {} } };
    expect(currentInitData()).toBe("fresh");
  });

  it("maps start parameters through a closed list", () => {
    expect(startParameterTarget("market")).toBe("/m/market");
    expect(startParameterTarget("watchlist")).toBe("/m/watchlist");
    expect(startParameterTarget("../admin")).toBe("/m");
    expect(startParameterTarget(undefined)).toBe("/m");
  });

  it("keeps only internal mobile redirects", () => {
    expect(miniAppDestination("/m/history?x=1", "market")).toBe("/m/history?x=1");
    expect(miniAppDestination("/admin", "market")).toBe("/m/market");
    expect(miniAppDestination("//evil.example/m", null)).toBe("/m");
    expect(miniAppDestination("https://evil.example/m", null)).toBe("/m");
    expect(miniAppDestination(null, null)).toBe("/m");
  });

  it("opens t.me inside Telegram and other sites in the browser", () => {
    const origin = "https://sapioai.ir";
    expect(externalLinkKind("https://t.me/SapioAI_Support", origin)).toBe("telegram");
    expect(externalLinkKind("https://www.instagram.com/sapioai.ir", origin)).toBe("browser");
    expect(externalLinkKind("/guide", origin)).toBeNull();
    expect(externalLinkKind("https://sapioai.ir/guide", origin)).toBeNull();
    expect(externalLinkKind("mailto:a@b.c", origin)).toBeNull();
  });
});
