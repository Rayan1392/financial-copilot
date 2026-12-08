import { QueryClient } from "@tanstack/react-query";
import { createRouter } from "@tanstack/react-router";
import { describe, expect, it, vi } from "vitest";
import { OPTIONS_GUIDE_FAQ } from "@/lib/options-guide/content";
import type { ProductGuide } from "@/lib/product-guide/guide";
import { readProductGuideWithin } from "@/lib/product-guide/read-within.server";
import { routeTree } from "@/routeTree.gen";
import {
  isProductionHost,
  llmsFullTxt,
  llmsTxt,
  NAMED_CRAWLERS,
  PRIVATE_PATH_PREFIXES,
  robotsTxt,
  sitemapXml,
} from "../crawler-files";
import { INDEX_ROBOTS, publicPageHead } from "../head";
import { PUBLIC_PAGES } from "../public-pages";
import { absoluteUrl } from "../site";

// Feature 193: crawler files and head tags of the public pages.

/** RFC 9309 matching as Google applies it: the longest matching rule wins, Allow wins a tie; `$` anchors the end. */
function allowed(robots: string, path: string): boolean {
  const group = robots.split("\n\n").find((block) => block.includes("User-agent: *")) ?? "";
  let best: { length: number; allow: boolean } = { length: -1, allow: true };
  for (const line of group.split("\n")) {
    const match = /^(Allow|Disallow): (.+)$/.exec(line);
    if (!match) continue;
    const rule = match[2];
    const anchored = rule.endsWith("$");
    const prefix = anchored ? rule.slice(0, -1) : rule;
    const hit = anchored ? path === prefix : path.startsWith(prefix);
    if (!hit) continue;
    const allow = match[1] === "Allow";
    if (prefix.length > best.length || (prefix.length === best.length && allow)) {
      best = { length: prefix.length, allow };
    }
  }
  return best.allow;
}

const routePaths = (): Set<string> => {
  const router = createRouter({ routeTree, context: { queryClient: new QueryClient() } });
  return new Set(Object.keys(router.routesByPath).map((path) => (path === "" ? "/" : path)));
};

describe("public pages", () => {
  it("every listed page is a real route", () => {
    const paths = routePaths();
    for (const page of PUBLIC_PAGES) expect(paths.has(page.path), page.path).toBe(true);
  });

  it("descriptions fit search results", () => {
    for (const page of PUBLIC_PAGES)
      expect(page.description.length, page.path).toBeLessThanOrEqual(160);
  });

  it("head: own title, index, canonical without query, JSON-LD", () => {
    const head = publicPageHead("/options-guide", { faq: OPTIONS_GUIDE_FAQ });
    expect(head.links).toEqual([{ rel: "canonical", href: "https://sapioai.ir/options-guide" }]);
    expect(head.meta).toContainEqual({ name: "robots", content: INDEX_ROBOTS });
    expect(head.meta[0]).toEqual({ title: "راهنما و آموزش اختیار معامله — ساپیو" });
    const ld = head.meta.flatMap((meta) =>
      "script:ld+json" in meta ? [meta["script:ld+json"] as Record<string, unknown>] : [],
    );
    expect(ld.map((item) => item["@type"])).toEqual(["Article", "BreadcrumbList", "FAQPage"]);
    const faq = ld[2].mainEntity as { name: string; acceptedAnswer: { text: string } }[];
    expect(faq.map((item) => [item.name, item.acceptedAnswer.text])).toEqual(
      OPTIONS_GUIDE_FAQ.map((item) => [item.question, item.answer]),
    );
    expect(() => JSON.parse(JSON.stringify(ld))).not.toThrow();
  });

  it("home carries Organization and WebSite", () => {
    const head = publicPageHead("/");
    const types = head.meta.flatMap((meta) =>
      "script:ld+json" in meta
        ? [(meta["script:ld+json"] as Record<string, unknown>)["@type"]]
        : [],
    );
    expect(types).toEqual(["Organization", "WebSite"]);
    expect(head.links[0].href).toBe("https://sapioai.ir/");
  });

  it("absolute URLs drop query string and hash", () => {
    expect(absoluteUrl("/guide?source=mobile#telegram")).toBe("https://sapioai.ir/guide");
  });
});

describe("robots.txt", () => {
  const robots = robotsTxt(true);

  it("allows every public page", () => {
    for (const page of PUBLIC_PAGES) expect(allowed(robots, page.path), page.path).toBe(true);
    expect(allowed(robots, "/options-guide?source=mobile")).toBe(true);
  });

  it("blocks the app's private pages", () => {
    for (const path of [
      "/chat",
      "/c/abc",
      "/m",
      "/m/watchlist",
      "/admin",
      "/admin/data",
      "/messages/1",
      "/_serverFn/x",
      "/api/ai/v1/guide",
    ]) {
      expect(allowed(robots, path), path).toBe(false);
    }
    expect(PRIVATE_PATH_PREFIXES.length).toBeGreaterThan(0);
  });

  it("names the AI crawlers with the same rules and points to the sitemap", () => {
    for (const bot of NAMED_CRAWLERS) expect(robots).toContain(`User-agent: ${bot}\n`);
    expect(robots).toContain("Sitemap: https://sapioai.ir/sitemap.xml");
  });

  it("closes every host but production", () => {
    expect(isProductionHost("sapioai.ir")).toBe(true);
    expect(isProductionHost("www.sapioai.ir:443")).toBe(true);
    expect(isProductionHost("dev.sapioai.ir")).toBe(false);
    expect(isProductionHost("localhost:8080")).toBe(false);
    expect(robotsTxt(false)).toContain("Disallow: /\n");
    expect(robotsTxt(false)).not.toContain("Allow:");
  });
});

describe("sitemap.xml and llms files", () => {
  it("sitemap lists exactly the public pages, no /releases", () => {
    const locs = [...sitemapXml().matchAll(/<loc>([^<]+)<\/loc>/g)].map((match) => match[1]);
    expect(locs).toEqual(PUBLIC_PAGES.map((page) => absoluteUrl(page.path)));
    expect(sitemapXml()).not.toContain("/releases");
  });

  it("llms.txt links every public page", () => {
    const text = llmsTxt();
    for (const page of PUBLIC_PAGES) expect(text).toContain(`](${absoluteUrl(page.path)})`);
    expect(text.startsWith("# ساپیو")).toBe(true);
  });

  const guide: ProductGuide = {
    version: "t",
    title: "راهنمای ساپیو",
    intro: "مقدمه",
    sections: [
      {
        id: "s",
        title: "بخش نمونه",
        summary: "خلاصه",
        places: [{ label: "چت", path: "/chat" }],
        steps: ["گام"],
        examples: ["پرسش"],
        notSupported: [],
        audience: "public",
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
    notSupported: [],
  };

  it("llms-full.txt holds every guide", () => {
    const text = llmsFullTxt(guide);
    for (const heading of [
      "بخش نمونه",
      "اختیار معامله چیست؟",
      "درآمد ثابت",
      "پوشش ریسک چیست",
      "تولید و فروش",
      "SapioAI_Support",
    ]) {
      expect(text, heading).toContain(heading);
    }
    for (const page of PUBLIC_PAGES.filter((entry) => entry.kind !== "home")) {
      expect(text).toContain(absoluteUrl(page.path));
    }
  });

  it("llms-full.txt without the guide API links to the page instead", () => {
    expect(llmsFullTxt(null)).toContain("متن این راهنما الان در دسترس نبود");
  });
});

describe("server read of the product guide", () => {
  it("returns the guide", async () => {
    await expect(
      readProductGuideWithin(1_000, async () => ({ title: "x" }) as ProductGuide),
    ).resolves.toEqual({ title: "x" });
  });

  it("returns null on failure without retrying", async () => {
    const read = vi.fn(async () => {
      throw new Error("down");
    });
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    await expect(readProductGuideWithin(1_000, read)).resolves.toBeNull();
    expect(read).toHaveBeenCalledTimes(1);
    warn.mockRestore();
  });

  it("gives up at the limit and aborts the read", async () => {
    vi.useFakeTimers();
    let signal: AbortSignal | undefined;
    const pending = readProductGuideWithin(3_000, (s) => {
      signal = s;
      return new Promise<ProductGuide>(() => {});
    });
    await vi.advanceTimersByTimeAsync(3_000);
    await expect(pending).resolves.toBeNull();
    expect(signal?.aborted).toBe(true);
    vi.useRealTimers();
  });
});
