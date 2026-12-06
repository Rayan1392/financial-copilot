# Telegram channel membership and free entitlement

Feature 088 adds channel-membership eligibility for the Telegram free allowance without creating a Telegram wallet.

## Runtime configuration

```json
"Telegram": {
  "Membership": {
    "RequiredChannelId": "@sapioai_ir",
    "BotTokenEnvironmentVariable": "TELEGRAM_BOT_TOKEN",
    "VerificationCacheMinutes": 60,
    "ProviderFailureCacheMinutes": 5,
    "DailyFreeCredits": 5,
    "PolicyVersion": "telegram-free-daily-v1",
    "WelcomeGiftCredits": 10,
    "MonthlyGiftCredits": 5,
    "GiftPolicyVersion": "telegram-channel-gift-v1"
  }
}
```

The bot token is read from the configured environment variable. It must not be stored in source-controlled settings.

## Behavior

- `POST /api/v1/telegram/membership/verify` reads the active Feature 087 Telegram link, calls Telegram `getChatMember`, normalizes the provider status, and stores the latest verification plus history.
- Eligible statuses are creator, administrator, member, and restricted member with active membership.
- Unknown provider failures are fail-closed when no valid eligible cache exists. A valid cached eligible verification remains usable until its expiry.
- `GET /api/v1/telegram/entitlement/me` returns link state, membership freshness, the current Tehran-day free allowance bucket, paid spending capacity, and consumption order.
- The AI billing hook calls Billing before reservation. If the linked actor has a current eligible membership, Billing grants the Tehran-day allowance idempotently.

## Billing model

Billing remains the source of truth:

- Daily grants are recorded in `billing_daily_free_allowance_grants`.
- The grant also writes an immutable `billing_usage_ledger_entries` adjustment with `AllocationSource = TelegramDailyFreeAllowance`.
- AI charge ledger rows can carry `AllocationSource` and `AllowanceDateKey` evidence.
- The idempotency key is based on actor, Tehran date key, and policy version, so concurrent first use cannot create duplicate grants.
- Unused daily allowance is non-rollover and expires at the next Tehran-day boundary.

## Channel gift (replaces the daily allowance, 2026-12-06)

Change [`channel-gift-and-credits-reply`](../specs/088-telegram-channel-membership-and-free-entitlement/changes/channel-gift-and-credits-reply/user-story.md):

- **Welcome gift:** `WelcomeGiftCredits` (10) once per Telegram account, on its first fresh eligible membership check.
- **Monthly gift:** `MonthlyGiftCredits` (5) once per Persian calendar month (Asia/Tehran, key `yyyy-MM`, `TehranPersianMonth`) while a member. The month of the welcome gift gets no monthly gift. Rules live in `TelegramChannelGiftPolicy` (`FinancialCopilot.Billing.Services`).
- **Where checked:** the Telegram `/credits` command and its «بررسی دوباره عضویت» button (refreshing a missing or stale membership check first), the AI billing hook before a reservation (not for Unlimited plans), and the membership revalidation processor after an eligible result.
- **Storage:** `billing_telegram_channel_gift_grants`, unique on (`TelegramUserId`, `GiftKind`, `PeriodKey`), so relinking, rejoining or concurrent requests cannot grant twice. Each grant writes a ledger `Adjustment` (`OperationCode = Telegram.ChannelGift`, `AllocationSource = TelegramChannelGift`, idempotency key `telegram-channel-gift:{telegramUserId}:{kind}:{periodKey}`) and outbox event `Billing.TelegramChannelGiftGranted`.
- **Balance:** gift credits are ordinary non-expiring wallet credit, spendable on web and Telegram; leaving the channel only stops future monthly gifts.
- **Daily allowance:** no new daily grants are written. A bucket granted before the change still applies to its own day and leftovers are still expired at the Tehran-day boundary.
- **Bot requirement:** Telegram answers `getChatMember` only when the bot is an administrator of the channel. Without it every check is `UnknownProviderFailure` and no gift is granted.
- **Server:** set `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` (and optionally `TELEGRAM_WELCOME_GIFT_CREDITS`, `TELEGRAM_MONTHLY_GIFT_CREDITS`) in the production `.env`, then recreate `api`.

## `/credits` reply

Built by `TelegramCreditStatusText` (`FinancialCopilot.Application.Telegram`): plan name and expiry, spendable credit (with the plan's included credit when the balance is not above it, «نامحدود» for Unlimited), the gift line, and at most one plain Persian next step (link Telegram, join the channel, try again later, or buy a plan with `/plans`). Plan and credit come from the same sources as `GET /api/v1/usage/me`. Status and enum names are never shown.
