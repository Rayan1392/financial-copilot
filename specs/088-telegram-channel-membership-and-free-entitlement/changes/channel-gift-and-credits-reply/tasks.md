# Tasks: Channel membership gift and a readable `/credits` reply

Status: Gate A: Approved by Kamran on 2026-12-06 — plan proposed, Gate B not approved

## Feature Folder

`088-telegram-channel-membership-and-free-entitlement/changes/channel-gift-and-credits-reply`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] 087 and 088 are done (their task lists are ticked).
- [ ] Read `user-story.md`, `design-proposal.md` and the referenced docs.
- [ ] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Domain policy (no I/O)

- [ ] 1.1 `ChannelGiftPeriod` value object: Persian calendar month key in Tehran time (`yyyy-MM`) from a UTC instant; `Welcome` sentinel.
- [ ] 1.2 `ChannelMembershipGiftPolicy.Decide(isEligibleMember, telegramUserGiftHistory, now)` → `None | Welcome(amount) | Monthly(amount, monthKey)`; welcome month gets no monthly gift.
- [ ] 1.3 Unit tests: first eligible check, same month, next month, welcome month, non-member, month boundary at Tehran midnight (UTC+03:30), Persian year change (Esfand → Farvardin).

### 2. Billing persistence and grant

- [ ] 2.1 `TelegramChannelGiftGrantRow` + EF configuration + migration on `BillingDbContext` (table, unique index `telegram_user_id, gift_kind, period_key`).
- [ ] 2.2 `IChannelGiftGrantService.EnsureAsync(actor, account, telegramUserId, membership, correlationId)` in Infrastructure: reads history, asks the policy, writes ledger `Adjustment` (`AllocationSource = TelegramChannelGift`, idempotency key per requirement), wallet projection, outbox event `Billing.TelegramChannelGiftGranted`, one transaction; unique-index conflict → "already granted" result, no exception.
- [ ] 2.3 Options `WelcomeGiftCredits`, `MonthlyGiftCredits`, `GiftPolicyVersion` with startup validation; appsettings + `docker-compose.yml` env mapping (`TELEGRAM_WELCOME_GIFT_CREDITS`, `TELEGRAM_MONTHLY_GIFT_CREDITS`).
- [ ] 2.4 Integration tests (Postgres test container as existing billing tests): grant once, concurrent grant, relink to a second account, gift survives plan period expiry in `GetSpendableSnapshotAsync`.

### 3. Wiring

- [ ] 3.1 `AiFacadeBillingHook`: replace the daily `EnsureAsync` grant with the gift grant (linked actors only, skipped for Unlimited and existing reservations); keep daily-bucket consumption for reservations that already carry `TelegramDailyFreeAllowance`.
- [ ] 3.2 `TelegramMembershipRevalidationProcessor`: after a successful eligible verification, call the gift grant.
- [ ] 3.3 `TelegramMembershipService.GetMyTelegramEntitlementAsync` (or a new `TelegramCreditStatusQuery`): verify membership when the cached verification is missing or stale (existing cache rules), grant due gifts, and return plan (name, code, expiry, quota mode, included credits), spendable capacity, membership outcome (`Member | NotMember | Unknown | NotLinked | NoChannel`) and the gift just granted.
- [ ] 3.4 Remove daily-allowance fields from the Telegram credit view (keep the web/API entitlement contract fields; mark `FreeDailyAllowance` obsolete in `GET /api/v1/telegram/entitlement/me` docs).

### 4. Telegram presentation

- [ ] 4.1 New `TelegramCreditStatusText` (Telegram presentation, Persian strings in one place) building the lines and next-step map from requirement 7–8; Persian digits and date via the existing Telegram formatters.
- [ ] 4.2 `BuildCreditsResult` uses it; join button = inline URL action to `https://t.me/<channel without @>`.
- [ ] 4.3 Unit tests: every next-step row, Unlimited, no plan, capacity above included, gift just granted (welcome / monthly), and a guard test that the text contains no enum name.

### 5. Docs and ops

- [ ] 5.1 Update `docs/telegram-channel-membership-and-free-entitlement.md` (gift rules, config, daily allowance retired) and `docs/billing-and-credits-domain.md` (allocation source).
- [ ] 5.2 `specs/088-…/user-story.md`: note the daily allowance is replaced by this change; `specs/README.md` index line.
- [ ] 5.3 CHANGELOG `[Unreleased]` Persian line (gift + clearer `/credits`).
- [ ] 5.4 Release step in `docs/release/release-process.md` notes for this release: set `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` in the prod `.env` and `docker compose up -d api worker` after deploy (owner approval at release time); gateway needs no redeploy.

## Tests

- [ ] Unit: policy, month key, text builder, hook wiring.
- [ ] Integration: grant service against `BillingDbContext`, migration applies.
- [ ] Architecture tests stay green (domain policy has no Infrastructure references).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green; no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context BillingDbContext` reports none.
- [ ] Acceptance criteria 1–9 checked in tests; 10 checked on production after release.
- [ ] Reference docs updated; CHANGELOG line added.
- [ ] No new warnings.
