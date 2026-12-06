# User Story: Channel membership gift and a readable `/credits` reply

## Feature Folder

`088-telegram-channel-membership-and-free-entitlement/changes/channel-gift-and-credits-reply`

## Layers / Area

Layers: backend | database | ops
Area: Telegram, Billing

## Priority

P1

## Complexity

M

## Depends On

088-telegram-channel-membership-and-free-entitlement, 087-telegram-account-linking-and-channel-identity

## References

- `design-proposal.md` in this folder (approved at Gate A on 2026-12-06)
- `docs/telegram-channel-membership-and-free-entitlement.md`
- `docs/billing-and-credits-domain.md`
- Code: `TelegramAiAssistantAdapter.BuildCreditsResult`, `TelegramMembershipService` (verification, `EnsureAsync` daily grant), `AiFacadeBillingHook`, `TelegramMembershipRevalidationProcessor`, `UsageController.GetMyUsage` (plan + spendable wallet), `IExpiryAwareWalletReadService`, `ISubscriptionPlanRepository`
- Data model: `BillingDbContext` (`UsageLedgerEntries`, `WalletProjections`, `DailyFreeAllowanceGrants`), `AuthDbContext` (`TelegramChannelMembershipVerifications`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user on Telegram,
I want `/credits` to tell me my plan and how much credit I have left in plain Persian, and to get a gift for joining and staying in Sapio's channel,
so that I understand my balance and have a reason to follow the channel.

## Business Context

The owner tested `/credits` after the 2026-12-06 gateway deploy and got enum names (`UnknownProviderFailure`, `VerifyMembership`) and a "today's free quota" line that meant nothing to him. The required channel was never set up, so membership checks always failed. The owner created `@sapioai_ir`, made the bot an administrator, and replaced the daily 5-credit allowance with a one-time welcome gift plus a monthly gift.

## Scope

- New channel gift: 10 credits once per Telegram account on first verified membership; 5 credits per Persian calendar month (Tehran) while a member.
- `/credits` reply rewritten: plan name and expiry, remaining credit (and plan included credit), gift line, one plain Persian next-step sentence, join button.
- `/credits` verifies membership (using the existing cache) and grants due gifts before answering.
- The daily allowance stops granting.
- Server setting `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` at release.

## Out Of Scope

- Plan prices, plan credit amounts, the web credit display.
- Removing the daily allowance tables or historic rows.
- A web or admin view of channel gifts (→ `specs/backlog.md` if wanted).

## Functional Requirements

1. **Welcome gift.** When a linked Telegram user is verified as a member (creator, administrator, member, restricted member) and that Telegram user id has never received a welcome gift, grant `WelcomeGiftCredits` (10) to the linked Sapio account.
2. **Monthly gift.** When a verified member has no monthly gift for the current Persian month (Tehran time, key `yyyy-MM` in the Persian calendar) and did not receive the welcome gift in that same month, grant `MonthlyGiftCredits` (5).
3. **Keyed by Telegram user.** Both gifts are unique per Telegram user id (welcome: once ever; monthly: once per month key), enforced by a unique database index, so relinking to another Sapio account, leaving and rejoining, or concurrent requests cannot grant twice.
4. **Normal balance, no expiry.** A gift is a Billing ledger `Adjustment` (allocation source `TelegramChannelGift`) that adds to the wallet like other non-expiring credit; it is spendable on web and Telegram and is never taken back. Leaving the channel only stops future monthly gifts.
5. **When gifts are checked.** On `/credits`, before a Telegram-originated AI reservation (where the daily allowance was checked), and in the existing membership revalidation processor. A failed or unknown membership check grants nothing and does not block the reply.
6. **Daily allowance stops.** `AiFacadeBillingHook` no longer grants the daily allowance; existing daily rows and ledger evidence stay; consumption of a still-open daily bucket keeps working until it expires.
7. **`/credits` text.** Lines, in this order:
   - «وضعیت اعتبار شما»
   - «اشتراک: ‹plan name›» plus « (تا ‹Persian date›)» when the plan has an expiry; no plan → «اشتراک: رایگان».
   - «اعتبار باقی‌مانده: ‹spendable capacity›», with « از ‹included›» only when the plan is finite and capacity ≤ included; Unlimited plan → «اعتبار: نامحدود».
   - Gift line, only when a channel is configured and the account is linked: «هدیهٔ عضویت کانال: ‹n› اعتبار ‹همین حالا / این ماه› دریافت شد» when a gift was just granted; otherwise «هدیهٔ عضویت کانال: هدیهٔ این ماه دریافت شده است» for a member, nothing for a non-member (the next step covers it).
   - At most one next-step sentence (table below). Numbers use Persian digits as elsewhere in Telegram replies.
8. **Next step map** (first matching row):

   | Situation | Sentence | Button |
   |---|---|---|
   | Telegram not linked | «برای استفاده از اعتبار حسابتان، تلگرام را به حساب ساپیو وصل کنید.» | existing link action |
   | Not a member | «با عضویت در کانال ساپیو ۱۰ اعتبار هدیه و هر ماه ۵ اعتبار می‌گیرید. بعد از عضویت دوباره /credits را بزنید.» | «عضویت در کانال» (t.me link of the configured channel) |
   | Membership could not be checked | «عضویت شما در کانال الان قابل بررسی نیست؛ چند دقیقهٔ دیگر دوباره امتحان کنید.» | none |
   | Finite plan and capacity ≤ 0 | «اعتبار شما تمام شده است. برای خرید اشتراک /plans را بزنید.» | none |
   | Otherwise | no sentence | none |

9. No enum name, status code or English word other than the plan name appears in the reply.
10. Configuration (`Telegram:Membership`): `WelcomeGiftCredits` (default 10), `MonthlyGiftCredits` (default 5), `GiftPolicyVersion` (`telegram-channel-gift-v1`); validated at startup (≥ 0). `DailyFreeCredits` stays for history but is no longer used for grants.

## Data / Schema

- `BillingDbContext`: new table `billing_telegram_channel_gift_grants` — `id` (uuid PK), `telegram_user_id` (bigint), `gift_kind` (`Welcome` | `Monthly`, text), `period_key` (`welcome` or Persian `yyyy-MM`), `customer_account_id`, `actor_id`, `tenant_id`, `amount`, `policy_version`, `ledger_entry_id`, `granted_at_utc`, `correlation_id`. Unique index (`telegram_user_id`, `gift_kind`, `period_key`).
- Ledger idempotency key `telegram-channel-gift:{telegramUserId}:{kind}:{periodKey}`.
- One EF Core migration on `BillingDbContext`; no change to `AuthDbContext`.

## Acceptance Criteria

1. A linked member with no gift history gets exactly 10 credits on the first `/credits`; the wallet and ledger show one `TelegramChannelGift` adjustment.
2. The same user in the same Persian month gets nothing more; in the next Persian month they get 5 on the first check.
3. A second Sapio account linked to the same Telegram user gets no welcome gift; concurrent first checks grant once.
4. A non-member gets no gift and the join sentence with a button opening `https://t.me/sapioai_ir`.
5. A failed membership check gives the "could not be checked" sentence, grants nothing, and the reply still shows plan and credit.
6. The reply never contains `UnknownProviderFailure`, `VerifyMembership`, `JoinRequiredChannel` or any other enum name (tested for every next-step row).
7. Plan line and remaining credit equal what `/api/v1/usage/me` returns for the same account (plan name, expiry, spendable capacity, included credits); Unlimited shows «نامحدود».
8. No new daily allowance grant is written after the change; an open daily bucket from before still applies to the charge it was reserved for.
9. Gift credits remain after the user leaves the channel and after their plan period expires.
10. Production: with `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir`, the owner's `/credits` shows a gift line and no error text.

## Assumptions

- The bot is an administrator of `@sapioai_ir` (owner confirmed 2026-12-06), so `getChatMember` answers.
- Non-period wallet credit (as for admin adjustments) is not removed by subscription period expiry; `GetSpendableSnapshotAsync` subtracts only expired subscription periods and top-up sources (verified in code, task 2.4 adds a test).
- Plan names are shown as stored (`Free`, `Plus`, `Pro`, `Max`), as the web app does.
