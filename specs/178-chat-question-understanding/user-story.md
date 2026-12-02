# User Story: Chat question understanding — slice 1 (symbol catalog, mistyped symbols, "did you mean")

## Feature Folder

`178-chat-question-understanding`

## Layers / Area

Layers: backend (application, infrastructure, API) | frontend | telegram-gateway (rendered text only)
Area: AI

## Priority

P1

## Complexity

L (slice 1 of a feature of complexity XL)

## Depends On

118, 119, 121, 158 (implemented and released).

## References

- `specs/178-chat-question-understanding/design-proposal.md` (approved at Gate A on 2026-12-02): D1–D6
- `specs/119-canonical-query-entity-and-slot-resolution/`, `specs/158-monthly-sales-coverage-and-entity-resolution/`
  (entity resolution and provider tiers), `specs/121-capability-guidance-and-suggested-actions/` (suggested actions),
  `specs/128-AI-Semantic-Routing-Layer/` (product routes), `specs/POLICY-V1-FREEZE.md`
- `docs/domain-glossary.md` (new terms: symbol catalog, symbol correction), `docs/architecture.md`
- Data model: `FinancialIngestionDbContext.Companies` (`NormalizedCompanyRow`), read only. No schema change.
- Code: `CanonicalQueryEntityResolver`, `CanonicalQueryEntityContracts.cs`, `DeterministicCapabilityInterpreter`,
  `MonthlyProductTrendIntentRules`, `HybridCapabilityInterpreter` (`CapabilityInterpretationGovernance.cs`),
  `ConversationDialogueGate` (`ConversationTaskStateContracts.cs`), `CapabilityGuidanceService`,
  `AiDialogueOutcomePolicy`, `MessagePersistenceFunction`, `TelegramAssistantResponseRenderer`,
  `src/frontend/src/components/app/message-list.tsx`
- Related: OQ-300 to OQ-303

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want my question to be understood when I word it my own way or mistype a symbol,
so that I get the answer on the first try instead of "symbol not found".

## Business Context

Web, `/m` and Telegram users type colloquial Persian («… رو میخوام») and mistype tickers («ثبهسار»). Today the
first fails on a positional rule and the second ends in a fixed "not identified" text with no candidate. Both
users who reported this said the assistant answers only expected wordings. This slice removes the two failure
classes that need no LLM call.

## Scope

- Symbol catalog snapshot with periodic refresh, used by `CanonicalQueryEntityResolver` and by interpretation.
- Company mentions are found by comparing the message with the catalog, not by word position.
- Persian-aware similarity for mistyped symbols.
- Automatic correction under the strict rule below, with a visible notice in the answer.
- "Did you mean" candidate buttons when the rule does not hold.
- Persian guidance text for Persian replies.
- V2 path only.

## Out Of Scope

- LLM prompt upgrades, corrected spans from the model, the second attempt (slice 2).
- Golden-set regression suite and weekly report (slice 3). Only the export of real failed questions is here.
- The early matchers (valuation gauges, options, production and sales, symbol snapshot, technical analysis),
  `CompanyResolverService`, `CyclicalWavesV2CanonicalEntityResolver`, the frontend symbol search endpoint
  (→ `specs/backlog.md`).
- Funds and option contracts in the catalog (OQ-301).
- The Android app (it ignores the new optional field; showing the notice there → `specs/backlog.md`).
- Product-name typos.

## Functional Requirements

### Symbol catalog

1. `ISymbolCatalog` (Application) returns an immutable `SymbolCatalogSnapshot`: for each company its canonical
   id, display symbol, company name, external company id, provider tier, and its normalized keys with their kind
   (ticker, company name, alias). Keys use the existing `QueryNormalization`.
2. The catalog holds the same rows the resolver reads today (`Companies`, all providers, same tiers). No company
   becomes resolvable or stops being resolvable because of the catalog.
3. The snapshot is refreshed every `CatalogRefreshMinutes` (default 15). Concurrent callers during a load share
   that one load. A failed refresh keeps the last good snapshot, logs a warning with the snapshot age, and is
   retried on the next call after a short back-off. A snapshot older than `CatalogMaxStaleMinutes` (default 360)
   is not served; the call fails as a database failure does today. A reload that returns no company while the
   previous snapshot had companies is rejected and logged as an error.

### Grounding

4. Before interpretation, the dialogue gate grounds the message: every word that passes the existing non-entity
   filters, and every contiguous phrase of two to four such words, is compared with the catalog keys. Exact
   matches are *grounded company mentions* with their position.
5. When the message has no grounded company mention, a single word of at least four letters whose best
   similarity to a ticker key reaches the candidate threshold is a *probable company mention*.
6. `DeterministicCapabilityInterpreter` and `MonthlyProductTrendIntentRules` receive the grounding. With a
   grounded or probable company mention, that mention is the company; a word after it is never the company, and
   only words that are not that mention can be the product. Without any, today's behavior is unchanged.
7. A shared list of colloquial request words («میخوام», «می‌خوام», «میخواهم», «می‌خواهم», «بگو», «بگید»,
   «لازم دارم», «میشه», …) is excluded from company and product slots in both places.
8. In `HybridCapabilityInterpreter`, catalog facts outrank model spans: a model span that is exactly a catalog
   company is a company mention; when the proposed capability needs a product and its only product span is a
   catalog company, the proposal is not used and the grounded deterministic interpretation is; the veto is
   recorded as evidence.

### Similarity and automatic correction

9. One `SymbolSimilarity` scorer (Application, pure): Damerau-Levenshtein with reduced cost for confusable
   letters (same shape with different dots, or neighbours on the standard Persian keyboard). The confusable
   table lives in one place and is covered by tests. `CanonicalQueryEntityResolver` uses it.
10. A probable company mention is accepted without asking only when all of these hold:
    - `AutoCorrectEnabled` is on;
    - the typed word has at least four letters and is not in the non-entity vocabulary or the request-word list;
    - the matched key is a ticker or symbol key, not a company name;
    - typed word and key have the same length and differ by exactly one substitution between confusable letters
      or one adjacent transposition;
    - exactly one such symbol exists in the best provider tier, and no other trading symbol of any tier is one
      edit away (changed during implementation from "within one further edit": measured on the catalog, that
      margin rejected the reference example «ثبهسار»; see `evidence/catalog-closeness.md` and OQ-304);
    - the message has no grounded company mention.
    The result is `Resolved` with match kind `typo_corrected`, the typed word and a confidence below 1.
11. In every other case with candidates, the result is `Ambiguous` with at most `MaxTypoCandidates` (default 3)
    candidates ordered by similarity, carrying the typed word. `MaxCandidates` (5) keeps its meaning for
    companies that share a name.

### Reply and guidance

12. An answer whose company was accepted under rule 10 carries `EntityCorrection` (typed word, display symbol,
    company name) in the assistant payload and the API response. Web, `/m` and Telegram show one line with the
    answer: «ثبهسار» را «ثبهساز» در نظر گرفتم.
13. For `Ambiguous` candidates from rule 11, the reply is «نماد «ثبهسار» را پیدا نکردم. منظورتان یکی از این
    نمادهاست؟» and the suggested actions are `ChooseEntity` actions, one per candidate: the label is the symbol
    and company name; the message is the user's question with the typed word replaced by the candidate symbol.
    Choosing one runs as a normal new question. The registered financial source fallback (Feature 141) is not
    tried for such a turn (OQ-303).
14. When no candidate exists, the reply names the typed word: «نماد «…» را در فهرست نمادها پیدا نکردم.»
    On the monthly sales trend route the route's own no-data reply is kept (it names the word too and explains
    coverage, BUG-019).
15. Every "fa" example in the capability registry is Persian (Latin only for ratio acronyms such as P/E).
16. A turn that ends in rule 13 or 14 charges no credit, as today.

## Data / Schema

Read only: `FinancialIngestionDbContext.Companies`. No migration.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/ai/v1/query` (existing) | unchanged | adds optional `entityCorrection { typed, symbol, companyName }` | Additive; absent when nothing was corrected. Conversation history returns the same field. |

## AI Query Path (if any)

V2 only (`specs/POLICY-V1-FREEZE.md`). No new capability or route. Outcomes: corrected symbol → the routed
capability's normal answer plus the notice; candidates → `DisambiguationNeeded` / `entity_ambiguous` with
`ChooseEntity` actions; no candidate → `ClarificationNeeded` / `entity_not_found`. No new reason code.

## UI (if any)

- Web and `/m`: one muted line above the answer block when `entityCorrection` is present. RTL; the typed word
  and the symbol in «». Candidate buttons use the existing suggested-action buttons.
- Telegram: the same line as the first line of the answer text; candidates in the existing «پیشنهادها» list.

## Non-Functional Requirements

- Configuration: section `CanonicalEntityResolution` bound to the existing `CanonicalEntityResolutionOptions`,
  extended with `CatalogRefreshMinutes`, `CatalogMaxStaleMinutes`, `AutoCorrectEnabled` (default true)
  and `MaxTypoCandidates` (default 3); validated on start. Defaults live in code: production images carry no
  `appsettings.json`.
- No database round trip for symbol resolution on a warm catalog. Grounding and resolution of one message stay
  in memory and are bounded: at most 10 mentions, phrases of at most four words.
- Logging: one structured line per catalog load (count, duration, outcome) and per correction or candidate
  reply (typed word, chosen symbol or candidate count, rule result, correlation id). No user identity.
- The resolver's exact and contained-name behavior, provider tiers and ambiguity outcomes do not change.
- Cancellation flows through the catalog load.

## Acceptance Criteria

- [x] AC-01 «روند فروش فغدیر رو میخوام» is routed to `monthly_activity_trend` with company «فغدیر», on the
  deterministic path and when a fake model proposes `product_sales_trend` with product «فغدیر».
- [x] AC-02 For a table of at least twelve colloquial endings and openings («… رو میخوام», «… رو بده»,
  «… لازم دارم», «میشه … رو بگی», …) on at least three routes, the capability and the resolved company equal
  those of the bare wording.
- [x] AC-03 «روند فروش محصولات گرم فولاد رو میخوام» is routed to `product_sales_trend` with company «فولاد» and
  product «گرم»; the existing product routing tests pass unchanged.
- [x] AC-04 «ثبهسار» (one confusable substitution, unique candidate) resolves to «ثبهساز» with match kind
  `typo_corrected`; the response carries `entityCorrection`; web, `/m` and Telegram render the notice.
- [x] AC-05 A typo outside rule 10 (insertion, deletion, two close candidates, company-name key) gives
  `DisambiguationNeeded`, a reply that names the typed word, and at most three `ChooseEntity` actions whose
  message is the user's question with the candidate in place; sending that message is answered for that symbol.
- [x] AC-06 With `AutoCorrectEnabled` off, AC-04's input behaves as AC-05.
- [x] AC-07 A table of at least thirty common words (فروش، سود، رشد، خرید، تولید، قیمت، …) is never corrected to
  a symbol and never offered as a typed symbol.
- [x] AC-08 A message with one exactly matched company and one unmatched word resolves to that company with no
  correction and no candidate reply (today's behavior).
- [x] AC-09 No candidate: the reply names the typed word; a test over the registry finds no "fa" example
  without Persian letters or with Latin words other than the allowed acronyms.
- [x] AC-10 Catalog: N concurrent first calls cause one load; a failed refresh serves the previous snapshot and
  logs; an empty reload is rejected; a snapshot past the stale limit is not served; a warm resolver issues no
  `Companies` query.
- [x] AC-11 `CanonicalQueryEntityResolverTests`, `Feature128SemanticRoutingTests`,
  `Feature150SharedChatRoutingTests`, `MonthlyProductTrendRoutingGateTests` and `CapabilityGuidanceServiceTests`
  pass; any expectation changed by this slice is listed in the implementation report with its reason.
- [x] AC-12 Candidate and not-found turns charge no credit.
- [~] AC-13 (waits for the owner's production export) Replay of the owner's export of real questions: the report states, before and after, how many
  failed questions resolve; no automatic correction in the replay is wrong. (Needs the owner's export.)
- [~] AC-14 (needs a release) Owner check after release on web and Telegram: the two reported wordings and one mistyped symbol.

## Assumptions

- Automatic correction under rule 10 with a visible notice (OQ-300, accepted by the owner on 2026-12-02).
- The catalog holds exactly the companies the resolver reads today (OQ-301, accepted 2026-12-02).
- A turn with typo candidates skips the Feature 141 fallback (OQ-303, accepted 2026-12-02).
- The registry aliases tagged "fa" that are English are not changed here: aliases take part in recognition
  (→ `specs/backlog.md`).
- A ticker list for tests can be taken from the local development database or an owner export; tickers are
  public data.
