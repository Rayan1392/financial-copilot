/*
 * Feature 193: the text files crawlers read — robots.txt, sitemap.xml, llms.txt (llmstxt.org) and llms-full.txt.
 * Pure functions over the public-page list and the guides' content modules; the server routes only add HTTP.
 */
import {
  FUNDS_GUIDE_BASICS,
  FUNDS_GUIDE_CATEGORIES,
  FUNDS_GUIDE_IN_SAPIO,
  FUNDS_GUIDE_INTRO,
  FUNDS_GUIDE_NOT_ADVICE,
  type FundsGuideBlock,
} from "@/lib/funds-guide/content";
import {
  HEDGE_GUIDE_ANSWER_INTRO,
  HEDGE_GUIDE_ANSWER_TITLE,
  HEDGE_GUIDE_ASK,
  HEDGE_GUIDE_FAQ,
  HEDGE_GUIDE_FAQ_TITLE,
  HEDGE_GUIDE_INTRO,
  HEDGE_GUIDE_NOT_ADVICE,
  HEDGE_GUIDE_PARTS,
  HEDGE_GUIDE_WHAT,
} from "@/lib/hedge-guide/content";
import {
  TECHNICAL_GUIDE_INTRO,
  TECHNICAL_GUIDE_NOT_ADVICE,
  TECHNICAL_GUIDE_SECTIONS,
} from "@/lib/technical-guide/content";
import { marketGuideGroups } from "@/lib/market-guide/catalog";
import {
  OPTIONS_GUIDE_FAQ,
  OPTIONS_GUIDE_GLOSSARY,
  OPTIONS_GUIDE_LEVELS,
  OPTIONS_GUIDE_SECTIONS,
  OPTIONS_GUIDE_TEXT,
} from "@/lib/options-guide/content";
import type { ProductGuide } from "@/lib/product-guide/guide";
import { INSTAGRAM_SUPPORT, TELEGRAM_SUPPORT } from "@/lib/support/channels";
import { PUBLIC_PAGES, publicPage, type PublicPagePath } from "./public-pages";
import { BUILD_DATE, PRODUCTION_HOST, SITE_NAME, absoluteUrl } from "./site";

/**
 * App paths that hold signed-in or one-off screens; crawlers are asked to stay out. Rules are prefixes, so a short
 * one would also hide a public page (`/m` matches `/market-guide`): the phone app is `/m$` + `/m/`, and a test checks
 * no rule matches a public page.
 */
export const PRIVATE_PATH_PREFIXES: readonly string[] = [
  "/chat",
  "/c/",
  "/m$",
  "/m/",
  "/admin",
  "/messages",
  "/alerts",
  "/profile",
  "/top-up",
  "/telegram-link",
  "/messengers",
  "/telegram/",
  "/followed-symbols",
  "/disclosures",
  "/option-practice",
  "/getCompanyId",
  "/launch",
  "/tg",
  "/bale",
  "/auth",
  "/forgot-password",
  "/reset-password",
  "/verify-email",
  "/verify-enrollment",
  "/confirm-email-change",
  "/_serverFn",
  "/api/",
];

/**
 * Crawlers named on their own (OQ-441: training crawlers allowed as well). A named group replaces `*` for that bot,
 * so each one carries the same rules.
 */
export const NAMED_CRAWLERS: readonly string[] = [
  "Googlebot",
  "Bingbot",
  "GPTBot",
  "OAI-SearchBot",
  "ChatGPT-User",
  "ClaudeBot",
  "Claude-SearchBot",
  "Claude-User",
  "Google-Extended",
  "PerplexityBot",
  "Perplexity-User",
  "CCBot",
  "Applebot",
  "Applebot-Extended",
];

/** True when the request is for the production site; any other host (develop, local) closes the door. */
export function isProductionHost(host: string | null | undefined): boolean {
  const name = (host ?? "")
    .trim()
    .toLowerCase()
    .replace(/:\d+$/, "")
    .replace(/^www\./, "");
  return name === PRODUCTION_HOST;
}

export function robotsTxt(production: boolean): string {
  if (!production)
    return ["# Not the production site.", "User-agent: *", "Disallow: /", ""].join("\n");
  const rules = [
    "Allow: /",
    ...PUBLIC_PAGES.filter((page) => page.path !== "/").map((page) => `Allow: ${page.path}`),
    ...PRIVATE_PATH_PREFIXES.map((prefix) => `Disallow: ${prefix}`),
  ];
  const groups = [
    ["User-agent: *", ...rules],
    [...NAMED_CRAWLERS.map((bot) => `User-agent: ${bot}`), ...rules],
  ];
  return [
    `# ${SITE_NAME} — ${absoluteUrl("/")}`,
    "# Public guides are open to search engines and AI assistants; signed-in pages are not.",
    "",
    ...groups.flatMap((group) => [...group, ""]),
    `Sitemap: ${absoluteUrl("/sitemap.xml")}`,
    "",
  ].join("\n");
}

const xmlEscape = (value: string) =>
  value
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&apos;");

export function sitemapXml(): string {
  const urls = PUBLIC_PAGES.map((page) =>
    [
      "  <url>",
      `    <loc>${xmlEscape(absoluteUrl(page.path))}</loc>`,
      `    <lastmod>${BUILD_DATE}</lastmod>`,
      `    <changefreq>${page.changeFrequency}</changefreq>`,
      "  </url>",
    ].join("\n"),
  );
  return [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
    ...urls,
    "</urlset>",
    "",
  ].join("\n");
}

const SITE_SUMMARY =
  "ساپیو (Sapio) دستیار هوش مصنوعی بازار سرمایهٔ ایران است. کاربر به فارسی می‌پرسد و ساپیو با دادهٔ بازار و گزارش‌های کدال پاسخ می‌دهد: صورت‌های مالی و گزارش‌های ماهانهٔ تولید و فروش شرکت‌ها، ارزش‌گذاری و مقایسه با صنعت، پرتفوی صندوق‌ها، سهامداران عمده، اختیار معامله و پوشش ریسک. ساپیو توصیهٔ خرید یا فروش نمی‌دهد.";

const link = (path: PublicPagePath) => {
  const page = publicPage(path);
  return `- [${page.title}](${absoluteUrl(path)}): ${page.description}`;
};

export function llmsTxt(): string {
  const guides = PUBLIC_PAGES.filter((page) => page.kind === "guide").map((page) =>
    link(page.path),
  );
  return [
    `# ${SITE_NAME} (Sapio)`,
    "",
    `> ${SITE_SUMMARY}`,
    "",
    "همهٔ صفحه‌های زیر بدون ورود باز می‌شوند و به فارسی‌اند. متن کامل همهٔ راهنماها در یک فایل:",
    `${absoluteUrl("/llms-full.txt")}`,
    "",
    "## راهنماها",
    "",
    ...guides,
    "",
    "## ساپیو",
    "",
    link("/"),
    link("/support"),
    "",
  ].join("\n");
}

// ── llms-full.txt ────────────────────────────────────────────────────────────────────────────────────────────────

const bullets = (items: readonly string[]) => items.map((item) => `- ${item}`);

/** How a guide's text names pages and outside channels: full links for crawlers, bare paths for the help assistant. */
export interface GuideTextStyle {
  address: (path: PublicPagePath) => string;
  outsideLinks: boolean;
}

const CRAWLER_STYLE: GuideTextStyle = { address: absoluteUrl, outsideLinks: true };

function pageHeader(path: PublicPagePath, style: GuideTextStyle = CRAWLER_STYLE): string[] {
  const page = publicPage(path);
  return [`# ${page.title}`, "", `نشانی: ${style.address(path)}`, "", page.description, ""];
}

function productGuideText(guide: ProductGuide | null): string[] {
  const lines = pageHeader("/guide");
  if (!guide) {
    lines.push(`متن این راهنما الان در دسترس نبود؛ آن را در ${absoluteUrl("/guide")} بخوانید.`, "");
    return lines;
  }
  lines.push(guide.intro, "");
  for (const section of guide.sections) {
    lines.push(`## ${section.title}`, "", section.summary, "");
    if (section.places.length > 0)
      lines.push(`کجا: ${section.places.map((place) => place.label).join("، ")}`, "");
    if (section.steps.length > 0)
      lines.push(...section.steps.map((step, i) => `${i + 1}. ${step}`), "");
    if (section.examples.length > 0) lines.push("نمونهٔ پرسش:", ...bullets(section.examples), "");
    if (section.notSupported.length > 0)
      lines.push("هنوز پشتیبانی نمی‌شود:", ...bullets(section.notSupported), "");
  }
  if (guide.notSupported.length > 0)
    lines.push("## هنوز پشتیبانی نمی‌شود", "", ...bullets(guide.notSupported), "");
  return lines;
}

function optionsGuideText(style: GuideTextStyle): string[] {
  const lines = pageHeader("/options-guide", style);
  lines.push(OPTIONS_GUIDE_TEXT.intro, "");
  for (const level of OPTIONS_GUIDE_LEVELS) {
    lines.push(`## سطح ${level.title}`, "", level.summary, "");
    for (const section of OPTIONS_GUIDE_SECTIONS.filter((entry) => entry.level === level.id)) {
      lines.push(
        `### ${section.title}${section.english ? ` (${section.english})` : ""}`,
        "",
        ...section.paragraphs,
        "",
      );
      for (const term of section.terms ?? [])
        lines.push(`- ${term.name} (${term.english}): ${term.text}`);
      if (section.terms?.length) lines.push("");
      lines.push(`${OPTIONS_GUIDE_TEXT.example}:`, ...section.example, "");
      lines.push(
        `${OPTIONS_GUIDE_TEXT.inSapio}: ${section.inSapio}`,
        `${OPTIONS_GUIDE_TEXT.sampleQuestion}: «${section.question}»`,
        "",
      );
    }
  }
  lines.push(`## ${OPTIONS_GUIDE_TEXT.glossary}`, "");
  lines.push(
    ...OPTIONS_GUIDE_GLOSSARY.map(
      (entry) => `- ${entry.term} (${entry.english}): ${entry.definition}`,
    ),
    "",
  );
  lines.push(`## ${OPTIONS_GUIDE_TEXT.faq}`, "");
  for (const item of OPTIONS_GUIDE_FAQ) lines.push(`### ${item.question}`, "", item.answer, "");
  lines.push(OPTIONS_GUIDE_TEXT.closing, "");
  return lines;
}

function fundsBlock(block: FundsGuideBlock): string[] {
  return [
    `## ${block.title}`,
    "",
    ...block.paragraphs,
    ...(block.points?.length ? ["", ...bullets(block.points)] : []),
    ...(block.ask ? ["", `پرسش نمونه در ساپیو: «${block.ask}»`] : []),
    "",
  ];
}

function technicalGuideText(style: GuideTextStyle): string[] {
  return [
    ...pageHeader("/technical-guide", style),
    ...TECHNICAL_GUIDE_INTRO,
    "",
    ...TECHNICAL_GUIDE_SECTIONS.flatMap(fundsBlock),
    TECHNICAL_GUIDE_NOT_ADVICE,
    "",
  ];
}

function fundsGuideText(style: GuideTextStyle): string[] {
  return [
    ...pageHeader("/funds-guide", style),
    ...FUNDS_GUIDE_INTRO,
    "",
    ...FUNDS_GUIDE_BASICS.flatMap(fundsBlock),
    ...FUNDS_GUIDE_CATEGORIES.flatMap(fundsBlock),
    ...fundsBlock(FUNDS_GUIDE_IN_SAPIO),
    FUNDS_GUIDE_NOT_ADVICE,
    "",
  ];
}

function hedgeGuideText(style: GuideTextStyle): string[] {
  return [
    ...pageHeader("/hedge-guide", style),
    HEDGE_GUIDE_INTRO,
    "",
    `## ${HEDGE_GUIDE_WHAT.title}`,
    "",
    ...HEDGE_GUIDE_WHAT.paragraphs,
    "",
    `## ${HEDGE_GUIDE_ASK.title}`,
    "",
    `### ${HEDGE_GUIDE_ASK.formTitle}`,
    "",
    ...HEDGE_GUIDE_ASK.formSteps.map((step, i) => `${i + 1}. ${step}`),
    "",
    `### ${HEDGE_GUIDE_ASK.chatTitle}`,
    "",
    HEDGE_GUIDE_ASK.chatText,
    ...bullets(HEDGE_GUIDE_ASK.chatExamples),
    "",
    HEDGE_GUIDE_ASK.extrasText,
    "",
    `### ${HEDGE_GUIDE_ASK.costTitle}`,
    "",
    HEDGE_GUIDE_ASK.cost,
    "",
    `## ${HEDGE_GUIDE_ANSWER_TITLE}`,
    "",
    HEDGE_GUIDE_ANSWER_INTRO,
    "",
    ...HEDGE_GUIDE_PARTS.map((part) => `- ${part.label}: ${part.text}`),
    "",
    `## ${HEDGE_GUIDE_FAQ_TITLE}`,
    "",
    ...HEDGE_GUIDE_FAQ.flatMap((item) => [`### ${item.question}`, "", item.answer, ""]),
    HEDGE_GUIDE_NOT_ADVICE,
    "",
  ];
}

function marketGuideText(style: GuideTextStyle): string[] {
  const lines = pageHeader("/market-guide", style);
  for (const group of marketGuideGroups) {
    lines.push(`## ${group.title}`, "");
    for (const example of group.examples) {
      lines.push(`- ${example.title}: ${example.description} پرسش نمونه: «${example.prompt}»`);
    }
    lines.push("");
  }
  return lines;
}

function supportText(style: GuideTextStyle): string[] {
  const telegram = style.outsideLinks ? ` (${TELEGRAM_SUPPORT.url})` : "";
  const instagram = style.outsideLinks ? ` (${INSTAGRAM_SUPPORT.pageUrl})` : "";
  return [
    ...pageHeader("/support", style),
    "- پیام در ساپیو: پس از ورود، در «پیام‌ها».",
    `- تلگرام: @${TELEGRAM_SUPPORT.handle}${telegram}`,
    `- اینستاگرام: @${INSTAGRAM_SUPPORT.handle}${instagram}`,
    "",
  ];
}

/**
 * The guides whose text lives in the frontend (all public guides but /guide, which the API owns), separated by
 * `---`. llms-full.txt and the help assistant's generated corpus (Feature 194) both read this one rendering.
 */
export function frontendGuidesText(style: GuideTextStyle = CRAWLER_STYLE): string[] {
  return [
    ...optionsGuideText(style),
    "---",
    "",
    ...fundsGuideText(style),
    "---",
    "",
    ...hedgeGuideText(style),
    "---",
    "",
    ...technicalGuideText(style),
    "---",
    "",
    ...marketGuideText(style),
    "---",
    "",
    ...supportText(style),
  ];
}

/** All public guides as one plain-text document; `guide` is the product guide from the API, or null if unavailable. */
export function llmsFullTxt(guide: ProductGuide | null): string {
  return [
    `# ${SITE_NAME} (Sapio) — متن کامل راهنماها`,
    "",
    `> ${SITE_SUMMARY}`,
    "",
    `به‌روزرسانی: ${BUILD_DATE}`,
    "",
    "---",
    "",
    ...productGuideText(guide),
    "---",
    "",
    ...frontendGuidesText(),
  ].join("\n");
}
