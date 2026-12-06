# User Story: Fair-Use Limit For Fund Questions («حد استفادهٔ منصفانهٔ بخش صندوق‌ها»)

## Feature Folder

`185-fund-fair-use`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text line only)
Area: Billing · AI · Administration

## Priority

P1

## Complexity

M

## Depends On

179-fund-portfolio-answers, 180-fund-holders-answers, 183-askable-question-catalog (all on `develop`)

## References

- `specs/185-fund-fair-use/design-proposal.md` (Gate A approved 2026-12-05/06, OQ-379–386 as proposed)
- `docs/billing-and-credits-domain.md` (Reservation-Based Charging, Pricing Model)
- `docs/authorization-and-plan-entitlements.md` (plan feature matrix)
- Data model: `BillingDbContext` — `billing_usage_ledger_entries` (`UsageLedgerEntryRow`), `billing_plan_capabilities`
  (`PlanCapabilityRow`), `billing_subscription_plans`
- Code: `AiFacadeBillingHook.FinalizeAsync`, `FundPortfolioBillingPolicy`, `FundHoldersBillingPolicy`,
  `PlanCapabilityService`, `FinancialCopilotWorkflowDefinition` (gauge hold pattern), `TelegramMembershipService.GetTehranDay`,
  `TelegramAssistantResponseRenderer.AppendUsage`, `AskableQuestionCatalogContent`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the owner of Sapio,
I want each plan to get a daily number of fund answers at the normal price, and every fund answer past that number to
cost its normal price × a multiplier,
so that heavy, scraping-like use of the fund section pays its way without blocking anyone.

## Business Context

Fund answers (Feature 179 cards, Feature 180 holders/entered/exited) cost 1 credit each and need no model call, so a
user can read many funds cheaply. A soft daily limit with a higher price beyond it protects the section while it is
still «آزمایشی».

## Scope

- Counting a user's fund answers per Tehran calendar day.
- Per-plan daily limits as a plan feature editable in admin.
- Multiplied charge beyond the limit, raised hold before execution.
- Mode `Off` / `Shadow` / `Enforced`.
- One Persian line under the fund answer (web, phone, Telegram) near and beyond the limit.
- Audit description on multiplied ledger rows; structured logs.

## Out Of Scope

Blocking fund questions; per-fund limits; other sections; tiered multipliers; a sidebar counter; counting month chips;
changing the 1-credit base price; Max limits (Max is exempt) → `specs/backlog.md` where useful.

## Functional Requirements

1. **Counted fund answer** (OQ-381): a `Charge` ledger entry of the account with `CompletionStatus` in
   `FundFairUsePolicy.CountedStatuses` = {`FundPortfolioAnswered`, `FundHoldersAnswered`,
   `GreenValueFundBuyersAnswered` (Feature 184 funds answer, merged to develop 2026-12-06; the major-holders answer keeps
   `GreenValueBuyersAnswered` and is not counted)} on the current Tehran day,
   that has no `Refund` entry pointing to it. Free outcomes, month chips, shareholders and the reverse holder question
   are not counted.
2. **Day** (OQ-379): Tehran calendar day 00:00–24:00 Asia/Tehran, one shared helper with the Telegram free allowance.
3. **Limit** (OQ-380, OQ-386): plan feature `FundQuestions.FairUseDaily`, `Limit` = normal-price answers per day; the
   newest enabled policy version wins; no row or a null `Limit` = no limit. Seed (owner, Gate B 2026-12-06): Free 2, Plus 5, Pro 10; no Max row (Max: unlimited, no deduction).
4. **Multiplier** (OQ-382): `Billing:FundFairUse:Multiplier`, default 3, validated 1 ≤ m ≤ 10 at startup (startup
   fails on an invalid value while Mode ≠ Off).
5. **Ordinal**: the answer being settled is answer n = counted answers today + 1. If n > limit, the answer is over the
   limit.
6. **Hold** (Enforced): before executing a fund capability, when counted answers today ≥ limit, the hold is raised to
   `1 × multiplier`; a short balance ends in today's free insufficient-credit reply with no card.
7. **Charge** (Enforced): an over-limit fund answer settles at `fixed fund credits × multiplier`; the ledger row keeps
   the normal completion status and gets `AuditDescription` `fund-fair-use: answer {n} of {limit} today ({plan}), x{m}`.
8. **Shadow**: nothing changes for the user or the charge; a structured log `FundFairUseWouldMultiply` (account, plan,
   n, limit, multiplier, correlation id) is written for every answer that would be multiplied.
9. **Off**: no counting query and no behaviour change.
10. **Note** (OQ-383, Enforced only): the settled usage carries an optional note shown under the answer.
    - n = limit − 1 or n = limit: «امروز {limit − n} پرسش دیگر در بخش صندوق‌ها با نرخ عادی دارید؛ پس از آن هر پرسش
      {m} اعتبار کسر می‌کند.» (for n = limit the count is 0: «این آخرین پرسش امروز با نرخ عادی بود؛ از این پس هر پرسش
      در بخش صندوق‌ها {m} اعتبار کسر می‌کند.»)
    - n > limit: «از سقف استفادهٔ منصفانهٔ امروز در بخش صندوق‌ها گذشته‌اید؛ این پاسخ {charged} اعتبار کسر کرد. سقف ساعت
      ۰۰:۰۰ به وقت تهران نو می‌شود.»
    Numbers come from the policy that charged; Persian digits. Plans without a limit see nothing.
11. **Failure** (fail open): if counting fails, the answer settles at the normal price, no note, and a warning log and
    counter `fund_fair_use_count_failed` are written.
12. **Month chips** (OQ-385): `GET api/ai/v1/funds/{id}/portfolio` stays free and uncounted; it logs actor and fund at
    Information level so Shadow shows how often it is used.

## Data / Schema

- No new table, no column. `billing_plan_capabilities` rows for `FundQuestions.FairUseDaily` (Free 2, Plus 5, Pro 10,
  policy version `v1`) via `HasData` → one `BillingDbContext` migration `Feature185FundFairUseLimits` (data only).
- Counting query uses the existing index `(CustomerAccountId, OccurredAt)`.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | existing chat endpoints | unchanged | `usage.fundFairUseNote` (string, optional) | new optional field on `UsageAccountingResult`; old clients ignore it |

## AI Query Path (if any)

V2 only. Capabilities `fund_portfolio` and `fund_holders`; executors unchanged. The hold is raised in
`FinancialCopilotWorkflowDefinition` next to the gauge hold; the multiplier is applied in `AiFacadeBillingHook`.

## UI (if any)

- Web `/chat` and phone `/m`: a muted one-line note under the fund card when `usage.fundFairUseNote` is present.
- Telegram: the note on its own line after the existing «اعتبار: … مصرف شد» line.
- Admin «اشتراک و اعتبار» → plan features: `FundQuestions.FairUseDaily` rows appear and are edited with the existing
  form (reason required, audited). No new admin screen.

## Non-Functional Requirements

- One extra indexed `COUNT` per fund turn (only when Mode ≠ Off and the plan has a limit); no outbound call.
- Billing owns the rule (`FinancialCopilot.Billing`); the Application layer sees only a port and the note string.
- Mode and multiplier logged at startup.

## Acceptance Criteria

- [x] AC-1: Mode Off: a Pro user's 11th fund answer of the day costs 1 credit and shows no note.
- [x] AC-2: Mode Enforced, Plus (limit 5): answers 1–3 cost 1 with no note; 4 and 5 cost 1 with the near-limit note;
      6 costs 3 with the over-limit note and its ledger row has the fund-fair-use audit description.
- [x] AC-3: A free outcome (no report, did-you-mean, insufficient credit) and a month chip do not change the count.
- [x] AC-4: A refunded fund answer does not count.
- [x] AC-5: The count resets at 00:00 Tehran (answer at 23:59 and 00:01 Tehran are on different days).
- [x] AC-6: Over the limit with a balance below 3, the user gets the insufficient-credit reply, no card, no charge.
- [x] AC-7: Max (Unlimited, no row) never gets a note and is never multiplied.
- [x] AC-8: Changing Plus's limit in admin to 8 takes effect on the next answer and appears in «رویدادهای ممیزی».
- [x] AC-9: Mode Shadow: charges and replies are unchanged; `FundFairUseWouldMultiply` is logged for answer 6 of Plus.
- [x] AC-10: If the count query throws, the answer costs 1, no note, warning logged.
- [x] AC-11: Telegram shows the note under the usage line; web and phone show it under the fund card.
- [x] AC-12: A test fails if a catalog question in topic `funds` maps to a capability whose answered status is not in
      `FundFairUsePolicy.CountedStatuses`.
- [ ] AC-13 (owner, after release): 7 days of Shadow logs reviewed before switching to Enforced.

## Assumptions

- `FundQuestions.FairUseDaily` is a new capability code, so the seed rows cannot collide with rows edited in production admin.
- The near-limit note shows for the last two normal-price answers (limit − 1 and limit).
