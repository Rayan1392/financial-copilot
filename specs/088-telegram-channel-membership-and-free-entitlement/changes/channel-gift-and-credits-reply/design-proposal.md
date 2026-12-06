# Telegram `/credits` reply: plan, remaining credit, plain Persian

Status: **Gate A: Approved by Kamran on 2026-12-06** (channel @sapioai_ir; three gift rules confirmed)
Layers / Area: backend · Telegram, Billing
Kind: change to an existing feature (Feature 088 channel membership + Telegram commands)

## What the owner saw (2026-12-06, after gateway v1.64.0)

```
وضعیت اعتبار تلگرام:
سهمیه رایگان امروز: 0 از 5 اعتبار باقی مانده
ظرفیت پرداختی: 1603 اعتبار
عضویت کانال: نامعتبر (UnknownProviderFailure)
اقدام بعدی: VerifyMembership
```

## Findings

- The text is built in `TelegramAiAssistantAdapter.BuildCreditsResult` from `TelegramEntitlementView`. It prints raw enum names (`Status`, `NextAction`) and never reads the subscription plan.
- «سهمیه رایگان امروز» is Feature 088: a Telegram-only daily allowance (5 credits, Tehran day) granted only to linked users who are members of a required Telegram channel. The channel is `Telegram:Membership:RequiredChannelId` (appsettings default `@financial_copilot_channel`, overridden by `TELEGRAM_REQUIRED_CHANNEL_ID` in the server `.env`).
- The API asks the Linode gateway, which calls Telegram `getChatMember`. Telegram only answers this for a channel where the bot is an administrator. `UnknownProviderFailure` means that call failed (channel missing, bot not admin, or gateway unreachable); the failure is cached 5 minutes and the allowance is then refused (fail-closed).
- The web app already shows plan name, remaining credit, included credit and expiry from the usage summary (`PlanName`, `AvailableSpendingCapacity`, `PlanIncludedCredits`, `SubscriptionExpiresAtUtc`, `CreditQuotaMode`). One source of truth exists; Telegram should read the same one.

## Proposed reply

```
وضعیت اعتبار شما

اشتراک: پرو (تا ۱۴۰۵/۱۰/۱۵)
اعتبار باقی‌مانده: ۱٬۶۰۳ از ۲٬۰۰۰
هدیهٔ عضویت کانال: ۵ اعتبار این ماه دریافت شد      ← only when the channel rule is on
```

then one plain Persian next-step sentence only when there is something to do, e.g.:

- not linked: «برای استفاده از اعتبار حسابتان، تلگرام را به حساب ساپیو وصل کنید.»
- not a channel member: «با عضویت در کانال … ۱۰ اعتبار هدیه و هر ماه ۵ اعتبار می‌گیرید؛ بعد از عضویت دوباره /credits را بزنید.» + a «عضویت در کانال» button
- membership could not be checked: «عضویت شما در کانال الان قابل بررسی نیست؛ چند دقیقهٔ دیگر دوباره امتحان کنید.»
- credit finished: «اعتبار شما تمام شده است. برای خرید اشتراک /plans را بزنید.»
- Unlimited plan: «اعتبار نامحدود» instead of numbers.

Enum names never appear. The Persian wording and the status→sentence map live in one place in the Telegram presentation code, with tests.

## Owner's decision (2026-12-06)

Keep the channel rule, but replace the 5-credit daily allowance with:
- **10 credits once**, when a linked Telegram user is first verified as a channel member;
- **5 credits every month** while the user stays a member.

Channel: `@sapioai_ir` (https://t.me/sapioai_ir), created by the owner 2026-12-06. The bot must be an administrator there; `TELEGRAM_REQUIRED_CHANNEL_ID=@sapioai_ir` goes in the server `.env` when this change is released.

## Proposed rules for the new gift (to confirm at Gate A)

1. **Once per Telegram account.** The 10-credit welcome gift is keyed by the Telegram user id (not the Sapio account), so leaving and rejoining, or relinking to another account, does not give it again.
2. **Month = Persian calendar month (Tehran time).** The 5-credit gift is granted once per month, at the first check in that month (`/credits`, a Telegram question, or the existing background revalidation) when the user is a member. The month of the welcome gift gets no extra 5.
3. **Credits go into the user's normal balance** (usable on web and Telegram) as Billing ledger grants with their own allocation source and an idempotency key (actor + Telegram user + month), like today's daily grant.
4. **No expiry, no take-back.** Granted credits stay even if the user leaves the channel; leaving only stops future monthly gifts.
5. **The old daily allowance stops** for new days; already granted daily rows stay as history.

Reply line when the rule applies: «هدیهٔ عضویت کانال: ۵ اعتبار این ماه دریافت شد» or the join sentence with the button.

## Out of scope

Changing plan prices or the web credit display.
