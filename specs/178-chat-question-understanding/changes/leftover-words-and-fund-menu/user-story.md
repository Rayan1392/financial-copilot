# User Story: Leftover Words Glued to the Share Name, the «تحلیل جامع» Chip, and a Symbol Menu That Fits the Symbol

## Feature Folder

`178-chat-question-understanding/changes/leftover-words-and-fund-menu`

## Layers / Area

Layers: backend · frontend
Area: AI · FinancialData

## Priority

P1

## Complexity

L (four small backend fixes + one read endpoint + menu filter)

## Depends On

178-chat-question-understanding, 163-symbol-grounded-fallback-answer, 179-fund-portfolio-answers, 153-mobile-pwa-workspace

## References

- `design-proposal.md` in this folder (Gate A approved 2026-12-11).
- Analysis that found these: `/mnt/project-files/answer-gaps/analysis-2026-12-10.md` (items 1, 5, 6), prod admin logs 2026-11-26 … 2026-12-11.
- `specs/bugs.md` — BUG-145 (this change).
- `178-chat-question-understanding/changes/typo-path-for-fixed-rule-capabilities` (BUG-100) and `bare-symbol-typo` (BUG-088/089) — the earlier typo fixes this change must not break; `specs/open-questions.md` OQ-301 (catalog holds `Companies` only).
- `free-form-routing` change `rewrite-needs-input` (BUG-117) — `SecondAttemptReasons` and the "kept only if a target takes it" rule.
- Code: `Application/AI/Orchestration/OptionComparison/OptionComparisonIntentRules.cs` (`TryMatch`, `Fillers`), `ValuationGauges/*IntentRules`, `ProductionSalesTrend*IntentRules`, `OptionAnalytics/*IntentRules` (hedge), `ConversationTaskStateContracts.cs` (`PrepareAsync` early interpretation, second-attempt rule ~L1425), `Infrastructure/AI/OrchestrationV2/Adapters/CanonicalQueryEntityResolver.cs` (`ResolveAsync`, `NormalizeIdentity`), `AiDialogueOutcomePolicy.ComposeUnresolvedSymbol`, `SymbolGroundedFallback/SymbolGroundedFallbackHandler.cs` (`SymbolGroundedFallbackEligibility`), `FollowUps/RelatedCapabilityFollowUpProviders.cs` (`RelatedFollowUpTexts.ComprehensiveAnalysis`), `FundPortfolio/FundPortfolioCardContracts.cs` (`IFundAliasCatalog`), `FinancialData/Options` (`IsListedUnderlyingAsync`).
- Frontend: `src/frontend/src/lib/chat/symbol-prompts.ts` (only owner of the menu prompts), `components/app/symbol-actions-menu.tsx`, `components/mobile/symbol-sheet.tsx`, `lib/chat/use-option-underlyings.ts` (pattern for a cached per-symbol list).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a chat user who names a share or a fund in an ordinary sentence,
I want the assistant to find the symbol I meant, or tell me plainly what it can answer about it,
so that I never see a made-up word like «اطلسنداره» and the symbol menu offers only questions that have an answer.

## Business Context

In the 14 days to 2026-12-10, 638 of 2,056 real-user turns (31%) got no full answer; 36% of new users' first question failed.
This change covers: 17 turns with glued leftover words (all in the last 7 days), 33 «تحلیل جامع X» chip turns with no analysis
offer, 35 «X را با صنعت خودش مقایسه کن» turns with a generic NoData (a menu item that cannot answer for that symbol), and fund
symbols (e.g. «اطلس») whose menu offers share-only questions. The owner called these replies embarrassing (2026-12-11).

## Scope

- A. Leftover-word resolution: a fixed-rule or model mention of 2–4 words that is not a catalog key is tried word by word and by
  contiguous sub-phrase (exact catalog keys only; the existing F178 typo rule only for single words).
- B. Fund awareness on the share-question routes: an exact fund symbol/alias gets a clear fund reply instead of "not found";
  options/hedge use the listed-underlying table (Q1).
- C. Model rescue: the one existing question rewrite (`NotUnderstood`) may run after a fixed rule whose company slot ends NotFound,
  for every fixed rule (Q2); kept only if the rewritten question resolves to a real company or fund.
- D. Not-found wording shows the typed words with their spaces.
- E. The «تحلیل جامع X» follow-up chip is eligible for the F163 analysis offer (only this chip; Q3).
- F. Symbol menu filtered by the symbol's own data (Q4) through one read endpoint; funds get «پرتفوی X», «سهامداران عمده X» only
  for ETFs, option/hedge items only when the fund has listed options; industry comparison only when the symbol has P/E, P/S and
  equilibrium and an industry peer group. A typed industry comparison for a symbol without them gets a specific sentence.

## Out Of Scope

- Industry or group names as the subject («سهام دارویی چطوره») — analysis item 7, backlog.
- Multi-symbol / own-portfolio analysis — analysis item 11, backlog.
- Telegram keyboard menus (they have no symbol menu today).

## Functional Requirements

1. FR-1 (A) When the whole mention is not a catalog key, the resolver tries each contiguous sub-phrase (longest first) and each word
   against exact catalog keys (tickers, names, approved aliases). One company → Resolved (match kind `leftover_words`);
   several → Ambiguous with them; none → the single-word typo rule as today; then FR-2/FR-3.
2. FR-2 (B) If no company matches and one word is exactly a fund symbol or alias (`IFundAliasCatalog` / fund universe), the turn
   is answered for the fund: options/hedge → the chain when `IsListedUnderlyingAsync` is true, else «X صندوق است و اختیار معاملهٔ
   فعالی ندارد.»; monthly sales, production/sales, quarterly, balance sheet, gauges, industry comparison → «X صندوق است؛ این
   پرسش برای شرکت‌ها پاسخ داده می‌شود. پرتفوی ماهانهٔ X را ببینید.» with the «پرتفوی X» chip. 0 credits.
3. FR-3 (C) When a fixed rule produced the interpretation and the company slot is NotFound after FR-1/FR-2, the existing rewrite
   runs once (`SecondAttemptReasons.NotUnderstood`, existing timeout, switch `QuestionUnderstanding:SecondAttemptEnabled`). The
   rewrite is kept only if its interpretation resolves a company or fund; otherwise the not-found reply stays. No charge for the
   rewrite call; a structured action (chip) never triggers it.
4. FR-4 (D) `ComposeUnresolvedSymbol` prints the typed mention as written (trimmed, single spaces), never `NormalizeIdentity`.
5. FR-5 (E) `SymbolGroundedFallbackEligibility` accepts a structured action whose suggested action is the F-163-eligible
   «تحلیل جامع X» follow-up (by its action kind/id, not by text); every other structured action stays excluded.
6. FR-6 (F) New read endpoint `GET api/ai/v1/symbols/answer-scope` (authenticated, cached 15 min server side, client staleTime
   30 min): per symbol `kind` (share|fund), `isEtf`, `monthlySales`, `quarterlyStatements`, `valuationGauges` (all three),
   `industryPeers` (peer group with gauges ≥ the industry-comparison minimum). Built from our own tables only; no provider call.
7. FR-7 (F) `symbolAnalysisPrompts` takes the symbol's scope: shares keep today's items, each gated by its flag; funds show
   «پرتفوی X», «سهامداران عمده X» only when `isEtf`, option/hedge items only when listed. While the scope is loading or failed,
   the menu shows today's items (no regression).
8. FR-8 (F) A typed «X را با صنعت خودش مقایسه کن» for a fund or for a share without the three gauges or peers answers with a
   specific sentence (fund: FR-2 text; share: «برای X نسبت‌های P/E، P/S و قیمت تعادلی کامل نیست، پس مقایسه با هم‌گروه‌ها
   ممکن نیست.» plus the gauges chip when any gauge exists) instead of `supported_but_no_rows`. 0 credits.

## Implementation Notes (PR 1, 2026-12-11)

- 1.1: funds are rows of `Companies` (with `FundTypeId`/`FundTypeTitle`), so the symbol catalog already holds «اطلس»; FR-1
  finds it and the option route gives its own listed / not-listed answer. ETF and listed underlyings come from PR 2/3.
- FR-1 lives in `SymbolCatalogMatcher.MatchLeftoverWords` (one owner), called by `CanonicalQueryEntityResolver` for every
  multi-word mention before the Feature 178 typo rule: 2–4 words, exact keys only, presentation words skipped, a mention
  with a group/market word («گروه», «صنعت», «شاخص», «بورس» …) never narrowed. A model mention such as «بنیادی فولاد» now
  resolves too (`ComprehensiveAnalysisSemanticRoutingRegressionTests` updated).
- FR-2 moved to PR 2 (task 2.4): the fund wording for share-only questions needs the symbol kind that PR 2 adds.
- FR-3 uses its own reason `fixed_rule_share_not_found` (not `not_understood`) so the logs show it; a rewrite that still
  names no company is discarded as `share_still_not_found`.
- FR-4: `EntityResolutionResult.NotFound.TypedMention` / `DisplayMention`; identity matching unchanged.
- FR-5: a related follow-up action (id prefix `RelatedFollowUpActionFactory.ActionIdPrefix`) is eligible only when the
  outcome is `comprehensive_analysis_not_recent`, which only the comprehensive-analysis route returns.

## Implementation Notes (PR 2, 2026-12-11)

- FR-2 / FR-8 owner: `CompanyOnlyQuestionPolicy` (Application). Company-only execution routes: monthly activity trend,
  monthly product comparison, product revenue mix / sales value / sales trend, production-sales trend, financial
  statement table / period analysis / value search, P/S gauge, valuation gauges, industry relative valuation. A fund is a
  symbol of `IFundAliasCatalog` (funds with monthly portfolio reports). Checked in `SemanticCapabilityDispatcher` before
  the executor and on the direct monthly-trend route of the workflow; NoData `subject_is_fund`, zero-charge, never replaced
  by the Feature 141 fallback. The «پرتفوی X» wording is in the reply text; no extra chip (follow-ups unchanged).
- FR-8 for a share: `symbol_vs_industry_relative_valuation` with no comparable row → NoData
  `industry_comparison_not_applicable` with the sentence; no gauges chip in this PR.
- FR-6 narrowed to what the menu needs (deviation): `GET api/ai/v1/symbols/answer-scope` returns `funds` (listed funds,
  `isEtf` = has an exchange symbol) and `industryComparable` (members of each group's latest Published peer calculation
  with P/E, P/S and equilibrium percentages; same calculation choice as the Feature 125 read). Monthly-sales, quarterly
  and gauge flags per share were left out: shares keep today's items. Server cache 15 min (comparable list), fund
  catalog 5 min; 10 s read limit, 503 `symbol_answer_scope_unavailable` on failure.

## Data / Schema

No migration. Reads existing tables: `Companies` (symbol catalog), fund universe / `InvestmentFunds` / `TradingInstruments`
(ETF = traded fund instrument), monthly activity reports, quarterly statement tables, TahlilApp gauge snapshots, peer groups used by
`symbol_vs_industry_relative_valuation`. Exact entity/table names are confirmed in task 1.1 before coding (no invented names).

## Acceptance Criteria

- AC-1 «نماد اطلس چطور اختیار نداره؟» → fund reply (chain if اطلس is a listed underlying, else «اطلس صندوق است و اختیار معاملهٔ فعالی ندارد.»); never «اطلسنداره».
- AC-2 «گزارش عملکرد ماهانه فباهنر», «گیج p/s شگل رو نشون بده», «گیج تعادلی منجیل رو داری؟», «گزارش عملکرد آبان 1405 بپیوند رو نشان بده», «پوشش ریسک نماد دبالک رو بررسی کن» resolve to فباهنر, شگل, منجیل, بپیوند, دبالک.
- AC-3 A real typo («گیج‌های ارزش‌گذاری فولاذ») keeps today's F178 correction; «کدام صندوق‌ها شکل دارند؟» keeps BUG-100 behaviour.
- AC-4 A not-found reply shows the typed words with spaces.
- AC-5 Clicking the «تحلیل جامع فولاد» chip when TahlilApp has no recent analysis shows the F163 offer; other chips unchanged.
- AC-6 The symbol menu for «اطلس» shows «پرتفوی اطلس» (+ shareholders if ETF, + options/hedge only if listed) and none of: monthly sales, production/sales, quarterly, balance sheet, industry comparison, gauges.
- AC-7 A share without gauges or peers has no industry-comparison or gauges item; a typed industry comparison for it gets the FR-8 sentence, 0 credits.
- AC-8 Existing unit/integration tests for F178, BUG-100, BUG-117, F163, F168/F188 menus pass; new regression tests for every prod question above.
- AC-9 (owner, after release) the prod questions above answered as in AC-1/2/5/6.

## Assumptions

- «اطلس» may or may not be a listed option underlying; the answer follows the listed-underlying table either way (owner said "probably not").
- The rewrite volume added by FR-3 is about 20 turns a week.

## Open Questions

Decided at Gate A: OQ-469 (Q1), OQ-470 (Q2), OQ-471 (Q3), OQ-472 (Q4 + fund menu rule) in `specs/open-questions.md`.
