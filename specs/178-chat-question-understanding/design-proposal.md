# Design Proposal: Chat question understanding — free wording and mistyped symbols

Status: Gate A: Approved by Kamran on 2026-12-02

## Feature Folder

`178-chat-question-understanding`

## Why

Two users reported that Sapio answers only when the question is worded the expected way.

- «روند فروش فغدیر رو میخوام» was answered with "symbol not found" and an English suggestion
  («product sales trend for فولاد»). «روند فروش فغدیر؟» was answered correctly.
- "It seemed confused; it answers the predefined questions well."

A user who gets no answer on the first tries does not come back. The user cannot be told how to ask.

## Findings (code, 2026-12-02)

1. **Positional company rule.** `MonthlyProductTrendIntentRules.ExtractProductAndCompany` takes the last
   non-stop word as the company and the words before it as the product. «میخوام» is not a stop word, so the
   company becomes «میخوام» and the product «فغدیر»; the route becomes `product_sales_trend` and the company is
   not found. Any trailing verb breaks the rule the same way.
2. **The LLM step exists but is blind.** In V2 `HybridCapabilityInterpreter` already sends every message (except
   governed report tables and eight early matchers) to `LlmQueryInterpretationProposalProvider`. Its prompt
   lists capability codes only: no description, no example, no symbol.
3. **The LLM cannot correct a typo.** A model entity span is kept only when its text occurs verbatim in the
   message (`CapabilityInterpretationGovernance.cs`, `message.IndexOf(entity.Text)`).
4. **Fuzzy matching exists but never reaches the user.** `CanonicalQueryEntityResolver` computes plain
   Levenshtein candidates (threshold 0.72) and returns `Ambiguous`. The reply is the fixed text «نام نماد یا
   شرکت به‌طور قطعی مشخص نشد»; the candidates are not named and no caller passes them to
   `CapabilityGuidanceService`, although it can build `ChooseEntity` actions.
5. **No symbol cache.** The resolver loads the whole `Companies` table on every `ResolveMentionAsync` call,
   several times per message. At least seven classes match a symbol from text, each with its own strategy.
6. **English text in Persian guidance.** The "fa" examples of `product_sales_trend` and `product_sales_value`
   are English.
7. **No golden set of real user questions** for routing or entity resolution. Failed turns are stored in
   `Messages.AssistantPayloadJson` (`Outcome`, `OutcomeReasonCode`).

Not established: whether the reported turn used the model proposal or fell back to the deterministic rules.
Only the stored message of that turn can show it. The deterministic path reproduces the reported answer.

## Approved design

Coherence rule kept (`specs/README.md`): the LLM may propose a schema-constrained interpretation; it never
creates entities, routes or capabilities. Every symbol comes from the symbol catalog.

### D1 — Symbol catalog snapshot

One in-memory snapshot of the companies the resolver reads today (ticker, company name, the existing alias
columns, provider tier), with pre-normalized keys. Application owns the port; Infrastructure loads it from
`FinancialIngestionDbContext`. Refreshed on an interval; a failed refresh keeps the last good snapshot and logs;
concurrent callers share one load; an empty reload is rejected.

### D2 — Catalog-first grounding of company mentions

Before interpretation, the message's words and 2–4 word phrases are compared with the catalog. An exact match is
a company mention; its position in the sentence does not matter. Words that match nothing are never a company
by position alone.

### D3 — Persian-aware similarity

One scorer replaces the duplicated plain Levenshtein: Damerau-Levenshtein (adjacent transposition is one edit)
with a lower cost for letters that look alike or are neighbours on the Persian keyboard (ز/ر/ژ, ب/پ/ت/ث,
ک/گ, س/ش, …).

### D4 — Conservative automatic correction

A mistyped symbol is accepted without asking only under a strict rule (one candidate, one same-length edit
between confusable letters or one transposition, at least four letters, a clear margin to the next candidate,
never a common word). The answer says what was assumed («ثبهسار» را «ثبهساز» در نظر گرفتم). Tickers are short
and close to each other, and a wrong automatic correction on financial data is worse than a question.

### D5 — "Did you mean" instead of a dead end

When the rule in D4 does not hold but candidates exist, the reply names the typed word and offers up to three
candidate buttons. A button sends the user's own question with the candidate in place of the typed word.

### D6 — Guidance text

Persian replies carry Persian suggestions only.

### D7 — LLM interpretation upgrades (slice 2; Gate B approved 2026-12-02; implemented 2026-12-02, see `slice-2-question-understanding/ImplementationReport.md`)

The prompt receives each capability's description and examples and the catalog candidates of D2/D3. The model
may return a corrected form next to the verbatim span; it is accepted only when the catalog contains it. One
bounded second attempt runs only when the first outcome is "entity not found" or "capability not recognized":
the model rewrites the question into a canonical wording, which is interpreted once more (time limit, no loop).

### D9 — No internal text on the agent tool path (proposed 2026-12-02 — deferred by the owner until slice 2 is implemented; not approved)

Found with BUG-086: on the `agent_tool_selection` route a tool's internal English clarification («Metric term
'عملکرد' is not recognized in the supported catalog») became the reply, while the agent's Persian answer from
another tool's data was saved in `Content` and never shown. Proposed: a tool's clarification text is never the
reply; when another tool of the turn returned data, that data answers the turn (its card and source; the agent's
prose only when its numbers pass the existing consistency check); otherwise a Persian reply names the word and
offers up to three capability buttons for the company. Planned in `slice-2-question-understanding/`; billing in
OQ-313.

### D8 — Measurement (slice 3)

A fixed golden set built from real failed questions, replayed as a regression test with a fake model; a weekly
count of non-answered turns by reason code.

## Alternatives considered

| Alternative | Decision |
|---|---|
| Add «میخوام» and similar words to the stop lists only | Rejected as the solution: closes one wording, the next verb fails again. A small shared request-word list is still added as defence. |
| Put the full symbol list into every LLM prompt | Rejected: cost on every message; D7 passes only the few catalog candidates. |
| Embedding similarity to example questions per route | Deferred: needs an embedding provider and a maintained example set. |
| Always ask, never correct automatically | Kept as the fallback of D4 and as a switch (OQ-300). |

## Slices

1. **Symbols, no LLM cost:** D1–D6. Planned in `user-story.md` and `tasks.md` of this folder.
2. **Question understanding:** D7. Planned separately; own Gate B.
3. **Measurement:** D8. Planned separately; own Gate B. The export of real failed questions already starts in
   slice 1, as its acceptance evidence.

## Risks

- A wrong automatic correction on an answer that costs credit. Limited by the rule in D4, the visible notice, a
  switch, and a replay over real questions before the switch is on.
- The resolver moves from per-call table reads to the snapshot; exact-match behavior must not change. Guarded by
  the existing resolver and routing tests.
- The early matchers (valuation gauges, options, production and sales, symbol snapshot, technical analysis)
  extract symbols themselves and are not changed in slice 1.

## Open questions

OQ-300 to OQ-303 in `specs/open-questions.md`.
