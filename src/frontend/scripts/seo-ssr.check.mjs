// Feature 193: what a crawler without JavaScript gets. Starts a fixture guide API and the Vite SSR dev server, then
// reads every public page and crawler file over plain HTTP and checks text, head tags and JSON-LD.
// Run: node scripts/seo-ssr.check.mjs            (guide API answers)
//      node scripts/seo-ssr.check.mjs --slow     (guide API slower than the 3 s limit: page must still answer)
import assert from "node:assert/strict";
import { once } from "node:events";
import { createServer } from "node:http";

const slow = process.argv.includes("--slow");

const GUIDE = {
  version: "fixture",
  title: "راهنمای ساپیو",
  intro: "متن آزمایشی مقدمهٔ راهنما.",
  sections: [
    {
      id: "telegram",
      title: "بخش آزمایشی تلگرام",
      summary: "خلاصهٔ آزمایشی بخش تلگرام.",
      places: [{ label: "تلگرام", path: "/telegram-link" }],
      steps: ["گام آزمایشی اول."],
      examples: ["پرسش آزمایشی"],
      notSupported: [],
      audience: "public",
      catalogTopicId: null,
    },
    {
      id: "options",
      title: "بخش آزمایشی اختیار معامله",
      summary: "خلاصهٔ آزمایشی اختیار.",
      places: [],
      steps: [],
      examples: [],
      notSupported: [],
      audience: "signed-in",
      catalogTopicId: null,
    },
  ],
  catalog: {
    questionCount: 0,
    topicCount: 0,
    newQuestionCount: 0,
    slotToken: "{slot}",
    topics: [],
  },
  notSupported: ["مورد آزمایشی پشتیبانی‌نشده"],
};

const api = createServer((request, response) => {
  if (new URL(request.url, "http://x").pathname !== "/api/ai/v1/guide") {
    response.writeHead(404).end();
    return;
  }
  const send = () => {
    if (response.destroyed) return;
    response.writeHead(200, { "Content-Type": "application/json" }).end(JSON.stringify(GUIDE));
  };
  if (slow) setTimeout(send, 5_000);
  else send();
});
api.listen(0, "127.0.0.1");
await once(api, "listening");
process.env.VITE_FINANCIAL_COPILOT_API_BASE_URL = `http://127.0.0.1:${api.address().port}`;
process.env.FINANCIAL_COPILOT_API_BASE_URL = process.env.VITE_FINANCIAL_COPILOT_API_BASE_URL;

const { createServer: createVite } = await import("vite");
const vite = await createVite({ server: { host: "127.0.0.1", port: 0 }, logLevel: "error" });
await vite.listen();
const base = `http://127.0.0.1:${vite.httpServer.address().port}`;

const visibleText = (html) =>
  html
    .replace(/<script[\s\S]*?<\/script>|<style[\s\S]*?<\/style>/g, " ")
    .replace(/<[^>]+>/g, " ")
    .replace(/&[a-z#0-9]+;/g, " ")
    .replace(/\s+/g, " ");

const get = async (path, headers = {}) => {
  const response = await fetch(base + path, { headers: { Accept: "text/html", ...headers } });
  return {
    status: response.status,
    type: response.headers.get("content-type") ?? "",
    body: await response.text(),
  };
};

const pages = {
  "/": "گزارش",
  "/guide": slow ? "در حال دریافت راهنما" : "بخش آزمایشی تلگرام",
  "/options-guide": "اختیار معامله چیست",
  "/funds-guide": "درآمد ثابت",
  "/hedge-guide": "پوشش ریسک چیست",
  "/technical-guide": "میانگین‌های متحرک",
  "/market-guide": "تولید و فروش",
  "/support": "تلگرام",
};
const failures = [];
const check = (label, fn) => {
  try {
    fn();
    console.log(`ok   ${label}`);
  } catch (error) {
    failures.push(label);
    console.log(`FAIL ${label}: ${error.message}`);
  }
};

try {
  for (const [path, text] of Object.entries(pages)) {
    const started = Date.now();
    const page = await get(`${path}${path === "/" ? "" : "?source=mobile"}`);
    const elapsed = Date.now() - started;
    const canonical = page.body.match(/<link rel="canonical" href="([^"]+)"/)?.[1];
    const robots = page.body.match(/<meta name="robots" content="([^"]+)"/)?.[1];
    const ldJson = [
      ...page.body.matchAll(/<script type="application\/ld\+json">([\s\S]*?)<\/script>/g),
    ].map((m) =>
      JSON.parse(
        m[1]
          .replace(/&quot;/g, '"')
          .replace(/&lt;/g, "<")
          .replace(/&gt;/g, ">")
          .replace(/&amp;/g, "&"),
      ),
    );
    check(`${path} 200 + main text without JS (${elapsed} ms)`, () => {
      assert.equal(page.status, 200);
      assert.ok(visibleText(page.body).includes(text), `missing «${text}»`);
    });
    check(`${path} canonical without query`, () =>
      assert.equal(canonical, `https://sapioai.ir${path === "/" ? "/" : path}`),
    );
    check(`${path} robots index`, () => assert.match(robots ?? "", /^index/));
    check(`${path} JSON-LD`, () => {
      const types = ldJson.map((item) => item["@type"]);
      assert.ok(types.includes(path === "/" ? "WebSite" : "Article"), types.join());
      if (path === "/options-guide" || path === "/hedge-guide")
        assert.ok(types.includes("FAQPage"));
    });
    if (path === "/guide" && slow)
      check("/guide answers within 4.5 s when the API is slow", () => assert.ok(elapsed < 4_500));
  }

  const chat = await get("/chat");
  check("/chat carries noindex", () =>
    assert.match(chat.body, /<meta name="robots" content="noindex, nofollow"/),
  );

  const robots = await get("/robots.txt", { "X-Forwarded-Host": "sapioai.ir" });
  check("/robots.txt production host", () => {
    assert.equal(robots.status, 200);
    assert.match(robots.type, /^text\/plain/);
    assert.match(robots.body, /^Allow: \/$/m);
    assert.match(robots.body, /^Disallow: \/chat$/m);
    assert.match(robots.body, /^User-agent: ClaudeBot$/m);
    assert.match(robots.body, /^Sitemap: https:\/\/sapioai\.ir\/sitemap\.xml$/m);
  });
  const robotsDev = await get("/robots.txt");
  check("/robots.txt other host closes", () => assert.match(robotsDev.body, /^Disallow: \/$/m));

  const sitemap = await get("/sitemap.xml");
  check("/sitemap.xml", () => {
    assert.equal(sitemap.status, 200);
    assert.match(sitemap.type, /^application\/xml/);
    assert.equal((sitemap.body.match(/<loc>/g) ?? []).length, Object.keys(pages).length);
  });
  const llms = await get("/llms.txt");
  check("/llms.txt", () => {
    assert.equal(llms.status, 200);
    assert.match(llms.body, /^# ساپیو/);
    assert.match(llms.body, /https:\/\/sapioai\.ir\/options-guide/);
  });
  const full = await get("/llms-full.txt");
  check("/llms-full.txt", () => {
    assert.equal(full.status, 200);
    assert.ok(full.body.includes(slow ? "الان در دسترس نبود" : "بخش آزمایشی تلگرام"));
    assert.ok(full.body.includes("اختیار معامله چیست"));
  });
} finally {
  await vite.close();
  api.closeAllConnections?.();
  api.close();
}

if (failures.length > 0) {
  console.log(`\n${failures.length} check(s) failed.`);
  process.exit(1);
}
console.log("\nAll SSR checks passed.");
process.exit(0);
