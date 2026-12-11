// Feature 200 browser check (AC-7, AC-8): `/tg` inside a fake Telegram WebView signs in from initData and lands on
// `/m`, follows Telegram's light scheme, shows no install prompt; outside Telegram telegram.org is never requested.
// Run against `npm run dev -- --port 5187`: APP_URL=http://127.0.0.1:5187 node scripts/telegram-mini-app.browser.mjs
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import { chromium } from "playwright-core";

const app = process.env.APP_URL ?? "http://127.0.0.1:5187";
const executablePath = [
  process.env.CHROME_PATH,
  "/opt/pw-browsers/chromium",
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
].find((path) => path && existsSync(path));

const browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });
const userId = "593d6e64-33e7-4ed1-990a-74fb928b55dc";
const tenantId = "a1d71fee-8d59-46ba-8e4f-8e5868e46b2f";
const accessToken = `e30.${Buffer.from(
  JSON.stringify({
    sub: userId,
    exp: Math.floor(Date.now() / 1000) + 3600,
    "financial_copilot:tenant_id": tenantId,
    amr: "telegram-mini-app",
  }),
).toString("base64url")}.signature`;
const initData =
  "query_id=AAE&user=%7B%22id%22%3A42%7D&auth_date=1765483200&signature=abc&hash=def";

const FAKE_TELEGRAM = `
  window.__tg = { calls: [] };
  const record = (name) => (...args) => window.__tg.calls.push([name, ...args]);
  window.Telegram = { WebApp: {
    initData: ${JSON.stringify(initData)}, colorScheme: "light", version: "10.1",
    ready: record("ready"), expand: record("expand"), disableVerticalSwipes: record("disableVerticalSwipes"),
    setHeaderColor: record("setHeaderColor"), setBackgroundColor: record("setBackgroundColor"),
    openLink: record("openLink"), openTelegramLink: record("openTelegramLink"),
    BackButton: { show: record("back.show"), hide: record("back.hide"), onClick: record("back.onClick"), offClick: record("back.offClick") },
  } };`;

async function context({ linked }) {
  const ctx = await browser.newContext({
    viewport: { width: 390, height: 780 },
    isMobile: true,
    hasTouch: true,
    locale: "fa-IR",
    serviceWorkers: "block",
  });
  const telegramRequests = [];
  const sessionBodies = [];
  await ctx.route("https://telegram.org/**", (route) => {
    telegramRequests.push(route.request().url());
    return route.fulfill({ contentType: "text/javascript", body: FAKE_TELEGRAM });
  });
  await ctx.route("**/api/**", async (route) => {
    const request = route.request();
    const cors = {
      "access-control-allow-origin": new URL(app).origin,
      "access-control-allow-credentials": "true",
      "access-control-allow-headers": "authorization, content-type, x-correlation-id",
      "access-control-allow-methods": "GET, POST, PUT, OPTIONS",
    };
    if (request.method() === "OPTIONS") return route.fulfill({ status: 204, headers: cors });
    const path = new URL(request.url()).pathname;
    if (path.endsWith("/api/auth/v1/refresh"))
      return route.fulfill({ status: 401, headers: cors, json: {} });
    if (path.endsWith("/telegram-mini-app/session")) {
      sessionBodies.push(request.postDataJSON());
      return linked
        ? route.fulfill({
            headers: cors,
            json: {
              accessToken,
              accessTokenExpiresAt: new Date(Date.now() + 3600e3).toISOString(),
              user: { userId, email: "", tenantId, roles: ["User"], permissions: [] },
              startParameter: "market",
            },
          })
        : route.fulfill({
            status: 404,
            headers: cors,
            json: { type: "https://financialcopilot/errors/telegram-not-linked" },
          });
    }
    return route.fulfill({ status: 200, headers: cors, json: {} });
  });
  return { ctx, telegramRequests, sessionBodies };
}

// 1. Linked account: signs in and lands on the start parameter's page.
{
  const { ctx, telegramRequests, sessionBodies } = await context({ linked: true });
  const page = await ctx.newPage();
  await page.goto(`${app}/tg#tgWebAppData=${encodeURIComponent(initData)}&tgWebAppVersion=10.1`);
  await page.waitForURL(/\/m\/market/, { timeout: 30000 });
  await page.waitForFunction(
    () => window.__tg?.calls.some((call) => call[0] === "setHeaderColor"),
    null,
    { timeout: 30000 },
  );
  assert.equal(sessionBodies[0]?.initData, initData);
  assert.ok(telegramRequests.length >= 1, "the Telegram script loads inside Telegram");
  const state = await page.evaluate(() => ({
    calls: window.__tg?.calls.map((call) => call[0]) ?? [],
    light: document.documentElement.classList.contains("light"),
    miniApp: document.documentElement.classList.contains("tg-mini-app"),
  }));
  assert.ok(state.miniApp);
  assert.ok(state.light, "Telegram's light scheme applies when Sapio has no stored theme");
  for (const name of ["ready", "expand", "disableVerticalSwipes", "setHeaderColor"])
    assert.ok(state.calls.includes(name), name);
  assert.equal(await page.getByText("نصب ساپیو").count(), 0);
  await ctx.close();
}

// 2. Unlinked account: the Telegram sign-in screen with the password form.
{
  const { ctx } = await context({ linked: false });
  const page = await ctx.newPage();
  await page.goto(`${app}/tg#tgWebAppData=${encodeURIComponent(initData)}`);
  await page.getByRole("heading", { name: "ورود به ساپیو در تلگرام" }).waitFor({ timeout: 30000 });
  assert.ok(await page.getByText("این تلگرام هنوز به حساب ساپیو وصل نیست.").isVisible());
  assert.ok(await page.locator("#auth-password").isVisible());
  assert.equal(
    await page.locator('a[href^="https://tahlilapp.com"]').count(),
    0,
    "no purchase/sign-up link inside Telegram",
  );
  await page.screenshot({ path: process.env.SHOT_PATH ?? "/tmp/tg-sign-in.png", fullPage: true });
  await ctx.close();
}

// 3. Outside Telegram: telegram.org is never requested.
{
  const { ctx, telegramRequests } = await context({ linked: true });
  const page = await ctx.newPage();
  await page.goto(`${app}/guide`);
  await page.waitForLoadState("networkidle");
  assert.equal(telegramRequests.length, 0);
  await page.goto(`${app}/tg`);
  await page.getByRole("heading", { name: "این صفحه برای تلگرام است" }).waitFor({ timeout: 30000 });
  assert.equal(telegramRequests.length, 0);
  await ctx.close();
}

await browser.close();
console.log("telegram-mini-app browser check passed");
