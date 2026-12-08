/**
 * Feature 192: the one web owner of Sapio's support channels. Every surface that names a channel (the /support page,
 * the messages page, the account menus, the sign-in card, the guide) reads it from here. The backend twin for the
 * guide text and the Telegram bot is `SupportChannels` in FinancialCopilot.Application/AI/ProductGuide.
 */
export const SUPPORT_TITLE = "پشتیبانی و ارتباط با ما";
export const SUPPORT_PATH = "/support";

export const TELEGRAM_SUPPORT = {
  handle: "SapioAI_Support",
  url: "https://t.me/SapioAI_Support",
} as const;

export const INSTAGRAM_SUPPORT = {
  handle: "sapioai.ir",
  /** Opens the Direct thread with the page (phones with the app); desktop browsers may land on the profile. */
  directUrl: "https://ig.me/m/sapioai.ir",
  pageUrl: "https://www.instagram.com/sapioai.ir/",
} as const;

export type SupportSource = "desktop" | "mobile";

export const parseSupportSource = (value: unknown): SupportSource | undefined =>
  value === "desktop" || value === "mobile" ? value : undefined;

/** Attributes every link that leaves Sapio for a support channel carries. */
export const EXTERNAL_LINK = { target: "_blank", rel: "noopener noreferrer" } as const;
