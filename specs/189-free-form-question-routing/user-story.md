# User Story: Free-Form Questions Reach Gate-Routed Answers («فهم پرسش‌های آزاد»)

## Feature Folder

`189-free-form-question-routing`

## Layers / Area

Layers: backend
Area: AI · cross-cutting

## Priority

P1

## Complexity

M

## Depends On

178-chat-question-understanding (slice 2 rewrite), 184-green-valuation-buyers

## References

- `specs/189-free-form-question-routing/design-proposal.md` (approved at Gate A, 2026-12-07)
- `specs/178-chat-question-understanding/slice-2-question-understanding/` (rewrite, validator, notice «پرسش را این‌طور فهمیدم»)
- `docs/architecture.md` (dialogue gate order, `GateRoutedOnly`, follow-up pipeline)
- Code: `ConversationalCapabilityContracts.cs` (`CapabilityDefinition`, `GetEnabled`), `ConversationTaskStateContracts.cs`
  (`ConversationDialogueGate.PrepareAsync`, `SecondAttemptApplies`, `TryRewriteQuestionAsync`),
  `QuestionUnderstanding/QuestionUnderstandingContracts.cs` (`CapabilityPromptSection`, `LlmQuestionRewriteProvider`,
  `QuestionRewriteValidator`), `ChatCapabilityAvailability.cs`, `FollowUps/FollowUpSuggestionPipeline.cs`
- Data model: none touched.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask in my own words («بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟»),
so that I get the answer Sapio already has («کدام سهامداران عمده سهام سه‌سبز خریدند؟») without knowing its fixed wording.

## Business Context

Since Feature 179, every new answer (fund portfolio, major-shareholder holdings, green-value buyers, fund categories,
option answers, production, valuation gauges, symbol card) is `GateRoutedOnly`: reachable only by its fixed wordings.
`GateRoutedOnly` also hides it from the model's prompts, including the Feature 178 rewrite prompt that exists exactly to
turn a not-understood question into a canonical wording. Users who come from Instagram posts or the guide paraphrase
the questions and get an unsupported reply or a «which share?» question. The owner's goal: users talk to Sapio, not
recite questions.

## Scope

- The rewrite prompt lists every gate-routed answer that is offered to rewrites and available now (its switches on),
  with its canonical Persian wording and meaning words.
- Meaning words (Persian aliases) for each such answer, kept on its capability definition.
- The rewrite also runs when the model's choice needs a share and the question names none.
- A follow-up suggestion between the two green-value answers (OQ-397).
- A paraphrase set with a deterministic test (fake model) and an opt-in live-model evaluation that reports a hit rate.

## Out Of Scope

- Letting the interpretation model choose or execute gate-routed capabilities directly (design alternative B).
- Changes to any fixed rule's wordings or order. («بزرگان بازار» is not added to the F184 rules.)
- Admin chat-history filter for "rewrite tried, not answered" (OQ-398 → `specs/backlog.md`).
- Telegram-specific work: Telegram uses the same gate, so it gets the change with no extra code.

## Functional Requirements

1. **Rewrite targets.** `CapabilityDefinition` gets `RewriteHints` (Persian meaning words); `IsRewriteTarget` is true
   when a gate-routed definition has them (one owner instead of a separate flag). It is true for gate-routed
   answers that a paraphrase may be rewritten into: symbol card, valuation gauges, option comparison, option contract
   analysis, option volatility, option scenario, option screen, production-sales trend, fund portfolio, shareholder
   holdings, green-value fund buyers, green-value major-holder buyers, fund category list. False for assistant help and
   unavailable topic (a rewrite must never move a question into a greeting or a refusal).
2. **Rewrite prompt.** `LlmQuestionRewriteProvider.SystemPrompt` adds a second section after the existing one:
   "Answers with a fixed wording: rewrite into this wording exactly, putting the user's share, fund or holder in place
   of the example's". One line per available rewrite target: code, Persian meaning words, «Persian example». The
   interpretation (hybrid) prompt and `GetEnabled()` are unchanged.
3. **Availability.** The gate passes the codes of rewrite targets that are available now
   (`IChatCapabilityAvailability.EvaluateForV2(route, code)`) in `QuestionRewriteRequest`. A target whose switch is off is
   not listed, so a paraphrase never reaches a hidden answer.
4. **Fixed rules decide.** The rewritten question goes through the gate again exactly as today (second attempt). Only a
   gate-routed answer's own fixed rules can accept it. The validator's rules (no symbol added or dropped, confidence
   ≥ `RewriteMinimumConfidence`, ≤ 200 characters, one call, 4 s) are unchanged.
5. **Round-trip invariant.** For every rewrite target, its Persian example, sent through the gate with its switch on,
   routes to that capability. A unit test enforces it, so a target whose example the rules do not accept fails the build.
6. **Missing share.** `SecondAttemptApplies` is also true when the detected capability has a required `symbol` slot and
   the entity result is `Missing` (the question names no share). Today that turn ends in "which share?". If the rewrite
   is discarded or returns the question unchanged, the turn ends as today.
6a. **Screener questions (OQ-400, owner 2026-12-07).** Any «کدام سهام …» question is read as the stock screener
   (`stock_screening`), which counts as understood, so the owner's question never reached the rewrite. A screener turn
   also gets one rewrite, but the rewrite is kept only when one of the offered gate-routed answers takes it by its fixed
   rules; otherwise nothing is written and the screener answers exactly as before (outcome
   `discarded:not_a_rewrite_target`). Cost: one rewrite call per screener turn (4 s limit).
7. **Prompt instruction for the missing-share case.** The rewrite prompt says: if the question needs a share and names
   none, and no fixed-wording answer without a share fits, return the question unchanged with confidence 0.
8. **Notice.** The existing notice «پرسش را این‌طور فهمیدم: «…»» is shown on the answer (F178, unchanged), so the user
   sees how «ارزان» was read.
9. **Ambiguous «بزرگان بازار» (OQ-397).** Meaning words for «بزرگان بازار / سهامداران بزرگ / نهنگ‌ها» go on the
   major-holder answer only. A follow-up provider adds to each answered green-value card the other green-value question
   («کدام صندوق‌ها سهام سه‌سبز خریدند؟» on the holders card, and the holders question on the funds card) when that other
   answer is available.
10. **Prompt budget.** The rewrite prompt has its own budget `CapabilityPromptSection.RewriteTokenBudget` (measured,
    proposed 2,800 estimated tokens) with a test; the interpretation budget (1,600) is unchanged.
11. **Telemetry.** The existing "Question rewrite" log line gets `RewriteTargetsOffered` (count) and
    `SecondAttemptReason` (`not_understood` | `missing_share` | `screener`). No user text beyond what is logged today.

### Meaning words (OQ-399, draft for owner review)

| Answer | Meaning words (fa) |
|---|---|
| green-value major-holder buyers | بزرگان بازار · سهامداران بزرگ · نهنگ‌ها · سهام ارزان یا ارزنده یا زیر ارزش که خریدند |
| green-value fund buyers | صندوق‌ها چه سهم ارزانی خریدند · سهام ارزنده یا زیر ارزش در خرید صندوق‌ها |
| valuation gauges | ارزان است یا گران · ارزنده است؟ · P/E و P/S و قیمت تعادلی یک سهم |
| symbol card | وضعیت یک نماد · خلاصهٔ سهم |
| fund portfolio | سبد صندوق · صندوق X چه سهم‌هایی دارد |
| shareholder holdings | X سهامدار چه شرکت‌هایی است · سهم‌های یک سهامدار |
| fund category list | صندوق‌های طلا / اهرمی / درآمد ثابت / سهامی |
| production-sales trend | مقدار تولید · تولید ماهانه |
| option comparison | آپشن خرید · کال · اختیار خرید یک سهم |
| option contract analysis | دلتا و یونانی‌های یک قرارداد |
| option volatility | نوسان‌پذیری · IV |
| option scenario | سود و زیان در سررسید · اگر قیمت به X برسد |
| option screen | فیلتر یا غربال آپشن‌ها |

«ارزان» appears for both valuation gauges and green-value buyers: with a share named and no buyer word it is the gauges
question; with a buyer word («خریدند», «بزرگان», «صندوق‌ها») and no share it is a green-value question. The prompt
states this.

## Data / Schema

None.

## API (if any)

None changed.

## AI Query Path (if any)

V2 only. Same gate, same second attempt (one rewrite call), same capabilities and executors. No new model call on turns
that are understood today. Outcome when the rewrite fails: unchanged (unsupported reply with the F186 guide answer, or
"which share?").

## UI (if any)

None new. The F178 rewrite notice and the follow-up chips are existing UI (web and Telegram).

## Non-Functional Requirements

- No extra model call on understood turns; at most one rewrite per turn, 4 s timeout, no retry (unchanged).
- The rewrite prompt is cached per registry version + offered target codes (as today).
- Billing unchanged: a rewritten turn bills as the answer it reaches.

## Acceptance Criteria

- [x] AC-1: With a fake rewrite model that returns «کدام سهامداران عمده سهام سه‌سبز خریدند؟» for
      «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟», the turn is answered by `green_value_major_holder_buyers` and
      carries the rewrite notice.
- [x] AC-2: The rewrite prompt lists every available rewrite target and none whose switch is off (test with
      `GreenValueBuyers:MajorHoldersEnabled` off: no green holder line).
- [x] AC-3: Assistant help and unavailable topic are never in the rewrite prompt's fixed-wording section.
- [x] AC-4: Every rewrite target's Persian example routes to its own capability through the gate (round-trip test).
- [x] AC-5: The interpretation prompt text is byte-identical before and after this change (snapshot test).
- [x] AC-6: A question whose detected capability needs a share and names none gets one rewrite; when the fake model
      returns it unchanged, the reply is the same "which share?" as before.
- [x] AC-7: A rewrite that adds a share the user did not name is discarded (`added_symbol`), as today.
- [x] AC-8: The holders green-value card carries the funds green-value question as a follow-up when the funds answer
      is available, and not when it is off; and the reverse.
- [x] AC-9: Rewrite prompt within `RewriteTokenBudget`; interpretation prompt within 1,600.
- [~] AC-10: The paraphrase set (≥ 5 paraphrases for each of: green holders, green funds, fund portfolio, shareholder
      holdings, fund category list, valuation gauges) runs in the opt-in live evaluation and prints a hit rate per
      answer; the result of the first run is recorded in this spec (no pass threshold in CI). Built
      (`FreeFormRewriteLiveEvaluation189Tests`, opt-in `SAPIO_LIVE_REWRITE_EVAL=1`); not run yet: the cloud environment
      has no model provider key. First run: owner or a session with the provider configured.
- [x] AC-6a: The owner's question, read as the screener, reaches the green-value holders answer through the rewrite;
      a screener question whose rewrite no fixed rule takes stays with the screener, unchanged.
- [ ] AC-11 (owner, production): «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟» gets the green-value holders card
      with the notice, after release with `GreenValueBuyers__MajorHoldersEnabled` on.

## Assumptions

- The rewrite model (`ScannerParsing` workload) is good enough at Persian paraphrase; AC-10 measures it.
- Both green-value switches are on in production (not verified from the cloud environment).
- The live evaluation lives in the integration tests (they have `Xunit.SkippableFact`) and checks rewrite + fixed rule,
  not the whole gate.
- The F178 second attempt is on in production (`QuestionUnderstanding:SecondAttemptEnabled` true in appsettings).
