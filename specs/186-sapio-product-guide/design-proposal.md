# Design Proposal: Sapio Product Guide («راهنمای ساپیو») and Guide-Grounded Answer to Unsupported Questions

Status: Gate A: Approved by Kamran on 2026-12-06 (decision card «تأیید با پیشنهادها»: OQ-387–OQ-390 as proposed)

## Feature Folder

`186-sapio-product-guide`

## Layers / Area

Layers: backend · frontend · telegram-gateway (text only, no gateway code change expected)
Area: AI · Conversations · cross-cutting

## Priority / Complexity

P1 · M

## Depends On

- 183-askable-question-catalog (`IAskableQuestionCatalog`: the listed, currently available questions per topic)
- 163 symbol-grounded fallback (`SymbolGroundedFallbackHandler.TryOfferAsync`): runs first and keeps priority
- 173 options guide (`/options-guide`), market guide (`/market-guide`), 174 option practice (`/option-practice`)

## Problem

A user asked «برای آپشن کدوم قسمت از ساپیو بایستی برم؟». No rule matched, the turn ended `Unsupported` with reason
`CapabilityNotRecognized`, and the user got the fixed text of `AiDialogueOutcomePolicy.ComposePersian`:
«این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم. می‌توانم نمادها را با معیارهای مالی فیلتر کنم، …».

The answer was wrong: Sapio supports options in three places (chat option analysis of Features 170/171/172,
«تمرین اختیار معامله» at `/option-practice`, «راهنما و آموزش اختیار معامله» at `/options-guide`). The product cannot
answer questions about itself ("where is X", "how do I Y", "do you support Z"), and the fixed text lists four
capabilities out of more than twenty.

Discovery (2026-12-06):

- `AssistantHelpIntentRules` (Feature 121) only matches exact whole-message phrases («چه کارهایی بلدی؟», «راهنما»).
  Any other wording about the product falls through to `Unsupported`.
- `/market-guide` («راهنمای تحلیل و رصد بازار») is a static example gallery in `lib/market-guide/catalog.ts`. It has no
  funds, major shareholders or green-valuation sections, and nothing about account, credit, alerts or Telegram setup.
- Detecting up front that a message is about Sapio itself is hard and risky: «آپشن فولاد» and «آپشن کجای ساپیوه؟»
  share words, and a wrong early route would steal real financial questions.

## Goals

1. One guide document that says what Sapio can do, where each thing is, and how to use it, in plain Persian for
   non-expert users, including an explicit "not supported" list.
2. A public guide page that renders that document.
3. When a chat question ends with the generic `Unsupported` reply, a fast, cheap model answers it from the guide
   document only, names the page or the question to ask, links the guide page, and says plainly when something is
   not supported. Free for the user. Same behavior on web, phone and Telegram.
4. **No existing path changes behavior** (owner's requirement, 2026-12-06): routing, capability answers, Feature 163
   offers, fixed availability replies, billing, Feature 155 counting and admin logs stay exactly as they are.

## Out of Scope

- Changing intent detection, `AssistantHelpIntentRules`, the LLM intent detector or any capability's rules.
- Answering financial questions from the guide (the model may only point to where and how to ask).
- Replacing `/market-guide` or `/options-guide`; the guide page links to them.
- Admin editing of the guide content (content ships with the code; see OQ-389).

## Design

### 1. Where the help answer runs (the only touch point on the chat path)

The guide answer is a last step on the non-answer path, after everything that runs today:

```
routing → capability → outcome → Feature 163 offer (unchanged)
                                   └─ no offer AND eligible → guide answer replaces the reply TEXT only
```

Eligibility is one pure rule, `ProductGuideFallbackEligibility.IneligibleReason(turn)`, modelled on
`SymbolGroundedFallbackEligibility`. A turn is eligible only when all hold:

- `Options.Enabled` is true (kill switch, default **false** on first deploy; see Rollout).
- Outcome is `Unsupported` and `ChatCapabilityAvailability.MessageForReasonCode(reason)` is null, i.e. the reply would be
  the generic fixed text. Every fixed availability reply (technical analysis, provider policy, valuation advice …)
  keeps its text.
- Feature 163 did not attach an analysis offer to this turn.
- Not a report-discussion turn, not a structured action (suggested action, insight event, alert), not a new-chat
  creation turn.
- The message is at most `MaxQuestionLength` characters (default 300).
- The user's daily guide-answer count is below `DailyLimitPerUser` (default 20; abuse guard, not a billing limit).

The step changes **only the reply text** (and adds one follow-up action «باز کردن راهنمای ساپیو»). The turn's
`DialogueOutcome`, reason code, billing completion status, Feature 155 missing-answer counting, outcome telemetry and
admin conversation log status stay `Unsupported` / `CapabilityNotRecognized`. The admin log gets one extra marker
(`guide_answer=true`) so the owner can see which unsupported questions got a guide answer.

Failure semantics (Release It): any model failure, timeout (default 6 s), invalid structured output or empty answer
→ the reply is today's fixed text plus one line with the guide link. The step never throws into the workflow
(`try/catch` with a logged reason, as `TrySymbolGroundedFallbackOfferAsync` does).

### 2. The model call

- New Application port `IProductGuideAnswerModel`, implemented with `IAiModelExecutionService`
  (`AiWorkloadKind.ExplanationGeneration`), a dedicated `ProductGuide:Model` selection (default: the configured cheap
  model, today `gpt-6-luna`, low reasoning effort, max output ~600 tokens), no web search, no retry.
- Structured output: `{ disposition: Answered | NotSupported | NotAboutSapio, answer, pagePaths[] }`.
  - `pagePaths` must be paths that exist in the guide document; unknown paths are dropped (validate external output).
  - `NotAboutSapio` (e.g. a financial question Sapio cannot answer) → the generic text plus the guide link and, when the
    model named one, the closest supported question from the catalog.
- System prompt: answer only from the guide document; Persian; short (≤ 6 lines); never give investment advice or
  market data; if the document does not say Sapio has it, answer that it is not supported yet.
- Free: the call's usage is recorded for cost monitoring under a separate operation code
  (`ProductGuide.Answer`) and is **excluded** from user credit charging, including `UsageBasedCredits` mode. A test
  proves the turn's charge is identical with the step on and off.

### 3. The guide document (one owner)

A backend Application component `ProductGuideDocument` builds the document from two parts:

1. **"What can I ask" (generated):** topics and sample questions from `IAskableQuestionCatalog` (Feature 183), only
   entries that are currently available. No second hand-written question list.
2. **"Where is it and how do I use it" (hand-written, versioned in code):** one record per page or task:
   id, title, path, who can see it (public / signed-in / plan), one-paragraph "what it is for", 2–4 steps
   "how to use it", and an explicit **not supported** list (e.g. technical analysis signals, buy/sell
   recommendations, live order placement). Initial sections:
   chat (`/chat`, `/m`), «چه بپرسم؟» catalog, watchlist and event feed (`/followed-symbols`), disclosures
   (`/disclosures`), alerts (`/alerts`), messages, Telegram (`/telegram-link`, `/ask`), credit and plans (`/top-up`),
   profile, options (chat analysis + `/option-practice` + `/options-guide`), market guide (`/market-guide`), funds and
   major shareholders (chat questions), deep analysis offer, support request, release notes (`/releases`).

The document is exposed by `GET /api/ai/v1/guide` (public, cached 5 minutes) for the frontend page, and passed as
text to the model. A consistency test fails when a hand-written section points to a frontend route that does not
exist, or when a capability in the catalog has no guide topic.

### 4. Guide page

- New public route `/guide` («راهنمای ساپیو»), and `/m/guide` style on phone (same component, phone layout).
- Content: search-free, two levels (topic → card), each card with what/where/how, a button that opens the page or asks
  the sample question in chat. "Not supported yet" section at the end.
- Entry points: chat header menu (next to «راهنمای بازار»), account menu, the `/start` and `/help` Telegram texts, and
  the link inside guide answers.
- Absolute link in Telegram replies from the configured public base URL (same setting `OptionAnswers:GuideUrl` uses).

### 5. Telegram

Telegram `/ask` and plain messages already go through the same V2 workflow, so the guide answer appears there with no
gateway change. The reply uses plain text with an absolute link. The `/help` text gains one line pointing to the guide.

## Rollout and Rollback

- Config `ProductGuide:Enabled` (default false), `ProductGuide:Model`, `TimeoutSeconds`, `DailyLimitPerUser`,
  `MaxQuestionLength`.
- Step 1: ship the page and endpoint with the answer switch off. Step 2: turn on in prod; watch the admin
  conversation log for `guide_answer=true` turns for a few days. Rollback = set `Enabled=false`; the reply returns to
  today's fixed text with no deploy.
- CHANGELOG (Persian) line for the guide page on release, and for the chat answer when it is turned on.

## Alternatives Considered

- **Early "product help" capability in the LLM intent detector (Feature 178).** Rejected for now: changes routing of
  existing questions (owner's no-regression requirement) and risks stealing real questions.
- **Keyword list (ساپیو، صفحه، منو، کجا …).** Brittle; not used for routing. It may later become an extra signal only.
- **Hand-written guide only.** Rejected: drifts from the catalog the way the three old lists did before Feature 183.

## Risks

| Risk | Mitigation |
|---|---|
| Model invents a page or feature | Answer only from the document; paths validated against the document; "not supported" default. |
| Hidden regression on existing paths | Runs only after Feature 163 on generic `Unsupported`; outcome/billing/telemetry untouched; switch off by default; tests for each eligibility exclusion and for unchanged charge. |
| Extra latency on unsupported turns | Cheap model, 6 s timeout, fixed-text fallback. |
| Cost abuse (free answers) | Daily per-user cap; question length cap; cost recorded per operation. |
| Guide drifts from product | Generated question part; route/topic consistency test. |

## Open Questions (also in `specs/open-questions.md`)

- **OQ-387** Guide page route and name: new `/guide` «راهنمای ساپیو» (proposal), or extend `/market-guide`.
- **OQ-388** Daily per-user cap for free guide answers. Proposal: 20, same for every plan.
- **OQ-389** Content owner: guide text in code, changed by PR (proposal), or admin-editable later.
- **OQ-390** Should the guide answer also run for `NotAboutSapio` financial questions (suggest the closest supported
  question), or only for questions about Sapio itself? Proposal: both, as described in §2.

## Answered by the owner (2026-12-06, thread «Prepare Sapio features list and user guide»)

- Guide answers are free. Model: cheap and fast. Same on Telegram. A separate guide page, linked from unsupported
  replies. The feature must not break or change any existing path.
