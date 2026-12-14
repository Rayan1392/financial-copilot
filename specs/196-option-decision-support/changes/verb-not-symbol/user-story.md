# User Story: A verb is never a symbol in option questions; a put choice without a holding is a selection

## Feature Folder

`196-option-decision-support/changes/verb-not-symbol`

## Layers / Area

Layers: backend
Area: AI · FinancialData

## Priority

P1

## Complexity

S

## Depends On

168-option-comparison, 188 (hedge), 196-option-decision-support (+ changes/prod-fallback-underlying BUG-142)

## References

- `design-proposal.md` in this folder (Gate A approved 2026-12-14).
- `specs/bugs.md` BUG-151; BUG-142 (`changes/prod-fallback-underlying`), BUG-145 (`178-chat-question-understanding/changes/leftover-words-and-fund-menu`).
- Code: `Application/AI/Orchestration/OptionComparison/OptionComparisonIntentRules.cs` (`TryMatch`, `Fillers`),
  `Application/AI/SemanticIntent/Packs/Options/OptionDomainDetector.cs` (`DecisionWords`, `Complexity`),
  `OptionDeterministicExtractor.cs`, `Application/AI/Orchestration/OptionAnalytics/OptionHedgeChat.cs`
  (`OptionHedgeIntentRules.TryMatch`, `Read`, `BuyWords`), `OptionSelectionTextComposer.AskSymbol`,
  `FollowUps/*FollowUpProvider` (pattern), `OptionUnderlyingsIntentRules` (chip wording target).
- Prod evidence: admin `GET /api/v1/admin/ai/semantic-intent/turns`, 2026-12-14 10:04:00Z (Deterministic, timeout, hedge),
  10:04:25Z (Llm, contract_selection), 11:21:49Z (FastPath).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a chat user who writes how I would trade («میخوام اختیار خرید بگیرم»، «کدام اختیار فروش وبملت را بگیرم»),
I want Sapio to understand the verb as my intent and ask only what is missing,
so that I never see «نماد «بگیرم» را پیدا نکردم» or a hedge answer for a share I do not own.

## Business Context

Option questions are written as intentions to buy. Prod v1.105.0 (Semantic Intent Primary) answered the owner's first
option question with a not-found symbol, and the reel question gave a hedge answer whenever the model reading timed out.

## Scope

- F1: one list of option trade verbs, never company text in the Feature 168 rule, a decision signal in the options detector.
- F1: the free ask-for-symbol replies of option selection and option comparison carry one chip listing the underlyings
  with options of that side (OQ-a, approved).
- F2: in the hedge rules an amount is a holding value only next to a holding cue; a put-buying question with a choice word
  and no holding is not a hedge (owner card 2026-12-14). The deterministic fallback follows the same rule.

## Out Of Scope

- Verb-as-symbol in non-option fixed rules (→ `specs/backlog.md`).
- Model prompt changes; the 8,000 ms reading timeout stays (OQ-b, approved: keep and watch).

## Functional Requirements

1. FR-1 `OptionTradeVerbs` (one owner, Application options): «بگیرم، بگیریم، میگیرم، بگیره، بگیرد، بخرم، بخریم، میخرم،
   بزنم، بزنیم، معامله کنم، داشته باشم، وارد شم، وارد شوم» (normalized forms; «می‌» joined/split both handled by the
   existing normalization). An exact catalog symbol never matches (none of these is one today; a test guards it).
2. FR-2 `OptionComparisonIntentRules.TryMatch` consumes these verbs; they never become `CompanyText`. «بخرم» keeps its
   reject behaviour (advice) unchanged.
3. FR-3 `OptionDomainDetector`: any of these verbs adds the `decision` signal, so a gate-matched question is read by the
   model (no fast path). With the model reading `contract_selection` and no underlying, BUG-142's selection asks for the
   symbol free and keeps the rest.
4. FR-4 When the reading fails, the deterministic reading gives a free «which share» question (chain view or selection
   without underlying), never a not-found symbol.
5. FR-5 The ask-for-symbol reply (selection `AskSymbol`, comparison `required_input_missing`) carries one follow-up chip:
   «نمادهای دارای اختیار خرید» / «نمادهای دارای اختیار فروش» by the asked side, «نمادهای دارای اختیار معامله» when no side.
   Tapping it reaches Feature 188 part A (free).
6. FR-6 `OptionHedgeIntentRules.Read`: money is the holding value (`Amount`, `HasHolding`) only with a holding cue
   («دارم، داریم، سهامم، سهمم، پرتفوی، ارزش سهام/سهم‌هایم» or a share count). «با X تومان» without a cue is a budget for
   selection, and is not a hedge input.
7. FR-7 `OptionHedgeIntentRules.TryMatch`: `buysPut` with a choice word («کدام، کدوم، چه، کدامیک، چه اختیار فروشی»)
   and no holding (no cue, no share count) returns null. A hedge word («پوشش ریسک، هج، بیمه») still routes to hedge.
   «۱۰۰ هزار سهم وبملت دارم، کدام اختیار فروش را بگیرم؟» stays a hedge.
8. FR-8 `OptionDeterministicExtractor` gives `contract_selection` (side put, budget/capital money, underlying) for FR-7's
   case, so a model timeout and a model reading agree.

## Data / Schema

None. No migration, no config change.

## Acceptance Criteria

- [x] AC-1 «میخوام اختیار خرید بگیرم» → never `entity_not_found`; Primary with a scripted model → selection asks the symbol,
  0 credits; model timeout → free which-share question. Chip «نمادهای دارای اختیار خرید» present.
- [x] AC-2 «اختیار خرید اخابر بگیرم» → company «اخابر» (verb dropped), not a fast path.
- [x] AC-3 «با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟» → hedge rule null; deterministic reading
  `contract_selection`, put, underlying وبملت (money kept with an unknown role, G3); inside an active hedge task and after a model
  timeout the answer is option_selection, not hedge.
- [x] AC-4 «۱۰۰ هزار سهم وبملت دارم، کدام اختیار فروش را بگیرم؟» and «پوشش ریسک وبملت با ۳۵ میلیون تومان» stay hedge.
- [x] AC-5 Existing F168/F188/BUG-131/BUG-139/BUG-142/BUG-145 tests green; F196 offline corpus 0 firm money errors.
- [x] AC-6 No verb in FR-1 is an exact symbol key in the test catalog fixture.

## Assumptions

- The hedge context was not the cause of the reel repeat (log shows timeout + deterministic fallback).
