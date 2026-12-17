# Change: three-gauges wording reaches the all-green list; retired capabilities never offered (BUG-170)

## Feature Folder   `190-green-valuation-ranking/changes/three-gauges-wording`
## Layers / Area    backend · AI
## Priority         P1
## Complexity       S
## Depends On       190-green-valuation-ranking
## References       [design-proposal.md](design-proposal.md), `specs/bugs.md` BUG-170, `specs/148-cyclicalwaves-v2-independent-financial-data-provider/design.md` (retired routes), `docs/domain-glossary.md`

## Story

As a Sapio user asking for shares whose three valuation gauges are green in my own words, I get the all-green list
(or an honest "not enabled") instead of "this capability was retired".

## Scope

- Retired capabilities are disabled in the conversational capability registry.
- Deterministic gauge keyword rule only for an enabled capability.
- F190 match accepts show/introduce wording and singular «سهمی».

## Out of Scope

- Filtering switch-off (UnavailableForProvider) capabilities out of the catalog.
- Technical-gauge «سبز» screens (F199).

## Acceptance Criteria

1. «سهمی رو نشون بده که سه گیجش در منطقه سبز باشه» matches `green_valuation_ranking` (default order, default count).
2. «سهم‌هایی که هر سه گیجشان سبز است را معرفی کن» and «سهامی با سه عقربهٔ سبز بیار» match it too.
3. «اخابر سه‌سبز است؟», and any message with a fund, holder or buy word, do not match the ranking (unchanged).
4. `GetEnabled()` contains neither `ps_gauge_visualization` nor `symbol_vs_industry_relative_valuation`; the model
   interpretation prompt's allowed codes do not list them.
5. The deterministic interpreter never returns `ps_gauge_visualization` for «گیج P/S فولاد» or any «گیج» message.
6. A frame that still names a retired capability (old saved turn) gets the existing `capability_retired` answer.
7. Build green; tests green with no failure outside `specs/test-baseline.md`.

## Assumptions

- `GreenValuationRanking__Enabled` state in prod is the owner's; with it off the reply is the "not enabled" message.
