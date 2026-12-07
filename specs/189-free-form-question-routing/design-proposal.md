# Design proposal: free-form questions reach gate-routed answers

Status: Gate A: Approved by Kamran on 2026-12-07 (decision card «تأیید طرح (Gate A)»: design as proposed; OQ-397 as proposed)

## Feature Folder   `189-free-form-question-routing` 
## Layers / Area    backend · AI (cross-cutting routing)
## Priority         P1
## Complexity       M
## Depends On       178 (question understanding, slice 2 rewrite), 184 (green-value buyers)
## References       `ConversationalCapabilityContracts.cs`, `ConversationTaskStateContracts.cs` (dialogue gate),
                    `QuestionUnderstanding/QuestionUnderstandingContracts.cs`, `CapabilityInterpretationGovernance.cs`,
                    `GreenValueBuyers/GreenValueBuyersIntentRules.cs`, `AskableQuestions/AskableQuestionCatalogContent.cs`

## 1. Trigger

A user asked «بزرگان بازار در حال خریدن کدام سهام ارزان هستند؟» (most likely after the Instagram «سه‌سبز» posts).
Sapio answers «کدام سهامداران عمده سهام سه‌سبز خریدند؟» but did not reach that answer.

## 2. Root cause (verified in code, develop @ b05bc26 / v1.67.0)

The question passes three stages; each one is closed to Feature 184:

1. **Fixed rules (gate).** `GreenValueBuyersIntentRules` needs all of: a holder word («سهامدار») or fund word
   («صندوق»), a buy word, and a green phrase («سه‌سبز», «سبز»+«عقربه», «زیر میانگین»+«تعادلی»). The message has only the
   buy word («خریدن»). «بزرگان بازار» is not a holder word, «ارزان» is not a green phrase. → no match.
2. **Model interpretation (hybrid interpreter).** The model sees only `registry.GetEnabled()`, which excludes every
   capability marked `GateRoutedOnly = true` (`ConversationalCapabilityContracts.cs:153`: "A gate-routed capability is
   never offered to interpreters or guidance"). 15 of ~40 capabilities are gate-only, including both F184 answers,
   symbol card, valuation gauges, fund portfolio, holder→stocks, fund categories, all option answers, production.
   So the model cannot choose «سهامداران عمدهٔ خریدار سهام سه‌سبز»; it picks the nearest visible one
   (major_shareholders / fund_holders need a share; none named) or nothing.
3. **Rewrite (Feature 178 slice 2).** The one bridge that already exists: when the turn is not understood, a model
   rewrites the question into a canonical wording, and the turn re-runs through the fixed rules. This would work for
   this question, but the rewrite prompt is built from the same `GetEnabled()` list (`CapabilityPromptSection.Build`),
   so the model has never seen the canonical wording «کدام سهامداران عمده سهام سه‌سبز خریدند؟» and cannot produce it.
   Also, the rewrite runs only when no capability was detected or the share was not found; a model pick of a
   symbol-requiring answer for a question with no share may end in a clarification instead.
4. **Guide fallback (F186)** runs only when the outcome is Unsupported; it can name the closest question, but it does
   not answer it.

In short: «GateRoutedOnly» was meant as "the model must not *execute* this directly", but it is implemented as "the model
must not *know* this exists". Every new feature since 179 was added this way, so every new answer is reachable only by
its fixed wordings. Adding keywords («بزرگان», «ارزان») fixes one sentence; the next paraphrase fails the same way.

Not verified (no access from here): the exact outcome of this user's turn in the admin chat log, and that both
`GreenValueBuyers__*Enabled` switches are on in prod. If a switch is off, the answer is hidden on purpose.

## 3. Proposed design

Principle: the model translates, the fixed rules decide. The model never executes a gate-only capability; it only
rewrites the question into a wording that the capability's own fixed rules accept. This keeps one owner for each
routing decision (the rules) and adds no new execution path.

1. **Rewrite prompt sees every available answer.** `CapabilityPromptSection` gets a second list, "canonical
   questions", built from the askable-question catalog (F183) for gate-only capabilities that are available now
   (their switch on, same filter as the catalog). Each line: the canonical Persian question + short meaning words.
   The interpretation (hybrid) prompt is unchanged, so no existing route moves.
2. **Meaning words per answer** (aliases, not rules): e.g. F184 holders: «سهامداران عمده / بزرگان بازار / حقوقی‌ها /
   نهنگ‌ها» + «سهام ارزان / ارزنده / زیر ارزش / سه‌سبز». Kept in the catalog entry, one owner, shown on `/guide` too.
3. **Rewrite also when the model's pick cannot run.** Extend `SecondAttemptApplies`: also when the chosen capability
   needs a share and the message names none (today this ends in "which share?"). Still one rewrite at most per turn,
   same 4 s timeout, same validator (no symbol added or dropped), confidence ≥ 0.6.
4. **Ambiguity rule.** «بزرگان بازار» can mean funds or major shareholders. Proposal: rewrite to major shareholders
   (the term is closest), and add a follow-up chip «کدام صندوق‌ها سهام سه‌سبز خریدند؟». (OQ-A)
5. **Honest framing.** When a rewrite was used, the answer starts with one line «برداشت ساپیو از پرسش شما: …» so the
   user sees how «ارزان» was read (P/E, P/S, قیمت تعادلی زیر میانگین). Check whether F178 already shows this; reuse it.
6. **Paraphrase evaluation set.** A checked-in list of paraphrases per catalog question (start: ~5 each for F184,
   F182, F187, fund portfolio, symbol card), run as an integration test against the real rewrite model (opt-in, not in
   the unit suite) and reporting a hit rate. This is how we know the general fix works and catches regressions when a
   new feature is added.
7. **Admin visibility.** Unsupported/clarified turns already log the rewrite outcome; add a filter in the admin chat
   history "rewrite tried, not answered" so new paraphrase misses are visible without users reporting them. (OQ-B: in
   scope or backlog.)

## 4. Cost and risk

- No extra model call on understood turns. On not-understood turns, the existing rewrite call; item 3 adds that call to
  a few more turns (no share named + share-needing pick).
- Prompt size: `CapabilityPromptSection.TokenBudget` = 1600 tokens; ~15 more lines may exceed it. Budget raised with
  measurement, or meaning words trimmed.
- Risk: a rewrite routes a question to the wrong answer. Mitigation: only the fixed rules can accept it, the
  «برداشت ساپیو» line shows the reading, and the eval set measures it.
- Existing fixed wordings and their order are unchanged.

## 5. Alternatives

- A. More keywords in each rule: cheap, fixes this sentence only. Rejected as the main fix (could be added for
  «بزرگان بازار» as a stopgap).
- B. Make gate-only capabilities visible to the interpretation model and let it execute them: larger change, two owners
  for routing, needs slot extraction for each feature. Rejected for now.
- C. (Proposed) Rewrite into canonical wording + fixed rules decide.

## 6. Open questions

- OQ-397 (was OQ-A): «بزرگان بازار» → major shareholders + follow-up for funds. Answered at Gate A: as proposed.
- OQ-398 (was OQ-B): admin filter for unanswered rewrites — proposed: backlog.
- OQ-399 (was OQ-C): meaning words — drafted in `user-story.md`, owner reviews at Gate B.

## 7. Addendum after Gate B (OQ-400, approved by the owner 2026-12-07)

During implementation the owner's question turned out to be read as the stock screener (`stock_screening`: «کدام سهام …»,
whole sentence as conditions), which counts as understood, so the rewrite never ran. Screener turns now get one rewrite
too, kept only when an offered gate-routed answer takes it by its fixed rules; otherwise the gate returns before writing
any state and the screener answers as before. Cost: one rewrite call (4 s limit) per screener turn.
