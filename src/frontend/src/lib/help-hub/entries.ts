import { MARKET_GUIDE_TITLE } from "@/lib/market-guide/catalog";
import { PRACTICE_TITLE } from "@/lib/option-practice/wording";
import { PRODUCT_GUIDE_TITLE } from "@/lib/product-guide/guide";
import { SUPPORT_TITLE } from "@/lib/support/channels";
import { HEDGE_GUIDE_TITLE } from "@/lib/hedge-guide/content";
import { FUNDS_GUIDE_TITLE } from "@/lib/funds-guide/content";

/**
 * Feature 203: the one owner of the «راهنما و پشتیبانی» hub. The phone page `/m/account/help` and the desktop
 * account sub-menu both render this list, so a new guide is added here only.
 */
export const HELP_HUB_TITLE = "راهنما و پشتیبانی";
export const HELP_HUB_HINT = "آموزش‌ها، نمونه پرسش‌ها و تماس با ما";
export const HELP_ASSISTANT_ENTRY_TITLE = "از دستیار راهنما بپرسید";
export const HELP_ASSISTANT_ENTRY_HINT = "مثلاً «تحلیل تکنیکال کجاست؟»";

/** Short menu form; the options guide page keeps its own longer h1. */
export const OPTIONS_GUIDE_MENU_TITLE = "راهنمای اختیار معامله";

export type HelpHubIcon =
  | "product-guide"
  | "market-guide"
  | "options-guide"
  | "hedge-guide"
  | "funds-guide"
  | "practice"
  | "support";

export type HelpHubPath =
  | {
      to: "/guide" | "/market-guide" | "/support" | "/options-guide";
      search: { source: "mobile" | "desktop" };
    }
  | { to: "/hedge-guide" | "/funds-guide" | "/m/option-practice" | "/option-practice" };

export interface HelpHubEntry {
  id: string;
  title: string;
  hint: string;
  icon: HelpHubIcon;
  phone: HelpHubPath;
  desktop: HelpHubPath;
  /** Shown only when option practice is available to the user. */
  requiresPractice?: boolean;
}

export interface HelpHubGroup {
  id: string;
  title: string;
  entries: readonly HelpHubEntry[];
}

export const helpHubGroups: readonly HelpHubGroup[] = [
  {
    id: "start",
    title: "شروع کار",
    entries: [
      {
        id: "product-guide",
        title: PRODUCT_GUIDE_TITLE,
        hint: "بخش‌ها و امکانات، قدم‌به‌قدم",
        icon: "product-guide",
        phone: { to: "/guide", search: { source: "mobile" } },
        desktop: { to: "/guide", search: { source: "desktop" } },
      },
      {
        id: "market-guide",
        title: MARKET_GUIDE_TITLE,
        hint: "چه بپرسید و چه پاسخی می‌گیرید",
        icon: "market-guide",
        phone: { to: "/market-guide", search: { source: "mobile" } },
        desktop: { to: "/market-guide", search: { source: "desktop" } },
      },
    ],
  },
  {
    id: "learn",
    title: "آموزش بازار",
    entries: [
      {
        id: "options-guide",
        title: OPTIONS_GUIDE_MENU_TITLE,
        hint: "مفاهیم، استراتژی‌ها و ریسک‌ها",
        icon: "options-guide",
        phone: { to: "/options-guide", search: { source: "mobile" } },
        desktop: { to: "/options-guide", search: { source: "desktop" } },
      },
      {
        id: "hedge-guide",
        title: HEDGE_GUIDE_TITLE,
        hint: "محافظت از سهام با اختیار فروش",
        icon: "hedge-guide",
        phone: { to: "/hedge-guide" },
        desktop: { to: "/hedge-guide" },
      },
      {
        id: "funds-guide",
        title: FUNDS_GUIDE_TITLE,
        hint: "سهامی، درآمد ثابت، طلا و …",
        icon: "funds-guide",
        phone: { to: "/funds-guide" },
        desktop: { to: "/funds-guide" },
      },
      {
        id: "practice",
        title: PRACTICE_TITLE,
        hint: "معامله با پول مجازی، بدون ریسک",
        icon: "practice",
        phone: { to: "/m/option-practice" },
        desktop: { to: "/option-practice" },
        requiresPractice: true,
      },
    ],
  },
  {
    id: "support",
    title: "پشتیبانی",
    entries: [
      {
        id: "support",
        title: SUPPORT_TITLE,
        hint: "پیام در ساپیو، تلگرام، اینستاگرام",
        icon: "support",
        phone: { to: "/support", search: { source: "mobile" } },
        desktop: { to: "/support", search: { source: "desktop" } },
      },
    ],
  },
];

/** The groups with rows the user cannot use left out (and groups left empty dropped). */
export function visibleHelpHubGroups(options: { practice: boolean }): HelpHubGroup[] {
  return helpHubGroups
    .map((group) => ({
      ...group,
      entries: group.entries.filter((entry) => !entry.requiresPractice || options.practice),
    }))
    .filter((group) => group.entries.length > 0);
}
