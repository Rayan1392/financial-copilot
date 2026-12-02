# Feature 178 — slice 1 implementation report

Date: 2026-12-02. Branch `develop`, not committed. Gate A and Gate B approved by the owner on 2026-12-02.

## What changed for the user

- «روند فروش فغدیر رو میخوام» is answered as «روند فروش فغدیر» is. A request word after or before the company
  («رو میخوام», «میشه … رو بگی», «ممنون میشم …») is no longer taken for the company or the product.
- A mistyped symbol one typing slip away from exactly one symbol («ثبهسار») is read as that symbol; the answer
  starts with «ثبهسار» را «ثبهساز» در نظر گرفتم. (web, `/m`, Telegram).
- Any other typo with close symbols is answered with «نماد «…» را پیدا نکردم. منظورتان یکی از این نمادهاست؟» and
  up to three buttons; a button sends the user's own question with the symbol in place.
- Persian replies no longer suggest English examples.

## What changed in the code

| Area | Change |
|---|---|
| Symbol catalog | `ISymbolCatalog`, `SymbolCatalogSnapshot` (Application); `CachedSymbolCatalog` + `EfCoreSymbolCatalogLoader` (Infrastructure, singleton): refresh every 15 minutes, one shared load, last good snapshot on failure with a 30 s back-off, stale limit 6 h, empty reload rejected. |
| Matching | Company matching moved from `CanonicalQueryEntityResolver` into `SymbolCatalogMatcher` (Application): the same exact / tier / contained-name / candidate logic over the snapshot. The resolver reads the catalog; built by hand without one (tests) it reads the table as before. |
| Similarity | `SymbolSimilarity`: Damerau-Levenshtein with half cost for confusable letters; replaces the resolver's private Levenshtein. |
| Correction | `SymbolCorrectionPolicy` (requirement 10) applied in `ResolveFromInterpretationAsync` after no mention is a known company. `ResolveMentionAsync` never corrects. |
| Grounding | `SymbolMentionGrounder` runs once per V2 turn in the dialogue gate; `DeterministicCapabilityInterpreter`, `MonthlyProductTrendIntentRules` and `HybridCapabilityInterpreter` receive it. |
| Model spans | `SymbolGroundingArbitration`: catalog companies are typed as companies and added when the model left them out; a proposal that typed a span as the product, where that span is a catalog company and no other product is left, is not used (`grounding-veto`). A proposal that names no product is kept. |
| Request words | `PersianRequestWords`, used by entity extraction, the product-trend rule and the unmarked product rule. |
| Frame and reply | `ValidatedQueryFrame` carries `EntityCandidates`, `TypedEntityMention`, `EntityCorrection`; reply texts in `AiDialogueOutcomePolicy`; `ChooseEntity` actions in `CapabilityGuidanceService`; the Feature 141 fallback is skipped when candidates exist (OQ-303). |
| Sales trend route | The direct monthly-trend route of the workflow uses the corrected symbol, and hands a turn with candidates to the frame. |
| Payload and API | `EntityCorrection` in `AssistantMessagePayload`, `AiQueryResponse`, `AiQueryHttpResponse`, `AssistantMessageContentResponse`. |
| Channels | Telegram renderer prepends the notice; web answer block shows it (`message-list.tsx`). |
| Config | Section `CanonicalEntityResolution` bound and validated on start; added to `appsettings.json`. |
| Observability | Log lines `Symbol catalog loaded…`, `Symbol catalog reload failed…`, `Symbol understanding. Typed=… CorrectedTo=… CandidateCount=…`; `docs/sql-queries/178-symbol-understanding.sql`. |

No database migration.

## Deviations from the approved plan

1. **Correction margin (OQ-304, open).** The plan said "no other catalog key within one further edit". On the
   real symbols that rejects the reference example «ثبهسار» and 80% of one-slip typos. Implemented: no other
   symbol within one edit. Evidence: `evidence/catalog-closeness.md`. `AutoCorrectEnabled` turns correction off.
2. **`MaxTypoCandidates` instead of lowering `MaxCandidates`.** `MaxCandidates` (5) also limits companies that
   share a name and industries; it was left alone and a separate limit (3) was added for typo candidates.
3. **Unknown symbol on the monthly sales trend route.** That route answers before the frame is executed and has
   its own no-data reply, which names the word and explains coverage (BUG-019). It was kept; requirement 14's
   reply applies on the other routes. Backlog.
4. **Grounding reaches the gate, not every caller.** `MonthlyProductTrendIntentRules` is also called from the
   billing operation selector, follow-up services and legacy workflow branches; they have no catalog and use the
   positional rule plus the request-word list. Backlog.
5. **Catalog companies are added to model spans** (and words that look like a mistyped symbol, when no company is
   known), beyond re-typing existing spans: without this a model span such as «فغدیر رو» resolved to nothing.
6. **Words before the trend phrase are not a product** when the company is known from the catalog
   («ممنون میشم روند فروش فغدیر …»). Found by the AC-02 table.
7. **`appsettings.Production.json` does not exist in the repository** (task 1.4). Production needs no new key:
   the defaults are in code. To change one on the server: `CanonicalEntityResolution__AutoCorrectEnabled=false`.
8. **The "not found" word** is now the first company mention of the question, not its first mention of any kind
   (which could be the product).
9. **Task 6.1** logs through the workflow logger; `SemanticDialogueEvent` already records `EntityResolved` /
   `EntityAmbiguous` / `EntityNotFound` per turn and was not extended.
10. **CyclicalWaves chat mode has its own catalog loader.** In that mode the entity resolver reads
    `cyclicalwaves."Tickers"`, never `Companies`. `CyclicalWavesV2SymbolCatalogLoader` builds the catalog from the
    active tickers (name = ticker; the provider publishes no names) and replaces the default loader in that mode.
    Found by the Feature 148 tests, which assert that no other table is read.
11. **`CatalogRefreshMinutes = 0` is allowed** and reloads the catalog on every call (no caching). The integration
    test hosts use it, because their tests add companies while the host runs. Production keeps 15.

## Changed expectations in existing tests

- `AiFacadeV2EndpointTests.V2AiQuery_UnresolvedMonthlySalesQuery_ReturnsDeterministicPersianMessage`: the
  expected reply is now «نماد «ناموجود» را در فهرست نمادها پیدا نکردم.» (requirement 14: the reply names the word
  that was not found). The old reply was the generic «نماد یا شرکت … پیدا نشد».
- `AuthenticationEndpointTests` (base configuration of the API test hosts): adds
  `CanonicalEntityResolution:CatalogRefreshMinutes = 0` (deviation 11). No assertion changed.

## Verification

No test calls a real LLM; model proposals come from fakes.

### Test results (2026-12-02, `-c Release`)

| Suite | Result |
|---|---|
| Unit (`FinancialCopilot.UnitTests`) | 5,756 passed, 4 failed. Two are the baseline `Feature141DeveloperUatAuthorizationTests` rows. `OptionPractice174WorkerTests.EndOfDay_FollowsASnapshotWhenSwitchedOn` and `TelegramMonthlyReportRecognizer133Tests.Corrected_channel_caption_extracts_kaveh_and_ignores_fiscal_year_end` pass when run alone (22/22); they fail only under full-suite load. Feature 178 tests: 80/80 (also on the commit built alone, without other uncommitted work). |
| Integration (`FinancialCopilot.IntegrationTests`) | 1,343 passed, 159 skipped, 1 failed: `TelegramFinancialStatement143EndToEndTests.Gateway_post_with_auto_backfill_disabled_is_claimed_without_provider_requests`, which also fails on the committed code (HEAD `6ab614f6`) and passes when run alone. Feature 178 endpoint tests: 6/6. |
| Architecture (`FinancialCopilot.ArchitectureTests`) | 41/41. |
| Frontend | `npm run build` green; `npm run typecheck` 37 errors, equal to the baseline; Feature 178 tests (`entity-correction-notice.test.tsx`) 4/4; lint clean on the changed files. The full Vitest run has failures outside this feature: the quarterly table digits in `markdown-message.test.tsx` (BUG-083 work of another session), «بیش از یک محصول…» in `monthly-product-trend-chart.test.tsx` (the `message-list.tsx` diff of this feature only adds the notice when `entityCorrection` is set), `fa-terminology` on other files, `industry-comparison`, and three browser `.mjs` scripts. |

Found during the runs and fixed:

- The grounding veto discarded a model proposal that named no product at all («تولید گندله کگل چقدر بوده؟» in
  CyclicalWaves mode, Feature 148 Q10). It now fires only when a span the model typed as the product is a catalog
  company. Regression test `ModelProposalThatNamesNoProduct_IsKept`.
- The cached catalog did not see companies that integration tests add at runtime (deviation 11).
- CyclicalWaves mode read the `Companies` table for the catalog (deviation 10).

The comparison run on the committed code ran while three other test runs shared the machine and had 113 failures
mostly from load; it was used only to show that a current failure also fails without this feature.
