# Tasks: Channel membership gift and a readable `/credits` reply

Status: Gate A: Approved by Kamran on 2026-12-06 — Gate B: Approved by Kamran on 2026-12-06

## Feature Folder

`088-telegram-channel-membership-and-free-entitlement/changes/channel-gift-and-credits-reply`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] 087 and 088 are done (their task lists are ticked).
- [x] Read `user-story.md`, `design-proposal.md` and the referenced docs.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Domain policy (no I/O)

- [x] 1.1 `ChannelGiftPeriod` value object: Persian calendar month key in Tehran time (`yyyy-MM`) from a UTC instant; `Welcome` sentinel.
- [x] 1.2 `ChannelMembershipGiftPolicy.Decide(isEligibleMember, telegramUserGiftHistory, now)` → `None | Welcome(amount) | Monthly(amount, monthKey)`; welcome month gets no monthly gift.
- [x] 1.3 Unit tests: first eligible check, same month, next month, welcome month, non-member, month boundary at Tehran midnight (UTC+03:30), Persian year change (Esfand → Farvardin).

### 2. Billing persistence and grant

- [x] 2.1 `TelegramChannelGiftGrantRow` + EF configuration + migration on `BillingDbContext` (table, unique index `telegram_user_id, gift_kind, period_key`).
- [x] 2.2 `IChannelGiftGrantService.EnsureAsync(actor, account, telegramUserId, membership, correlationId)` in Infrastructure: reads history, asks the policy, writes ledger `Adjustment` (`AllocationSource = TelegramChannelGift`, idempotency key per requirement), wallet projection, outbox event `Billing.TelegramChannelGiftGranted`, one transaction; unique-index conflict → "already granted" result, no exception.
- [x] 2.3 Options `WelcomeGiftCredits`, `MonthlyGiftCredits`, `GiftPolicyVersion` with startup validation; appsettings + `docker-compose.yml` env mapping (`TELEGRAM_WELCOME_GIFT_CREDITS`, `TELEGRAM_MONTHLY_GIFT_CREDITS`).
- [x] 2.4 Integration tests (Postgres test container as existing billing tests): grant once, concurrent grant, relink to a second account, gift survives plan period expiry in `GetSpendableSnapshotAsync`.

### 3. Wiring

- [x] 3.1 `AiFacadeBillingHook`: replace the daily `EnsureAsync` grant with the gift grant (linked actors only, skipped for Unlimited and existing reservations); keep daily-bucket consumption for reservations that already carry `TelegramDailyFreeAllowance`.
- [x] 3.2 `TelegramMembershipRevalidationProcessor`: after a successful eligible verification, call the gift grant.
- [x] 3.3 `TelegramMembershipService.GetMyTelegramEntitlementAsync` (or a new `TelegramCreditStatusQuery`): verify membership when the cached verification is missing or stale (existing cache rules), grant due gifts, and return plan (name, code, expiry, quota mode, included credits), spendable capacity, membership outcome (`Member | NotMember | Unknown | NotLinked | NoChannel`) and the gift just granted.
- [~] 3.4 Remove daily-allowance fields from the Telegram credit view (keep the web/API entitlement contract fields; mark `FreeDailyAllowance` obsolete in `GET /api/v1/telegram/entitlement/me` docs).

### 4. Telegram presentation

- [x] 4.1 New `TelegramCreditStatusText` (Telegram presentation, Persian strings in one place) building the lines and next-step map from requirement 7–8; Persian digits and date via the existing Telegram formatters.
- [x] 4.2 `BuildCreditsResult` uses it; join button = inline URL action to `https://t.me/<channel without @>`.
- [x] 4.3 Unit tests: every next-step row, Unlimited, no plan, capacity above included, gift just granted (welcome / monthly), and a guard test that the text contains no enum name.

### 5. Docs and ops

- [x] 5.1 Update `docs/telegram-channel-membership-and-free-entitlement.md` (gift rules, config, daily allowance retired) and `docs/billing-and-credits-domain.md` (allocation source).
- [x] 5.2 `specs/088-…/user-story.md`: note the daily allowance is replaced by this change; `specs/README.md` index line.
- [x] 5.3 CHANGELOG `[Unreleased]` Persian line (gift + clearer `/credits`).
- [~] 5.4 Release step in `docs/release/release-process.md` notes for this release: set `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` in the prod `.env` and `docker compose up -d api worker` after deploy (owner approval at release time); gateway needs no redeploy.

## Tests

- [x] Unit: policy, month key, text builder, hook wiring.
- [x] Integration: grant service against `BillingDbContext`, migration applies.
- [x] Architecture tests stay green (domain policy has no Infrastructure references).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green; no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context BillingDbContext` reports none.
- [~] Acceptance criteria 1–9 checked in tests; 10 is checked on production after release.
- [x] Reference docs updated; CHANGELOG line added.
- [x] No new warnings.

## Deviations From The Plan

- **Names:** the policy is `TelegramChannelGiftPolicy` with `TehranPersianMonth` in `FinancialCopilot.Billing.Services` (Billing is the domain-level project that already owns `TehranCalendarDay`); the grant service is `ITelegramChannelGiftService`, implemented by `TelegramMembershipService` next to the membership check it reads.
- **4.2 join button → link in text.** The Telegram gateway sends only callback buttons (no URL buttons), so the join link `https://t.me/sapioai_ir` is part of the next-step sentence and the reply offers the existing «بررسی دوباره عضویت» button. A URL button needs a gateway change and redeploy (backlog).
- **3.4:** the web/API entitlement contract (`GET /api/v1/telegram/entitlement/me`) is unchanged and not marked obsolete; only the Telegram reply stopped using it.
- **2.4:** concurrency, relink and period-expiry cases run as SQLite unit tests (`TelegramMembership088CompletionTests`); the PostgreSQL integration tests cover the grant, its ledger row and the AI hook (`TelegramMembership088Tests`).
- **Worker revalidation:** the worker host has no `Telegram:Membership:RequiredChannelId` mapping in `docker-compose.yml`; gifts through background revalidation only happen where revalidation runs with the channel configured. `/credits` and AI use grant gifts in the API.
- **5.4:** the release step (set `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` in the prod `.env`, recreate `api`) is done at release with the owner's approval.
