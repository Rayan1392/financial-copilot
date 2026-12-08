// Feature 194 change admin-review: screenshots of the help-assistant admin page with fixture data.
// Run the dev server (`npx vite dev --port 5186`), then: OUT_DIR=<folder> node scripts/help-assistant-review.browser.mjs
import { existsSync, mkdirSync } from "node:fs";
import { chromium } from "playwright-core";

const app = process.env.APP_URL ?? "http://127.0.0.1:5186";
const out = process.env.OUT_DIR ?? "help-assistant-review-screens";
mkdirSync(out, { recursive: true });
const executablePath = [
  process.env.CHROME_PATH,
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
  "/opt/pw-browsers/chromium",
].find((path) => path && existsSync(path));
if (!executablePath) throw new Error("A local browser is required.");

const tenantId = "a1d71fee-8d59-46ba-8e4f-8e5868e46b2f";
const now = Date.now();
const ago = (minutes) => new Date(now - minutes * 60_000).toISOString();
const user = (name, id) => ({
  userId: id,
  displayName: name,
  email: null,
  maskedMobile: "•••4521",
  hasUserAccount: true,
  actorKind: "User",
  apiClientName: null,
});
const questions = [
  ["برای آپشن کدوم قسمت ساپیو برم؟", "answered", true, 2100, "سارا محمدی"],
  ["چطور هشدار تلگرام برای گزارش ماهانه بگذارم؟", "answered", null, 2800, "علی رضایی"],
  ["قیمت فولاد الان چنده؟", "askMainChat", null, 1600, "مریم کاظمی"],
  ["چطور اشتراکم رو به کسی دیگه منتقل کنم؟", "notInGuide", false, 2400, "رضا احمدی"],
  ["پوشش ریسک با اختیار فروش یعنی چی؟", "answered", true, 3000, "سارا محمدی"],
  ["سلام خوبی؟", "offTopic", null, 1200, "نیما کریمی"],
  ["فهرست صندوق‌های طلا کجاست؟", "failure", null, 20000, "لیلا نوری"],
  ["چند تا سؤال رایگان در روز دارم؟", "answered", null, 1900, "حسین مرادی"],
  ["چطور رادار نمادها رو فعال کنم؟", "answered", true, 2200, "زهرا صادقی"],
  ["پرداخت کردم ولی اعتبارم اضافه نشد", "notInGuide", false, 2600, "رضا احمدی"],
].map(([question, result, helpful, latency, name], index) => ({
  id: `00000000-0000-4000-8000-${String(index).padStart(12, "0")}`,
  createdAtUtc: ago(index * 23 + 5),
  user: user(name, `10000000-0000-4000-8000-${String(index).padStart(12, "0")}`),
  question,
  result,
  helpful,
  channel: index === 2 ? "mobile" : "web",
  latencyMilliseconds: latency,
}));
const days = Array.from({ length: 7 }, (_, index) => {
  const day = new Date(now - (6 - index) * 86_400_000 + 3.5 * 3_600_000).toISOString().slice(0, 10);
  const total = [120, 140, 98, 160, 175, 173, 182][index];
  return [
    { day, result: "answered", count: Math.round(total * 0.8) },
    { day, result: "notInGuide", count: Math.round(total * 0.08) },
    { day, result: "askMainChat", count: Math.round(total * 0.06) },
    { day, result: "offTopic", count: Math.round(total * 0.02) },
    { day, result: "failure", count: Math.round(total * 0.02) },
    { day, result: "limit", count: Math.round(total * 0.02) },
  ];
}).flat();
const fixtures = {
  status: {
    enabled: true,
    provider: "OpenAI",
    baseHost: "api.openai.com",
    model: "gpt-6-luna",
    fallbackProvider: null,
    fallbackModel: null,
    productGuideUsesHelpEngine: true,
    breaker: "closed",
    dailyLimitPerUser: 30,
    globalDailyLimit: 3000,
    retentionDays: 90,
    corpusHash: "a91f03c2",
    corpusCharacters: 55210,
    questionsToday: 190,
    modelCallsToday: 182,
    usersAtDailyLimitToday: 2,
  },
  summary: {
    questions: 1048,
    previousPeriodQuestions: 936,
    users: 312,
    answered: 849,
    up: 145,
    down: 21,
    medianLatencyMilliseconds: 2300,
    p95LatencyMilliseconds: 5100,
    inputTokens: 19_050_000,
    cachedInputTokens: 17_900_000,
    outputTokens: 98_000,
    fallbacks: 0,
    retried: 112,
    daily: days,
    results: [
      { key: "answered", label: null, count: 849 },
      { key: "notInGuide", label: null, count: 84 },
      { key: "askMainChat", label: null, count: 63 },
      { key: "offTopic", label: null, count: 20 },
      { key: "limit", label: null, count: 17 },
      { key: "failure", label: null, count: 15 },
    ],
    pages: [
      { key: "/options-guide", label: "راهنمای اختیار معامله", count: 218 },
      { key: "/guide", label: "راهنمای ساپیو", count: 174 },
      { key: "/hedge-guide", label: "راهنمای پوشش ریسک", count: 91 },
      { key: "/alerts", label: "هشدارها", count: 66 },
      { key: "/funds-guide", label: "راهنمای صندوق‌ها", count: 40 },
    ],
    models: [{ key: "OpenAI · gpt-6-luna", label: null, count: 1016 }],
  },
  gaps: {
    groups: [
      ["پرداخت کردم ولی اعتبارم اضافه نشد", 14, 11, "notInGuide", 30],
      ["چطور اشتراکم رو به کسی دیگه منتقل کنم؟", 9, 6, "both", 95],
      ["اپ اندروید دارید؟", 7, 7, "notInGuide", 1500],
      ["ارزش ذاتی رو چطور حساب می‌کنید؟", 5, 5, "disliked", 3000],
      ["فاکتور رسمی می‌دید؟", 4, 3, "notInGuide", 4400],
    ].map(([question, count, users, reason, minutes], index) => ({
      question,
      count,
      users,
      reason,
      lastAtUtc: ago(minutes),
      sampleId: questions[index].id,
    })),
    recentGroups: 14,
    truncated: false,
  },
};
const detail = {
  ...questions[3],
  channel: "web",
  answer:
    "این موضوع در راهنمای ساپیو نیامده است. برای پرسش‌های حساب و اشتراک از صفحهٔ پشتیبانی پیام بفرستید.",
  outcome: "answered",
  disposition: "NotInGuide",
  failureReason: null,
  provider: "OpenAI",
  model: "gpt-6-luna",
  usedFallback: false,
  attempts: 2,
  inputTokens: 18412,
  cachedInputTokens: 18000,
  outputTokens: 94,
  historyCount: 2,
  corpusHash: "a91f03c2",
  pages: [{ path: "/support", label: "پشتیبانی" }],
  otherQuestions: [
    { id: questions[9].id, createdAtUtc: ago(300), question: questions[9].question, result: "notInGuide" },
    { id: questions[1].id, createdAtUtc: ago(900), question: "اشتراک ماهانه چند اعتبار داره؟", result: "answered" },
  ],
};

const browser = await chromium.launch({ executablePath, headless: true });

async function page({ mobile = false } = {}) {
  const context = await browser.newContext({
    viewport: mobile ? { width: 390, height: 844 } : { width: 1440, height: 900 },
    deviceScaleFactor: 2,
    isMobile: mobile,
    hasTouch: mobile,
    locale: "fa-IR",
    serviceWorkers: "block",
  });
  const payload = Buffer.from(
    JSON.stringify({
      sub: "28db7e02-1da0-46c3-b04c-4962fb4f8901",
      email: "admin@example.test",
      exp: Math.floor(Date.now() / 1000) + 3600,
      "financial_copilot:tenant_id": tenantId,
      "financial_copilot:permission": ["admin.users.read"],
    }),
  ).toString("base64url");
  await context.addInitScript((value) => {
    sessionStorage.setItem("financial_copilot_access_token", value);
  }, `e30.${payload}.signature`);
  await context.route("**/api/**", async (route) => {
    const path = new URL(route.request().url()).pathname;
    const cors = { "access-control-allow-origin": new URL(app).origin, "access-control-allow-credentials": "true" };
    const send = (json) => route.fulfill({ json, headers: cors });
    if (route.request().method() === "OPTIONS") return route.fulfill({ status: 204, headers: cors });
    if (path.endsWith("/help-assistant/status")) return send(fixtures.status);
    if (path.endsWith("/help-assistant/summary")) return send(fixtures.summary);
    if (path.endsWith("/help-assistant/gaps")) return send(fixtures.gaps);
    if (path.endsWith("/help-assistant/interactions"))
      return send({
        items: questions,
        page: 1,
        pageSize: 20,
        totalCount: 1048,
        totalPages: 53,
        chips: { down: 21, notInGuide: 84, failures: 32, slow: 6 },
      });
    if (path.includes("/help-assistant/interactions/")) return send(detail);
    return route.fulfill({ status: 404, json: {}, headers: cors });
  });
  return context.newPage();
}

const desktop = await page();
for (const tab of ["overview", "questions", "gaps", "settings"]) {
  await desktop.goto(`${app}/admin?section=help-assistant&tab=${tab}`, { waitUntil: "networkidle", timeout: 90_000 });
  await desktop.getByRole("tablist", { name: "بخش‌های دستیار راهنما" }).waitFor();
  await desktop.waitForTimeout(800);
  await desktop.screenshot({ path: `${out}/desktop-${tab}.png` });
}
await desktop.goto(`${app}/admin?section=help-assistant&tab=questions`, { waitUntil: "networkidle" });
await desktop.getByRole("button", { name: questions[3].question }).first().click();
await desktop.getByRole("dialog", { name: "جزئیات پرسش" }).getByText("پرسش‌های دیگر همین کاربر (۷ روز)").waitFor();
await desktop.waitForTimeout(600);
await desktop.screenshot({ path: `${out}/desktop-questions-drawer.png` });

const phone = await page({ mobile: true });
await phone.goto(`${app}/admin?section=help-assistant&tab=questions`, { waitUntil: "networkidle", timeout: 90_000 });
await phone.getByRole("tablist", { name: "بخش‌های دستیار راهنما" }).scrollIntoViewIfNeeded();
await phone.waitForTimeout(800);
await phone.screenshot({ path: `${out}/phone-questions.png`, fullPage: false });
await phone.getByRole("button", { name: new RegExp(questions[3].question.slice(0, 10)) }).first().click();
await phone.getByRole("dialog", { name: "جزئیات پرسش" }).getByText("پاسخ:").waitFor();
await phone.waitForTimeout(600);
await phone.screenshot({ path: `${out}/phone-questions-drawer.png` });

await browser.close();
console.log(`Screens written to ${out}`);
