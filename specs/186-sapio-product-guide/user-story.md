# User Story: Sapio Product Guide («راهنمای ساپیو») and Guide-Grounded Answer to Unsupported Questions

## Feature Folder

`186-sapio-product-guide`

## Layers / Area

Layers: backend | frontend | telegram-gateway
Area: AI | Conversations | Telegram

## Priority

P1

## Complexity

M

## Depends On

183-askable-question-catalog (done). Feature 163 symbol-grounded fallback, 173 options guide and 174 option practice
are existing behavior this feature links to; none is changed.

## References

- `specs/186-sapio-product-guide/design-proposal.md` (approved at Gate A on 2026-12-06)
- `specs/186-sapio-product-guide/guide-content.md` (draft hand-written guide text)
- `specs/183-askable-question-catalog/` (`IAskableQuestionCatalog`, `AskableQuestionCatalogContent`)
- `specs/POLICY-V1-FREEZE.md` (V2 path only)
- Code: `FinancialCopilotWorkflowDefinition` (outcome step, `TrySymbolGroundedFallbackOfferAsync`),
  `AiDialogueOutcomePolicy.ComposeSystemMessage`, `ChatCapabilityAvailability.MessageForReasonCode`,
  `SymbolGroundedFallbackEligibility` (pattern), `IAiModelExecutionService`, `AiFacadeBillingHook.FinalizeAsync`,
  `AdminConversationLogQueryRules`, `TelegramAiAssistantAdapter.HandleCommandAsync`,
  frontend `lib/market-guide/catalog.ts`, `components/app/chat-header.tsx`, `components/app/account-menu.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who does not know where a feature is or whether it exists,
I want to ask in my own words and get a short, correct answer that names the page or the question to ask,
and I want one guide page that lists what Sapio can do and how to use it,
so that I do not get a generic "I cannot answer" for things Sapio already does.

## Business Context

On 2026-12-06 a user asked «برای آپشن کدوم قسمت از ساپیو بایستی برم؟» and got the generic `Unsupported` text, although
options are covered by chat analysis, `/option-practice` and `/options-guide`. Users lose trust when the product does
not know its own features.

## Scope

- Guide document built by the backend: generated question part (Feature 183 catalog) + hand-written sections.
- `GET /api/ai/v1/guide` (public).
- Public guide page `/guide` «راهنمای ساپیو» (web and phone layout) with entry points in the chat header menu, account
  menu and Telegram `/help`.
- Guide answer on the generic `Unsupported` reply, after Feature 163, on web, phone and Telegram; free; daily cap.
- Admin conversation log marker for guide-answered turns.

## Out Of Scope

- Any change to routing, intent rules, the LLM intent detector or capability answers.
- Admin editing of guide content (OQ-389: text in code).
- English guide page (the guide answer replies in Persian only; English turns keep today's reply).
- Changing `/market-guide` or `/options-guide` content.

## Functional Requirements

1. **Guide document.** `ProductGuideDocument` returns, for a moment in time: the hand-written sections (id, title,
   path, audience, what-for, steps, not-supported items) and the currently listed catalog topics and questions.
   A section's path must be one of a known route list; a test fails otherwise.
2. **Endpoint.** `GET /api/ai/v1/guide` returns the document as JSON; anonymous; response cached 5 minutes; no user data.
3. **Guide page.** `/guide` renders the document: sections as cards (what, where with a link, how-to steps), the
   «چه بپرسم؟» topics with questions that open chat with the question filled in, and a «هنوز پشتیبانی نمی‌شود» block.
   Public (no login). Loading, error (retry) and empty states.
4. **Entry points.** «راهنمای ساپیو» in the chat header menu and the account menu; one line with the absolute guide URL
   in the Telegram `/start` and `/help` texts.
5. **Eligibility (pure).** `ProductGuideFallbackEligibility.IneligibleReason` returns null only when: switch on; outcome
   `Unsupported`; `ChatCapabilityAvailability.MessageForReasonCode(reason, persian: true)` is null; no Feature 163
   offer attached this turn; not report discussion; no suggested action, insight event or alert context; reply
   language Persian; message length ≤ `MaxQuestionLength`; user under `DailyLimitPerUser` for the Tehran day.
   Each exclusion returns its own reason code.
6. **Model call.** Workload `ExplanationGeneration`, model from `ProductGuide:Model` (default `gpt-6-luna`), low
   reasoning effort, output ≤ 600 tokens, timeout `TimeoutSeconds` (default 6), no retry, no web search. Structured
   output `{ disposition: Answered|NotSupported|NotAboutSapio, answer (≤ 1200 chars), pagePaths[] (≤ 3) }`.
   `pagePaths` not in the document are dropped. Prompt forbids advice, market data and features not in the document.
7. **Reply.** Answered/NotSupported: the model's answer, then «راهنمای کامل: <guide URL>». NotAboutSapio: today's fixed
   text, then the model's pointer to the closest supported question when present, then the guide link. Any failure:
   today's fixed text plus the guide link. One follow-up action «باز کردن راهنمای ساپیو».
8. **No change elsewhere.** The turn's `DialogueOutcome`, reason code, billing completion status and charge, Feature 155
   missing-answer record, outcome telemetry and admin log status are identical with the switch on or off. The guide
   model call is recorded under operation `ProductGuide.Answer` and never added to the user's charge, also in
   `UsageBasedCredits` mode.
9. **Daily cap.** Counted per user per Tehran day from guide-answered turns; above the cap the reply is today's fixed
   text plus the guide link (no model call).
10. **Observability.** One structured log line per eligible turn: disposition, latency, model, failure reason,
    correlation id; no user identity, question text only as in existing routing logs. Admin conversation log shows
    `guide_answer` for those turns.
11. **Switch.** `ProductGuide:Enabled` default false; off = byte-identical reply to today's for every turn.

## Data / Schema

No new table. The daily count reads existing conversation message records (assistant messages with the guide marker
stored in the existing message metadata). If the metadata cannot carry the marker without a schema change, the count
falls back to an in-memory per-user counter (Redis is not required) — decided in task 2.4 and reported.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/ai/v1/guide` | none | `{ version, sections[], topics[], notSupported[] }` | Anonymous, cached 5 min |

## AI Query Path

V2 only. No new capability; the step runs in the outcome stage of `FinancialCopilotWorkflowDefinition`, after
`TrySymbolGroundedFallbackOfferAsync`. Outcome stays `Unsupported`.

## Acceptance Criteria

- AC-1 With the switch off, every existing workflow test passes unchanged and the reply text of an `Unsupported` turn
  equals today's text.
- AC-2 With the switch on, «برای آپشن کدوم قسمت از ساپیو بایستی برم؟» (fake model) gets a reply that names
  «تمرین اختیار معامله» or `/option-practice` and ends with the guide link.
- AC-3 Each eligibility exclusion in requirement 5 has a test that proves no model call and today's reply.
- AC-4 A turn with a Feature 163 offer keeps its offer and gets no guide answer.
- AC-5 Model timeout, failure, invalid JSON and an unknown page path each produce the documented fallback reply.
- AC-6 The billing charge and completion status of an `Unsupported` turn are identical with the switch on and off,
  including `UsageBasedCredits` mode.
- AC-7 The 21st eligible turn of a user in one Tehran day makes no model call.
- AC-8 `/guide` renders sections, topics and the not-supported block from the endpoint; a question link opens chat with
  that question; the page works logged out and on a phone width.
- AC-9 Every section path in the document is a real frontend route (test).
- AC-10 Telegram `/help` contains the absolute guide URL; a Telegram `Unsupported` turn gets the guide answer as text.
- AC-11 (production check by the owner after enabling) The original options question and five other product
  questions get a correct answer; owner reviews `guide_answer` turns in the admin log for a few days.

## Assumptions

- Telegram plain messages and `/ask` use the same V2 workflow (confirmed by the `telegram:` channel tag in the outcome
  step).
- The public base URL setting used by `OptionAnswers:GuideUrl` is available for an absolute guide link; if not, a new
  `ProductGuide:GuideUrl` setting is added.
- `gpt-6-luna` is the cheap model in use today; the model is configuration, not code.
