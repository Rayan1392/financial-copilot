# Billing and Credits Domain

## Decision

Create a dedicated bounded context/module:

```text
FinancialCopilot.Billing
```

This is initially part of the modular monolith and not a separately deployed microservice. Its domain model, interfaces, ledger, reservation flow, and pricing engine are isolated from AI orchestration. The module can be extracted later without redesigning charging contracts.

## Why Billing Is Separate

AI execution has variable cost, retries, provider failures, partial work, refunds, disputes, invoice requirements, and multiple customer models. An AI orchestrator may request billable work, but it must not own balance mutation or pricing calculations.

## Unified Customer Model

| Concept | Responsibility |
| --- | --- |
| `CustomerAccount` | Billable legal or individual customer responsible for payment. |
| `Actor` | Authenticated caller performing a request. |
| `Tenant` | Logical isolation boundary for policies, credentials, data, and reporting. |
| `Wallet` | Materialized available-balance snapshot for reads. |
| `UsageLedger` | Immutable source of accounting truth for AI usage. |
| `SubscriptionPlan` | Entitlements, included usage, limits, and presentation rules. |
| `CreditLine` | Explicit approved overdraft exposure for eligible organizations. |
| `InvoiceAccount` | Settlement profile, invoice cycle, taxation, and payment terms. |
| `UsageReservation` | Temporary authorized capacity held before AI execution. |

```text
Actor executes work
-> CustomerAccount is resolved
-> CustomerAccount is charged
```

## Accounting Principle

```text
Wallet balance is not the source of truth.
Immutable UsageLedger and financial transaction ledger are the source of truth.
```

Wallet state is a materialized projection used for performant entitlement and balance reads. It must be rebuildable from ledger records. Every reservation, commit, release, refund, adjustment, invoice attribution, and payment reconciliation is idempotent and auditable.

Manual usage-credit adjustments are administrator-authorized, tenant-scoped ledger entries with required audit reason and idempotency key. They are separate from currency-denominated payment or invoice-settlement transactions; currency is never converted into credits without an explicit future settlement policy.

## Customer Types

### SaaS Organization

Examples include TahlilAPP, financial platforms, brokerages, and investment firms.

- The organization is billed; its end users are not FinancialCopilot wallet holders by default.
- Authentication uses isolated API keys or OAuth client credentials.
- Usage is metered per tenant, API client, operation, and optional partner-scoped `externalUserId`.
- `externalUserId` enables analytics, abuse detection, partner reports, rate limiting, and optional sub-quotas without debiting an end-user wallet.

Supported billing modes:

| Mode | Behavior |
| --- | --- |
| `Prepaid` | Usage spends prepaid available capacity. |
| `Postpaid` | Usage is accumulated for invoicing under approved payment terms. |
| `Hybrid` | Prepaid capacity is used first, followed by an explicitly approved credit line. |

Recommended initial organization policy:

```text
Prepaid Wallet + Approved Credit Line

Available Spending Capacity =
Wallet Balance + Credit Line - Reserved Amount
```

Unlimited negative balance is prohibited. A configured warning threshold and hard stop apply when approved spending capacity is exhausted.

### Direct Consumer

Direct consumers are users registered through the FinancialCopilot web or mobile product.

- FinancialCopilot manages subscription, wallet, top-up, payment gateway, usage history, and credit consumption.
- Included plan allowances or prepaid wallet balance authorize execution.
- Default policy is no overdraft: no available allowance means no billable execution.

## Pricing Model

Do not use a permanent `1 query = 1 credit` rule. Use operation-based pricing through versioned policy.

| Example operation | Illustrative displayed credits |
| --- | ---: |
| Simple scanner query | 1 |
| Cached response | 0.2 |
| Financial comparison | 3 |
| Deep research | 15 |
| Codal analysis | 8 |
| AI summarization | 4 |

These numbers are configuration examples, not fixed domain invariants.

Internal pricing abstractions:

```text
UsageUnit
ComputeCost
OperationCost
ProviderCost
PricingPolicy
```

The backend can account for different LLM providers, local models, caching, embeddings, retrieval/vector search, and background AI work while exposing understandable credits and remaining balance to users.

AI model integrations are defined by `014-ai-model-provider-abstraction`. Billing consumes normalized execution facts from cloud adapters such as OpenAI or Anthropic/Claude, a future contract-defined Abravran adapter, or local runtimes such as Ollama; Billing does not reference their SDKs or assume equivalent provider-reported cost data.

## Fund Fair Use (Feature 185)

Each plan gets a daily number of fund answers at the normal price; every further fund answer that Tehran day costs its
normal price × a multiplier. Nothing is blocked.

- Counted: charged, not-refunded ledger entries with status `FundPortfolioAnswered`, `FundHoldersAnswered` or
  `GreenValueFundBuyersAnswered` (Feature 184 funds answer) (`FundFairUsePolicy.CountedStatuses`). Free outcomes, the free month chips inside a fund card and shareholder answers
  are not counted.
- Day: Tehran calendar day (`TehranCalendarDay`), the same boundary as the Telegram free daily allowance.
- Limits: plan feature `FundQuestions.FairUseDaily` (`billing_plan_capabilities.Limit`), seeded Free 2, Plus 5, Pro 10;
  Max has no row (Unlimited). Edited in admin «اشتراک و اعتبار» with a reason, recorded in «رویدادهای ممیزی».
- Multiplier and switch: `Billing:FundFairUse:Mode` (`Off` default, `Shadow` logs `FundFairUseWouldMultiply` only,
  `Enforced` charges) and `Billing:FundFairUse:Multiplier` (default 3, 1–10); compose variables `FUND_FAIR_USE_MODE`,
  `FUND_FAIR_USE_MULTIPLIER`.
- Enforced: past the limit the hold is raised to the multiplied price before the fund turn runs (short balance → the
  free insufficient-credit reply); the ledger row keeps its status and gets `AuditDescription`
  `fund-fair-use: answer n of limit today (plan), xm`; the answer carries `usage.fundFairUseNote` (web, phone, Telegram).
- A failed count settles at the normal price (warning log, counter `fund_fair_use_count_failed`).

## Filter Answers In Pages (Feature 210)

Filter answers in the web chat (F116 sales growth, P/E-P/S scanner, F204 expression screen, F199 technical and valuation
screens) show ten rows; «X نماد بعدی (۲ اعتبار)» opens the next ten.

- First page (OQ-558): every list with rows costs 2 credits (`ScreenListAnswered` for a plain scanner list, held before
  the read; market and technical screens keep their own 2 / 3); an empty list is free.
- Further pages: `POST /api/ai/v1/conversations/{conversationId}/messages/{messageId}/screen-pages` with an
  `idempotencyKey`. Operation `AiQuery.Scanner`, hold raised to 2, settled with status `ScreenPageOpened` (2 credits).
  No new message, no model call, no new run: the rows come from the answer's stored payload (at most
  `ScreenPagingPolicy.MaxRows` = 100). A repeated key returns the same rows with one charge; a concurrent open gets 409
  and its hold is released; 402 insufficient credit, 410 after 7 days, 404 for another actor's answer.
- Paging state: `ScreenResultSnapshots` (ConversationDbContext) keeps pages opened per assistant message; a reload
  shows the opened rows without a charge. Telegram lists are unchanged (OQ-560).

## Telegram Channel Gift (change 088, 2026-12-06)

- Members of the required Telegram channel get a welcome gift (10 credits once per Telegram account) and a monthly gift
  (5 credits per Persian month while a member); it replaced the Telegram daily free allowance.
- A gift is a ledger `Adjustment` with `AllocationSource = TelegramChannelGift`, recorded in
  `billing_telegram_channel_gift_grants` (unique per Telegram account, kind and period). It is ordinary non-expiring
  wallet credit: subscription period and top-up expiry never remove it. Details:
  [telegram-channel-membership-and-free-entitlement.md](telegram-channel-membership-and-free-entitlement.md).

## Reservation-Based Charging

```text
Authenticate Actor
-> Resolve CustomerAccount and Tenant
-> Require role-derived permission claim at the API/application boundary
-> Resolve active SubscriptionPlan capability and quota
-> Resolve Pricing Policy
-> Estimate and Reserve Spending Capacity
-> Execute Microsoft Agent Framework Workflow
-> Calculate Actual Billable Usage
-> Commit or Release UsageReservation
-> Append UsageLedger Entry and Update Wallet Projection
-> Return Usage Metadata
```

Permission authorization and Billing entitlement are separate checks. ASP.NET Core
authorization determines whether an actor may attempt a capability. Billing then resolves the
active plan capability, requested quota, pricing policy, and reservable capacity. JWT claims
must not carry mutable plan limits or wallet balances. See
[authorization-and-plan-entitlements.md](./authorization-and-plan-entitlements.md).

Execution outcomes must have defined policies:

| Outcome | Required treatment |
| --- | --- |
| Successful operation | Commit actual usage and release unused reservation. |
| Cached operation | Commit policy-defined cached cost. |
| Validation/clarification before billable work | Commit a policy-calculated zero/minimal usage entry and release unused held capacity. |
| Provider/backend failure | Commit a recorded zero/partial usage outcome according to policy and release unused held capacity. |
| Timeout or cancellation | Apply explicit completion/partial-work policy and record outcome. |
| Retry or duplicate request | Enforce idempotency; do not double charge. |

The persistence implementation applies a reservation hold and wallet-reserved amount together. Facade finalization applies reservation commit status, a usage-ledger entry, and the wallet debit or release of unused held capacity in one persistence operation. A configured zero-charge outcome is still represented by an immutable zero-credit usage entry so each executed facade workflow is auditable. These contracts are exposed through deterministic `ICreditReservationService` and `IUsageFinalizationService` boundaries.

The worker schedules Billing maintenance to expire abandoned reservation holds. It also processes pending Billing outbox records when an `IBillingOutboxDispatcher` transport is registered; without a configured external transport, durable outbox records remain pending rather than being treated as delivered.

## AI Orchestration Boundary

`POST /api/ai/v1/query` remains the only frontend chat-query endpoint. Microsoft Agent Framework coordinates AI capabilities, but Billing controls charges through deterministic Application services.

```text
AI Query Facade
-> Billing Entitlement / Reservation Workflow Executor
-> Intent Detection and Routed AI Tool Workflow
-> Actual-Cost Calculation Workflow Executor
-> Billing Commit / Release Workflow Executor
-> Assistant Message + Usage Metadata Response
```

Recommended interfaces:

```csharp
IBillableAccountResolver
IWalletService
IUsageAccountingService
ICreditReservationService
IUsageChargeCalculator
IPricingPolicyProvider
IInvoiceService
IEntitlementService
IPaymentGatewayService
IBillingReportService
IPartnerAccountService
IApiUsageReportService
ICreditLinePolicyService
ISubscriptionService
ITopUpService
IPaymentReconciliationService
```

The LLM cannot reserve credits, calculate charges, debit balances, approve overdrafts, issue refunds, or alter returned usage metadata.

## Response Metadata

The facade returns billing data calculated by the Billing module:

```json
{
  "operationCode": "AiQuery.Scanner",
  "completionStatus": "Completed",
  "creditsCharged": 2.4,
  "remainingSpendingCapacity": 183.5,
  "pricingPolicyVersion": "v1",
  "cached": false
}
```

Confidence score is calculated by the explainability policy, not Billing, but may appear alongside usage metadata in the assistant response.

## Infrastructure Guidance

- PostgreSQL persists immutable ledgers, reservations, wallet projections, accounts, plans, credit lines, invoice/payment records, and audit linkage.
- Redis supports short-lived reservation coordination, distributed locks, rate limits, query cache, AI session/stream state, and conversation-context cache. Redis is not the accounting source of truth.
- RabbitMQ supports settlement processing, invoicing, reconciliation, data ingestion, metric recalculation, Codal parsing, summarization, cache warming, and other asynchronous work.
- PostgreSQL plus appropriate indexing is sufficient for Phase 1 scanner data and billing records.
- Add Elasticsearch and vector storage later for large-scale textual/research retrieval, Persian full-text requirements, semantic or hybrid search, not for core billing correctness.
