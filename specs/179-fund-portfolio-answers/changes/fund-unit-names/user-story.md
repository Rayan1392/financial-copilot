# User Story: Fund-unit holding lines get their symbol (BUG-114)

## Feature Folder

`179-fund-portfolio-answers/changes/fund-unit-names`

## Layers / Area

Layers: backend (no schema change, no data migration)
Area: FinancialData

## Priority

P1

## Complexity

S

## Depends On

None (builds on `179-fund-portfolio-answers/changes/unresolved-backfill`, already shipped)

## References

- `specs/179-fund-portfolio-answers/changes/fund-unit-names/design-proposal.md` (approved at Gate A 2026-12-06)
- `specs/179-fund-portfolio-answers/changes/unresolved-backfill/user-story.md` (resolver rules, backfill)
- `specs/bugs.md` BUG-114; `specs/open-questions.md` OQ-396
- Code: `FundSecurityNameRules` (Domain), `FundSecurityResolver.ResolveFundUnit`, `FundSecurityMatchIndex` (Application)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the admin reviewing a fund's monthly portfolio,
I want a holding line that is another fund's unit («صندوق سرمایه گذاری اهرمی کاریزما -عادی») to get that fund's symbol («اهرم»),
so that fund-unit holdings are counted under the right security and do not pile up in «تطبیق اقلام بی‌نماد».

## Business Context

Reported by the owner 2026-12-06. 36 «واحد صندوق» names (1.58.2 needs-review list) stay without a symbol because the
resolver does not read the TSETMC fund-unit naming: a bare «-عادی» tail, «س.» for «سرمایه گذاری», one-letter type tails
(«-س», «-م», «-ب», «-د») and the catalog's own fund-unit names. The same resolver serves the live import preview and the
backfill of stored lines.

## Scope

- Pure Domain rule `FundUnitName.Core(name)`: the word set of a fund-unit name without framing words and unit-class tail.
- `FundSecurityNameRules.Clean` / fund-unit detection: a «ممتاز» unit line is flagged and left unresolved (OQ-396 a).
- `ResolveFundUnit`: registered fund by core, then exactly one catalog `IRT…` unit by core (board variants dropped),
  then today's rules.
- Unit tests for the reported names and the guard cases.

## Out Of Scope

- Data migration (the owner runs the backfill dry run after release and applies).
- Mapping «ممتاز» units to the traded unit (OQ-396 b, not chosen).
- Catalog gaps (fund units missing from TradingInstruments).

## Acceptance Criteria

1. «صندوق سرمایه گذاری اهرمی کاریزما -عادی» and «صندوق س.اهرمی کاریزما-واحد عادی» resolve to the registered fund «اهرم»
   (rule FundUnit).
2. «صندوق س اهرمی نارنج - واحدهای عادی صندوق» resolves to «نارنج اهرم» when that fund is registered.
3. «صندوق س.مختلط کاریزما-م» resolves to the one catalog fund unit whose name has the same core («مختلط»), with no
   registered fund needed.
4. Numbered board variants («اهرم2», «اهرم3», «اهرم4») are never candidates.
5. A «…-واحد ممتاز» line stays unresolved (reason no candidate / review).
6. Two registered funds (or two catalog units) with the same core give «بیش از یک نامزد», not a match.
7. Share, rights and bond lines resolve exactly as before (existing resolver and backfill tests stay green).

## Assumptions

- Word order does not matter in a core («اهرمی کاریزما» = «کاریزما اهرمی»).
- Framing words dropped: صندوق، س، سرمایه، گذاری، سرمایه‌گذاری، مشترک، سهامی؛ a last one-letter word س/م/ب/د.
- A core with no words left matches nothing.
