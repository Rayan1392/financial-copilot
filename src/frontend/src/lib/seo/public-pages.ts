/*
 * Feature 193: the one list of pages that search engines and AI assistants may read. The head tags, robots.txt,
 * sitemap.xml, llms.txt and llms-full.txt all derive from it. Adding a public page = one entry here + its route's
 * `head: () => publicPageHead("/path")`.
 */
import { FUNDS_GUIDE_TITLE } from "@/lib/funds-guide/content";
import { HEDGE_GUIDE_TITLE } from "@/lib/hedge-guide/content";
import { MARKET_GUIDE_TITLE } from "@/lib/market-guide/catalog";
import { OPTIONS_GUIDE_TITLE } from "@/lib/options-guide/navigation";
import { PRODUCT_GUIDE_TITLE } from "@/lib/product-guide/guide";
import { SUPPORT_TITLE } from "@/lib/support/channels";
import { TECHNICAL_GUIDE_TITLE } from "@/lib/technical-guide/content";

export type PublicPageKind = "home" | "guide" | "support";

export interface PublicPage {
  path: PublicPagePath;
  /** The page's own title, without « — ساپیو». */
  title: string;
  /** One Persian sentence for search results and link previews (≤ 160 characters). */
  description: string;
  kind: PublicPageKind;
  changeFrequency: "daily" | "weekly" | "monthly";
}

export const PUBLIC_PAGE_PATHS = [
  "/",
  "/guide",
  "/options-guide",
  "/funds-guide",
  "/hedge-guide",
  "/technical-guide",
  "/market-guide",
  "/support",
] as const;

export type PublicPagePath = (typeof PUBLIC_PAGE_PATHS)[number];

export const HOME_TITLE = "ساپیو - دستیار هوشمند بازار";

export const PUBLIC_PAGES: readonly PublicPage[] = [
  {
    path: "/",
    title: HOME_TITLE,
    description:
      "ساپیو دستیار هوش مصنوعی بازار سرمایهٔ ایران است: گزارش‌های مالی، تولید و فروش ماهانه، صندوق‌ها و اختیار معامله را به فارسی بپرسید.",
    kind: "home",
    changeFrequency: "weekly",
  },
  {
    path: "/guide",
    title: PRODUCT_GUIDE_TITLE,
    description:
      "ساپیو چه کارهایی می‌کند، هر امکان کجاست و چطور از آن استفاده کنید: تحلیل سهم، صندوق‌ها، اختیار معامله، هشدارها و تلگرام.",
    kind: "guide",
    changeFrequency: "weekly",
  },
  {
    path: "/options-guide",
    title: OPTIONS_GUIDE_TITLE,
    description:
      "آموزش اختیار معامله در بورس ایران از پایه تا پیشرفته: حق خرید و فروش، اعمال و تسویه، نوسان ضمنی، مدل بلک–شولز، یونانی‌ها و ریسک‌ها.",
    kind: "guide",
    changeFrequency: "monthly",
  },
  {
    path: "/funds-guide",
    title: FUNDS_GUIDE_TITLE,
    description:
      "انواع صندوق‌های سرمایه‌گذاری در ایران: سهامی، درآمد ثابت، مختلط، اهرمی، طلا و کالایی؛ صندوق قابل معامله یا صدور و ابطالی و ارزش خالص دارایی.",
    kind: "guide",
    changeFrequency: "monthly",
  },
  {
    path: "/hedge-guide",
    title: HEDGE_GUIDE_TITLE,
    description:
      "پوشش ریسک سهم با خرید اختیار فروش در ساپیو: چطور بپرسید، هر بخش پاسخ چه معنایی دارد و هزینه و زیان احتمالی چطور نشان داده می‌شود.",
    kind: "guide",
    changeFrequency: "monthly",
  },
  {
    path: "/technical-guide",
    title: TECHNICAL_GUIDE_TITLE,
    description:
      "خلاصهٔ تکنیکال ساپیو: گیج‌های اسیلاتور و میانگین متحرک، برچسب‌ها، تقاطع‌ها، سطوح پیوت و فیلتر سهم‌ها با RSI و P/E به زبان ساده.",
    kind: "guide",
    changeFrequency: "monthly",
  },
  {
    path: "/market-guide",
    title: MARKET_GUIDE_TITLE,
    description:
      "نمونهٔ پاسخ‌های ساپیو و پرسش مناسب برای تحلیل سهم، مقایسهٔ شرکت‌های یک صنعت، گزارش ماهانه و دنبال‌کردن بازار.",
    kind: "guide",
    changeFrequency: "monthly",
  },
  {
    path: "/support",
    title: SUPPORT_TITLE,
    description:
      "راه‌های ارتباط با تیم پشتیبانی ساپیو: پیام در خود ساپیو، تلگرام و دایرکت اینستاگرام.",
    kind: "support",
    changeFrequency: "monthly",
  },
];

export function publicPage(path: PublicPagePath): PublicPage {
  const page = PUBLIC_PAGES.find((entry) => entry.path === path);
  if (!page) throw new Error(`Unknown public page: ${path}`);
  return page;
}
