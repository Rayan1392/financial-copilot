import { financialCopilotApi } from "./api-client";

export type TelegramLinkPreview = {
  maskedTelegramUserId: string;
  username?: string | null;
  expiresAtUtc: string;
};

/** Feature 202: the messengers Sapio links to; also the API route segment (`api/v1/{messenger}`). */
export type Messenger = "telegram" | "bale";

export type TelegramLinkChallenge = {
  deepLink: string;
  expiresAtUtc: string;
  correlationId: string;
  /** Bale only: the 8-character code the user sends to the Bale bot. */
  code?: string | null;
};

export type TelegramLinkView = {
  telegramUserId: number;
  telegramChatId: number;
  username?: string | null;
  linkedAtUtc: string;
  lastVerifiedAtUtc: string;
  /** https://t.me/<bot> of the configured bot, so a linked user can open it. */
  botUrl?: string | null;
};

export type TelegramMembershipVerification = {
  status: number;
  isEligible: boolean;
  verifiedAtUtc: string;
  validUntilUtc: string;
  channelId: string;
  correlationId: string;
  failureCategory: number;
  actions?: TelegramInlineAction[];
};

export type TelegramInlineAction = {
  kind: string;
  label: string;
  url?: string | null;
  callbackData?: string | null;
  isPrimary: boolean;
};

export type TelegramDailyFreeAllowance = {
  allowanceDateKey: string;
  policyVersion: string;
  totalCredits: number;
  usedCredits: number;
  remainingCredits: number;
  expiresAtUtc: string;
};

export type TelegramEntitlement = {
  link?: TelegramLinkView | null;
  membership?: TelegramMembershipVerification | null;
  freeDailyAllowance: TelegramDailyFreeAllowance;
  paidAvailableSpendingCapacity: number;
  consumptionOrder: string;
  nextAction: string;
  actions: TelegramInlineAction[];
  generatedAtUtc: string;
};

export async function createTelegramLinkChallenge(messenger: Messenger = "telegram") {
  return financialCopilotApi<TelegramLinkChallenge>(`/api/v1/${messenger}/link-token`, {
    method: "POST",
  });
}

export async function getTelegramLink(messenger: Messenger = "telegram") {
  return financialCopilotApi<TelegramLinkView>(`/api/v1/${messenger}/link/me`);
}

export async function unlinkTelegram(messenger: Messenger = "telegram") {
  return financialCopilotApi<void>(`/api/v1/${messenger}/link/me`, { method: "DELETE" });
}

export async function verifyTelegramMembership() {
  return financialCopilotApi<TelegramMembershipVerification>("/api/v1/telegram/membership/verify", {
    method: "POST",
  });
}

export async function getTelegramEntitlement(messenger: Messenger = "telegram") {
  return financialCopilotApi<TelegramEntitlement>(`/api/v1/${messenger}/entitlement/me`);
}

export async function previewTelegramLink(token: string, messenger: Messenger = "telegram") {
  return financialCopilotApi<TelegramLinkPreview>(`/api/v1/${messenger}/link/web-preview`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ token }),
  });
}

export async function confirmTelegramLink(token: string, messenger: Messenger = "telegram") {
  return financialCopilotApi<void>(`/api/v1/${messenger}/link/web-confirm`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ token }),
  });
}

/** Feature 202: one messenger on «اتصال به پیام‌رسان‌ها». */
export type MessengerConnection = {
  platform: Messenger;
  linked: boolean;
  username?: string | null;
  linkedAtUtc?: string | null;
  notificationsEnabled: boolean;
  botUrl: string;
};

export type MessengerConnections = {
  /** While false the Bale card is hidden (Bale is not switched on yet). */
  baleEnabled: boolean;
  messengers: MessengerConnection[];
};

export async function getMessengerConnections() {
  return financialCopilotApi<MessengerConnections>("/api/v1/messengers/me");
}

/** Turns alerts on or off for one linked messenger. */
export async function setMessengerNotifications(messenger: Messenger, enabled: boolean) {
  return financialCopilotApi<void>(`/api/v1/messengers/${messenger}/notifications`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ enabled }),
  });
}
