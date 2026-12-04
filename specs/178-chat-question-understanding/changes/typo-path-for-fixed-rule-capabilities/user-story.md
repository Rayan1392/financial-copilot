# User Story: Mistyped Symbols and Fund Names in the Fixed-Rule Chat Capabilities

## Feature Folder

`178-chat-question-understanding/changes/typo-path-for-fixed-rule-capabilities`

## Layers / Area

Layers: backend
Area: AI · FinancialData

## Priority

P1

## Complexity

M

## Depends On

178-chat-question-understanding, 179-fund-portfolio-answers, 180-fund-holders-answers, 182-major-shareholders-answers

## References

- `specs/bugs.md` — BUG-100 (this change); BUG-088 and BUG-089 (the same gap for the bare-ticker card, change `bare-symbol-typo`).
- `specs/178-chat-question-understanding/user-story.md` — functional requirements 10–16 (correction rule, "did you mean" with at most `MaxTypoCandidates` = 3 options, «نماد «…» را در فهرست نمادها پیدا نکردم.», no credit for candidate and not-found turns).
- `specs/178-chat-question-understanding/changes/bare-symbol-typo/design-proposal.md` — the earlier fix for the bare-ticker card: an early typo path in the dialogue gate, "did you mean" buttons that keep their capability, and `RecordOutcomeAsync` recording the capability's own frame (BUG-089).
- `specs/180-fund-holders-answers/design-proposal.md:78` — «Mistyped symbols are corrected by the 178 resolver as today.» This approved requirement was not met: see Discovery 2.
- `specs/182-major-shareholders-answers/design-proposal.md:46` (gate order) and `:108` (collision table row «سهامداران فولد» → "model + 178 symbol correction"); `specs/182-major-shareholders-answers/user-story.md` AC-02 (typo row).
- `specs/179-fund-portfolio-answers/` — the fund card and its fund aliases; `specs/open-questions.md` OQ-301 (the symbol catalog holds `Companies` rows only, no funds).
- `specs/077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart/` — the working pattern: an explicit question shape lets a non-exact word through to the entity resolver.
- `specs/backlog.md` — the Feature 178 row on the early matchers of the dialogue gate (valuation gauges, options, production and sales, symbol snapshot, technical analysis) that keep their own matching; that row is out of scope here and is not repeated.
- Code (Application, `src/backend/FinancialCopilot.Application/AI/Orchestration/`):
  - `ConversationTaskStateContracts.cs` — `ConversationDialogueGate` (`PrepareAsync`, `TryInterpretMistypedSymbolSnapshotAsync`, `RecordOutcomeAsync`).
  - `FundHolders/FundHoldersIntentRules.cs`, `MajorShareholders/MajorShareholdersIntentRules.cs`, `FundPortfolio/FundPortfolioIntentRules.cs` (`TryMatch`, the exact fund-alias match).
  - `SymbolCatalog/*` — `SymbolCatalogMatcher` (`SymbolCorrectionPolicy`), `SymbolSimilarity`, `SymbolMentionGrounder`, `PersianRequestWords`.
  - `CanonicalQueryEntityContracts.cs` (`MaxTypoCandidates`), `CapabilityGuidanceContracts.cs` (`ChooseEntity` actions).
- Code (Infrastructure, `src/backend/FinancialCopilot.Infrastructure/AI/OrchestrationV2/`): `Adapters/CanonicalQueryEntityResolver.cs`; `Workflow/FinancialCopilotWorkflowDefinition.cs` (the Feature 141 fallback exclusion and the call to `RecordOutcomeAsync`).
- Tests: `tests/FinancialCopilot.UnitTests/Feature178BareSymbolTypoTests.cs`, `Feature178ChatQuestionUnderstandingTests.cs`, `FundHolders180Tests.cs`, `MajorShareholders182Tests.cs`, `FundPortfolioCard179Tests.cs`, `ProductionSalesTrend077RoutingTests.cs`.
- `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` — the rule for chat capabilities with a symbol, company or fund slot (added by this change).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a chat user who asks about funds or major shareholders,
I want a mistyped symbol or fund name to be corrected or offered as "did you mean" options,
so that one wrong letter does not cost me a credit and give me «این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم…».

## Business Context

The owner reported on 2026-12-04 (v1.51.0 live) that the fund holders answer works only with an exact symbol. Production messages of 2026-12-03/04:

| Question | Answer |
|---|---|
| «کدام صندوق ها شگل دارند؟» | fund holders card |
| «کدام صندوق ها شکل دارند؟» | «این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم…» — generic unsupported reply after a model call, 1 credit charged |
| «کدام صندوق‌ها فملی دارند» | fund holders card |
| «کدام صندوق‌ها فنلی دارند» | the same generic reply |
| «چه صندوق‌هایی ککهر دارند» (owner's example; کگهر, گهرزمین) | not corrected |

Feature 178 corrects such words on other routes («منظورتان … بود» or up to three "did you mean" buttons, free of charge). Users meet the generic reply exactly on the newest capabilities. Gate A and Gate B were approved by Kamran on 2026-12-04 in one message («گیت Aوگیت B مورد تایید هستند.») after the proposal summarized below.

## Discovery (2026-12-04)

1. Feature 178's typo path (correction notice, up to three "did you mean" options, or "symbol not found") is generic in the dialogue gate and the entity resolver, but a mistyped word reaches it only when a capability with a company slot was recognized first. The fixed-rule capabilities do not let a mistyped word through.
2. Feature 180 `fund_holders` runs its fixed rules only as a fallback when the model gave no proposal, and they accept only an exact symbol. With a typo the model's wrong proposal wins, and the turn ends with the generic unsupported reply. The approved design (`specs/180-fund-holders-answers/design-proposal.md:78`) required the 178 correction.
3. Feature 182 `major_shareholders` runs its rules early in the gate, but also only for an exact symbol; a typo falls through to the model.
4. Feature 179 `fund_portfolio` matches fund names only exactly (`FundPortfolioIntentRules` longest whole-token alias). Funds have no similarity matching at all: the symbol catalog of Feature 178 holds companies only (OQ-301).
5. Change 077 `production-sales-quantity-chart` shows the working pattern: an explicit question shape («روند تولید و فروش X») lets a non-exact word through to the resolver. It also shows the two shared lists a new early route must join: the Feature 141 fallback exclusion in `FinancialCopilotWorkflowDefinition` and the frame recorded by `RecordOutcomeAsync` (its omission for the bare-ticker card caused BUG-089).

## Scope

1. **Fund holders and major shareholders.** When the question shape is explicit (the capability's fixed rule matches apart from the symbol) and the word in the symbol position is not a known symbol but a close symbol exists, the turn goes through the Feature 178 path before the model: correction notice and the capability's answer, or up to three "did you mean" options, or the not-found reply.
2. **Picking a suggestion** continues the same capability.
3. **Fund portfolio.** Similarity matching of fund names (fund aliases) with a correction notice, or up to three fund options.
4. **A rule for future capabilities.** A contract test enumerates every chat capability with a symbol, company or fund slot and fails when one has no typo example and behavior; the rule is written into `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`.
5. **Tests** with شکل → شگل, فنلی → فملی, ککهر → کگهر and «سهامداران عمده فولد» → فولاد, with fakes only (no model call, no database).

## Out Of Scope

- The generic unsupported reply charging 1 credit after a model call (recorded in `specs/backlog.md`, BUG-100 row).
- Product-name typos (already a Feature 178 row in `specs/backlog.md`).
- The other early matchers of the dialogue gate and the other symbol matchers listed in the Feature 178 rows of `specs/backlog.md`.
- Adding funds to the Feature 178 symbol catalog (OQ-301 stays answered as is); fund-name similarity stays inside the fund-portfolio matching.
- Changes to the correction margin or to `SymbolCorrectionPolicy` itself.
- Frontend, Telegram or API contract changes: the correction notice (`entityCorrection`) and the `ChooseEntity` actions are already rendered.
- Schema change, migration or switch.

## Functional Requirements

1. **Explicit shape, close symbol.** For `fund_holders` and `major_shareholders`, a message that matches the capability's fixed rule except that the symbol word is not a known symbol is handed to the Feature 178 path with that capability and the typed word as the mention, before any model call. It applies only when the word is one word that is a mistyped symbol under the rule in Assumptions («Mistyped symbol, implemented rule»): a slip the correction policy can accept, or a single other edit to exactly one symbol. Otherwise today's route is kept (fund holders: the model first, then its fixed rules).
2. **Outcome.** The Feature 178 rules decide the outcome (178 user story, requirements 10–14):
   - accepted correction: the capability's normal answer with `entityCorrection` («شکل» را «شگل» در نظر گرفتم);
   - candidates: «نماد «…» را پیدا نکردم. منظورتان یکی از این نمادهاست؟» with at most three `ChooseEntity` options.
3. **Credits.** The "did you mean" and not-found turns charge no credit and make no model call (178 requirement 16). An accepted correction is charged like the capability's normal answer.
4. **Picking a suggestion.** A `ChooseEntity` option answers with the same capability (the fund holders card, the major shareholders card), also while the "did you mean" turn's pending action is still active. The turn is recorded with the capability's own frame (`RecordOutcomeAsync`) and is excluded from the Feature 141 fallback like the other 178 candidate turns (178 requirement 13).
5. **Fund portfolio.** When the fund-portfolio question shape matches but no fund alias matches exactly, fund aliases are compared by the same similarity measure. The outcomes are a correction notice and the fund card, up to three fund options, or the existing no-fund behavior. Picking an option opens that fund's card. Fund options use the 178 button mechanism (`ChooseEntity` with the question rewritten). If that mechanism cannot carry a fund, an open question is recorded before another mechanism is chosen.
6. **Unchanged routes.** Exact symbols and fund names answer as today. Questions without the explicit shape keep their route (collision tables of 180 and 182). The fund-portfolio matcher still does not take «کدام صندوق‌ها …» questions.
7. **Contract test.** A test enumerates the capability registry's capabilities that have a symbol, company or fund slot. It fails when a capability has no typo example with an expected outcome (correction, options or not-found). Capabilities that do not have the behavior yet (the early matchers named in `specs/backlog.md`) are on an explicit exemption list in the test; each exemption names its backlog row.
8. **Workflow rule.** `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` states that a new chat capability with a symbol, company or fund slot must route a mistyped name through the Feature 178 path, enforced by the contract test.

## AI Query Path

V2 path only (`specs/POLICY-V1-FREEZE.md`). The typo turn is decided in the dialogue gate before the model, as the bare-ticker card does since change `bare-symbol-typo`. No new capability and no registry version change, except new typo examples if the contract test reads them from the registry.

## Acceptance Criteria

- [x] AC-01: «کدام صندوق ها شکل دارند؟», «کدام صندوق‌ها فنلی دارند» and «چه صندوق‌هایی ککهر دارند» get the fund holders answer for شگل, فملی and کگهر with the correction notice, or a «منظورتان …؟» reply whose options (at most three) include that symbol, according to the 178 rules; no model call is made.
- [x] AC-02: «سهامداران عمده فولد» gets the major shareholders answer for فولاد with the correction notice, or a «منظورتان …؟» reply whose options include فولاد; no model call is made.
- [x] AC-03: A "did you mean" or not-found turn of AC-01, AC-02 or AC-05 charges 0 credits; an accepted correction is charged like the capability's normal answer.
- [x] AC-04: Picking a suggested symbol after AC-01 or AC-02 returns the same capability's answer (not another capability's), and that turn is not handed to the Feature 141 fallback.
- [x] AC-05: A fund-portfolio question with a mistyped fund name gets the fund card with a correction notice, or at most three fund options; picking one opens that fund's card.
- [x] AC-06: Exact symbols and fund names, questions without the explicit shape, and words with no close symbol keep today's route (the existing 179, 180 and 182 tests stay green).
- [x] AC-07: The contract test fails for a capability with a symbol, company or fund slot that has neither a typo example nor an exemption naming a backlog row, and passes for the current registry.
- [x] AC-08: `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` carries the rule and links this change.
- [ ] AC-09: After release, the owner asks the four example questions on production («کدام صندوق ها شکل دارند؟», «کدام صندوق‌ها فنلی دارند», «چه صندوق‌هایی ککهر دارند», «سهامداران عمده فولد») and confirms the correction or the options (owner's check).

AC-01 to AC-07 are covered by the unit tests listed in `tasks.md` (fakes only, no live model call).

## Assumptions

- ~~A word is "close" exactly when `SymbolCorrectionPolicy` returns Accept or Ask for it; no new margin is introduced.~~ Replaced during implementation (2026-12-04, see the next item): Ask covers every word within two edits of any ticker, which is almost every short word, so free wordings that the model should get («کدام صندوق‌ها سهام بانکی دارند؟») would become "did you mean" or "not found".
- **Mistyped symbol, implemented rule** (`MistypedShareMention.IsMistypedSymbol`, used by the fund holders and major shareholders matchers). The share words are one word of at least three letters, not a request or question word; the symbol catalog has no exact match but gives similarity candidates; and a candidate is one edit away, either as a slip (one confusable letter or one swap of neighbouring letters — the only edit `SymbolCorrectionPolicy` ever accepts, so every correction passes) or as any other single edit when it is the only candidate that close. It is a subset of "Accept or Ask". Then the gate's entity resolver applies the Feature 178 rules unchanged (correction, or up to three options). On the Feature 178 fixture catalog:

  | Typed | Result | Why |
  |---|---|---|
  | شکل | taken (→ «منظورتان …؟» with شگل; three letters are never auto-corrected) | ک/گ slip of شگل |
  | فنلی | taken (→ corrected to فملی) | ن/م neighbouring keys |
  | ککهر | taken (→ corrected to کگهر) | ک/گ slip |
  | فولد | taken (→ «منظورتان …؟» with فولاد) | a missing letter; فولاد is the only symbol one edit away |
  | بانکی | model, as before | one edit from بانکا, بانکو, بانکیا and a slip of none |
  | سیمانی | model, as before | one edit from several symbols (سیمان, سیمانا, …), a slip of none |
  | خودرویی | model, as before | no symbol one edit away |

- A unique contained name that is not exact («چادرملو» inside the company's full name) is still not taken by the fund holders and major shareholders rules; such a question goes to the model as before. It is not a typo; changing it is outside BUG-100.
- Contract test (FR-7): a capability chosen by the model is checked with a fake model that proposes that capability with the typed word (the model is the router there, and the gate's entity resolution must correct or offer); a capability chosen by the gate's fixed rules is checked with a fake model that proposes a wrong answer and must not be asked. `unavailable_topic` is checked for its own refusal, which does not read the symbol.
- Whether شکل, فنلی and ککهر are accepted or offered depends on the catalog (the fakes fix it for the tests); the acceptance criteria allow either outcome.
- «فولد» → «فولاد» differs in length, so under 178 requirement 10 it is expected to be offered, not accepted.
- The contract test needs an exemption list for capabilities that do not have the behavior yet; the exemptions point to the existing Feature 178 rows in `specs/backlog.md` and are not fixed by this change.
- Fund-name similarity uses `SymbolSimilarity` on the fund aliases already loaded for the fund-portfolio matcher; funds are not added to the symbol catalog.
