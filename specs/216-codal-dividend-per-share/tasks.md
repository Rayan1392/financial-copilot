# Tasks: Automatic DPS from Codal

Status: Gate A: Approved by Kamran on 2026-12-17. Gate B (phases 1–3): Approved by Kamran on 2026-12-17 17:58 UTC (card «تأیید فازهای ۱ تا ۳»). Phase 1 implemented. Phase 4 gets its own plan after OQ-614.

## Feature Folder

`216-codal-dividend-per-share`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done.
- [ ] Read `user-story.md`, `design-proposal.md` and the references.
- [ ] OQ-607 fixtures are in `tests/FinancialCopilot.UnitTests/Fixtures/Codal/Dividends/` (blocks tasks 1.4–1.6 tests only).

## Implementation Tasks

### 1. Phase 1 — shared Codal gateway, parser (PR 1)

- [x] 1.1 Extract `CodalGateway` (Infrastructure/Financial/Codal/) from `CodalFundDisclosureClient`: `HttpClient`, pace,
      retry, verification-page cool-down, failure mapping, host check. Add `CodalRequestPriority { High, Low }` to the
      gate (Low waits while any High waits). One `AddHttpClient<CodalGateway>` registration; the port adapters become
      plain scoped classes using it.
- [x] 1.2 `CodalListQuery`: one builder for the search query (LetterType, optional FromDate/ToDate, Symbol, page) with
      the owner's verified parameter set; fund (8) and catch-up (58) lists use it; their URLs stay byte-identical
      except the documented additions (test).
- [x] 1.3 The gateway reads the existing `CodalFundPortfolio` URLs and limits (no config rename, no `.env` change).
- [x] 1.4 `CodalAssemblyTitle.TryParse` (Application): fiscal year end + «اصلاحیه» from ن-۵۲ titles.
- [x] 1.5 `DisclosedNumber.Parse` (Domain value parsing, pure; named for the disclosed value, not the source): digits, separators, decimal, parentheses, dashes.
- [x] 1.6 `CodalAssemblyDecisionParser` (Infrastructure, HtmlAgilityPack): DPS, EPS, capital, total dividend by row
      label + `_Span1` id suffix; `FormSignature` per known layout; statuses `Parsed / DpsRowMissing /
      ValueUnreadable / FormUnrecognized`; verification page → throttled (BUG-104 path).
- [x] 1.7 `ICodalDividendLetterSource` port (Application) + adapter: `ListAsync(window, page)`, `ReadLetterAsync(url)`
      at Low priority; letter host must be codal.ir.

### 2. Phase 2 — storage and daily job (PR 2)

- [ ] 2.1 Domain: `CompanyDividend` aggregate (`ApplyCodal`, `OverrideManually`, `RevertToCodal`), value objects
      `Dps`, `JalaliFiscalYearEnd`, `CodalTracingNo`, `DividendCheck` (par 1,000, tolerance 0.5% or 1 M rial).
- [ ] 2.2 Rows, configurations and migration `Feature216CodalDividends` (5 tables, keys and indexes per design §3).
- [ ] 2.3 `CodalDividendLetterMatcher`: normalize, aliases, ambiguity-aware `ResolveAsync`, company-name check for
      subsidiaries → `Matched / UnknownSymbol / Ambiguous / SubsidiaryOfParent`.
- [ ] 2.4 `CodalDividendRunner`: list window newest first → skip known TracingNo → match → read → parse → check →
      apply; counters; parser-breakage threshold (≥ 30% of ≥ 10) fails the run and sets the daily pause flag.
- [ ] 2.5 Store: `EfCoreCodalDividendStore` (runs with lease, windows, letters, dividends, review state).
- [ ] 2.6 Worker `CodalDividendWorker`: recover abandoned, queue scheduled run (20:00; season 14:00+20:00; windows 7/14
      days), run queued; pause while a fund portfolio run is queued/running; block back-off 30 min → 4 h.
- [ ] 2.7 Options `CodalDividends` (Enabled, Schedule, SeasonMonths, WindowDays, BackfillEnabled, CheckTolerance,
      RawBodyRetentionDays=90) validated on start; `.env.example` and `docker-compose.yml` mappings, off by default.
- [ ] 2.8 Raw body retention cleanup (keep for open review rows).

### 3. Phase 3 — admin and backfill (PR 3)

- [ ] 3.1 Backfill: fiscal-year range → monthly windows, stop/resume, resume at window + page after a crash.
- [ ] 3.2 `AdminDividendsController` (admin policy) with the routes in `user-story.md`; use cases in Application.
- [ ] 3.3 Review actions incl. `map-symbol` (writes `CodalSymbolAliases`, re-processes from stored body) and `reparse`.
- [ ] 3.4 Coverage query: eligible companies without a `CompanyDividends` row for their latest fiscal year, with reason.
- [ ] 3.5 Frontend: `routes/admin_.data.dividends.tsx`, `components/admin/dividends-page.tsx` (5 tabs with `opsTabsTrigger`),
      drawers, filters, paging; link in the admin data index.
- [ ] 3.6 Docs: `docs/codal-dividends.md` (source, schedule, switches, runbook), `docs/domain-glossary.md` (DPS,
      ن-۵۲ letter), handoff switch table, `specs/README.md` index.

## Tests

- [x] Phase 1: gateway priority + pace (fake time), list query URLs, title parser, number table,
      decision parser on real fixtures (AC-3…AC-6), existing fund/catch-up tests unchanged.
- [ ] Phase 2: aggregate rules (AC-7…AC-10), matcher cases (ي/ك, alias, ambiguous, subsidiary), runner with fake
      source (skip, breakage threshold, block pause), PostgreSQL integration test for unique keys, architecture tests.
- [ ] Phase 3: backfill resume, stop latency, controller authorization, review actions audit, coverage; Vitest for page
      logic; browser check script for the tabs.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [ ] Frontend (phase 3): `npm run lint`, `npm run test`, `npm run build` green; no new type errors.
- [ ] Acceptance criteria of the phase checked.
- [ ] Reference docs updated.
- [ ] Switches off: no CHANGELOG line until the owner turns them on (phase 3 adds the admin line then).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
