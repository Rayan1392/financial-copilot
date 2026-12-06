# Design Proposal: Fair-Use Limit For Fund Questions («حد استفادهٔ منصفانهٔ بخش صندوق‌ها»)

Status: Gate A: Approved by Kamran on 2026-12-06 (decision card «تأیید با پیشنهادها»: OQ-379–OQ-386 as proposed)

## Feature Folder

`185-fund-fair-use`

## Layers / Area

Layers: backend · frontend (answer note, admin plan features) · telegram-gateway (text note only)
Area: Billing · AI · Administration

## Priority / Complexity

P1 · M

## Depends On

- 179-fund-portfolio-answers (`FundPortfolioBillingPolicy`, status `FundPortfolioAnswered`, one credit per card)
- 180-fund-holders-answers (`FundHoldersBillingPolicy`, status `FundHoldersAnswered`, one credit per card)
- 183-askable-question-catalog (topic `funds` = the «صندوق‌ها» chip with the «آزمایشی» note)
- Billing: `AiFacadeBillingHook.FinalizeAsync` fixed-credit path, `PlanCapabilityService` / `billing_plan_capabilities`,
  `billing_usage_ledger_entries`, admin «اشتراک و اعتبار» plan features and «رویدادهای ممیزی»

## Goal

The owner (2026-12-05): «یک حد استفاده منصفانه برای بخش صندوق‌ها تعیین کنیم. بیش از آن حد میزان اعتباری که بابت هر
پرسش در بخش صندوق‌ها کسر می‌شود ضریبی داشته باشد.»

Each plan gets a number of fund answers per period at the normal price. Past that number, every further fund answer
costs its normal price × a multiplier. Nothing is blocked; it only costs more.

## What The Code Does Today (discovery)

| Fact | Where |
|---|---|
| A fund portfolio card with rows settles with status `FundPortfolioAnswered` at a fixed 1 credit, in every usage-based mode. | `FundPortfolioCapabilityExecutor.cs` (`FundPortfolioBillingPolicy`, OQ-307) |
| A fund holders card («کدام صندوق‌ها X دارند / وارد / خارج شدند») settles with `FundHoldersAnswered` at 1 credit. | `FundHoldersCapabilityExecutor.cs` (`FundHoldersBillingPolicy`) |
| Both reserve operation `AiQuery.Scanner` (1 credit hold); the fixed amount is chosen in `AiFacadeBillingHook.FinalizeAsync` from the completion status (`?? FundPortfolioBillingPolicy.FixedCredits(...) ?? FundHoldersBillingPolicy.FixedCredits(...)`). | `AiQueryBillingOperationSelector.cs`, `AiFacadeBillingHook.cs` |
| No-data, "did you mean" and insufficient-credit turns are free. | `DefaultPricingPolicy.ZeroChargeStatuses`, executors |
| The month chips inside a fund card call `GET api/ai/v1/funds/{id}/portfolio`: not a chat turn, never charged (only the 60/min actor rate limit). | `FundPortfolioCardController.cs` |
| Every charge is a row in `billing_usage_ledger_entries` with `CompletionStatus`, `CreditsCharged`, `AuditDescription`, indexed on `(CustomerAccountId, OccurredAt)`; refunds point back with `RelatedEntryId`. | `UsageLedgerEntry.cs`, `BillingEntityConfigurations.cs` |
| Plans: Free 250, Plus 260, Pro 2600 included credits (seed; production may differ), **Max = Unlimited** (no credits are deducted at all). | `BillingEntityConfigurations.cs` seed, `TahlilAppSubscriptionPolicy` |
| The plan feature matrix (`billing_plan_capabilities`: plan, capability code, enabled, `Limit`) is editable in admin «اشتراک و اعتبار» with a required reason, and the change is recorded in «رویدادهای ممیزی». | `PlanCapabilityService.cs`, `AdminManagementController.SetPlanCapabilities` |
| Telegram's free daily credits already use the Tehran calendar day (`GetTehranDay`). | `TelegramMembershipService.cs` |
| The «صندوق‌ها» topic holds four questions: fund-portfolio, fund-holders, fund-entered, fund-exited. Major shareholders and the reverse holder→stocks question are in the «سهامداران» topic. | `AskableQuestionCatalogContent.cs` |

## Proposed Design

### 1. What counts as a fund question (OQ-381)

A **counted fund answer** is a charged, not-refunded ledger entry whose completion status is in one set owned by a new
Billing-facing policy `FundFairUsePolicy`:

- `FundPortfolioAnswered` (Feature 179 card)
- `FundHoldersAnswered` (Feature 180: holders / entered / exited)
- later, the funds slice of Feature 184 («کدام صندوق‌ها سهم سه‌سبز خریدند») joins by adding its answered status here.

Not counted: free outcomes (no report, month not on file, did-you-mean, insufficient credit), month chips inside a
card, admin pages, major shareholders and the reverse holder→stocks question (they belong to «سهامداران»).

A unit test keeps the set and the catalog in step: every catalog question in topic `funds` must map to a status in
the set, so a new fund answer cannot silently escape the limit.

### 2. Period (OQ-379)

Per **Tehran calendar day** (resets at 00:00 Asia/Tehran), the same day the Telegram free allowance uses. Easy to say
in one sentence to a user and it stops a burst without punishing a steady user. Alternatives: calendar month, or the
subscription credit window.

### 3. Limits per plan (OQ-380)

Stored as one row per plan in the existing plan feature matrix, capability code `FundQuestions.FairUseDaily`, `Limit` =
answers per day at the normal price. **No row = no fair-use limit for that plan.** The owner edits the numbers in admin
«اشتراک و اعتبار» → plan features; the existing reason field and «رویدادهای ممیزی» record who changed what.

Proposed starting numbers: **Free 3 · Plus 15 · Pro 40 · Max no row (exempt).** Amended at Gate B by the owner (2026-12-06): **Free 2 · Plus 5 · Pro 10 · Max no row (unlimited, no deduction)**; past the limit each answer costs 3 credits.

Max is Unlimited: a multiplier on zero deducted credits changes nothing. Options for Max: (a) exempt in v1 and watch
its counts in Shadow mode (recommended); (b) a hard daily cap with a polite refusal, which is a different rule from
the one asked for.

### 4. Multiplier (OQ-382)

One multiplier for every plan, **×3**, in configuration `Billing:FundFairUse:Multiplier` (validated 1 ≤ m ≤ 10 at
startup). With today's 1-credit fund card, answer 6 of a Plus user on one day costs 3 credits. Alternative: tiered
(×2 up to twice the limit, ×4 beyond); proposed as backlog if ×3 proves too blunt.

### 5. Where the charge changes

Billing stays the one owner of the price; executors are untouched.

- **Before execution**: when the frame's capability is a fund capability and the account is already at or over today's
  limit, the hold is raised to `1 × multiplier` with the existing `EnsureReservedCapacityAsync` (same pattern as
  `ValuationGaugeBillingPolicy.RequiredCredits`). A user without enough credit gets today's free insufficient-credit
  reply before any work is done.
- **At settlement** (`AiFacadeBillingHook.FinalizeAsync`): after the fixed fund amount is chosen, a new
  `IFundFairUseCharge` port (Billing) returns the ordinal n of this answer today and the plan limit; if n > limit the
  charge is `fixed × multiplier`. The ledger row keeps the normal status (`FundPortfolioAnswered`), and its
  `AuditDescription` says `fund-fair-use: answer 6 of 5 today (Plus), ×3`.
- Counting is one indexed query on `billing_usage_ledger_entries` for the account and the Tehran day, minus refunded
  entries. No new table and no migration (the plan rows are inserted by the admin, or by a seed migration if the owner
  wants the starting numbers shipped).
- Concurrency: two questions sent at the same moment at the boundary may both settle at the normal price. Accepted:
  this is a soft fair-use rule, not a hard quota.
- Failure: if the count query fails, the answer settles at the normal price and a warning metric/log is written (the
  user is never overcharged because of our error).

### 6. Rollout switch (OQ-384)

`Billing:FundFairUse:Mode` = `Off` (default) | `Shadow` | `Enforced`, as environment setting like the other billing
modes.

- **Shadow**: count and log the would-be charge (`fund_fair_use_would_multiply` with plan, ordinal, limit) and show
  nothing to the user. Recommended for 7 days before Enforced, so the owner sees how many users would pass each
  proposed limit before anyone pays more.
- **Enforced**: charge and show the notes below.

### 7. What the user sees (OQ-383)

One short line under the fund answer, web and Telegram:

- Near the limit (the last 2 normal-price answers of the day):
  «امروز ۲ پرسش دیگر در بخش صندوق‌ها با نرخ عادی دارید؛ پس از آن هر پرسش ۳ اعتبار کسر می‌کند.»
- Over the limit:
  «از سقف استفادهٔ منصفانهٔ امروز در بخش صندوق‌ها گذشته‌اید؛ این پاسخ ۳ اعتبار کسر کرد. سقف ساعت ۰۰:۰۰ نو می‌شود.»

The multiplier and limit in the text come from the same policy that charges, never from copied numbers. Max users and
plans without a row see nothing. A counter in the sidebar credit panel is out of scope (backlog).

### 8. Month chips (OQ-385)

The free month-chip endpoint lets a user read other months of a fund card without a chat turn. Proposal: keep it free
and uncounted in v1 (it only reads the card the user already paid for, and it is rate limited), and log per-user chip
calls so Shadow mode shows whether it is abused. Alternative: count chip calls toward the limit.

### 9. Audit trail

- Plan limit changes: existing admin reason + «رویدادهای ممیزی» row.
- Each multiplied charge: ledger `AuditDescription` (visible in the admin usage ledger and conversation log drawer)
  plus a structured log with account, plan, ordinal, limit, multiplier and correlation id.
- Mode and multiplier changes: configuration, logged at startup with the validated values.

## Out Of Scope

Blocking fund questions; per-fund limits; fair use for other sections (shareholders, valuation…); tiered multipliers;
a sidebar counter; changing the 1-credit base price of fund answers.

## Risks

- Users may feel a hidden price rise: mitigated by the near-limit note and Shadow week.
- Production plan credits differ from the seed; limits are set in admin, so no code change is needed to tune them.
- Concurrency gap at the boundary (accepted, §5).

## Open Questions (in `specs/open-questions.md`)

OQ-379 period · OQ-380 per-plan limits and Max · OQ-381 what counts · OQ-382 multiplier · OQ-383 user notes ·
OQ-384 Shadow first · OQ-385 month chips · OQ-386 where limits live (admin plan features vs configuration).
