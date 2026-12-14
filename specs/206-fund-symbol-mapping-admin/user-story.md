# User Story: Admin page to see and change fund and portfolio-line symbol mappings

## Feature Folder

`206-fund-symbol-mapping-admin`

## Layers / Area

Layers: backend | frontend
Area: FinancialData | Administration

## Priority

P2

## Complexity

M

## Depends On

179-fund-portfolio-answers (incl. changes unresolved-backfill, unlisted-funds, fund-unit-names)

## References

- `specs/206-fund-symbol-mapping-admin/design-proposal.md` (approved at Gate A, 2026-12-14)
- `specs/179-fund-portfolio-answers/changes/unresolved-backfill/`, `changes/unlisted-funds/`
- Data model: `FinancialProviderDbContext` — `InvestmentFunds` (`InvestmentFundRow`), `FundPortfolioGovernedMappings`
  (`FundPortfolioGovernedMappingRow`), `FundEquityPeriodActivities`, `FundEquityPositionSnapshots`, `FundPortfolioReports`,
  `FundPortfolioOperationAudits`
- Code: `FundLineResolution` (MonthlyPortfolioImportUseCases.cs), `EfCoreFundPortfolioImportStore.ReadMappingsAsync/ReadMapping/MappingJson`,
  `FundSymbolBackfill` + `EfCoreFundSymbolBackfillStore`, `FundAdminUseCases`, `FundAdminController`,
  `src/frontend/src/components/admin/ime-data-page.tsx` (UI pattern), `fund-instrument-picker.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin,
I want one list of all funds and one list of all security names inside fund portfolios, each with its symbol mapping,
so that I can see every automatic and manual mapping and change or remove a wrong one without editing funds one by one.

## Business Context

Fund cards, «کدام صندوق‌ها X دارند» (Feature 180), green-valuation buyers (184) and the MCP fund tools all read the
instrument stored on fund portfolio lines. A wrong automatic match silently puts a holding on the wrong share; today the
admin cannot see automatic matches and cannot remove one (the resolver re-matches it on every reprocess).

## Scope

- New admin page `/admin/data/fund-mapping` «نگاشت صندوق‌ها», menu group «ورود دستی», two tabs.
- Tab «صندوق‌ها»: list funds with mapping status; change the link; remove the link (fund becomes unlisted).
- Tab «اقلام پرتفوی صندوق‌ها»: list distinct security names of stored monthly reports with symbol, source, counts;
  change symbol, remove mapping, «نماد بورسی ندارد», «بازگشت به تطبیق خودکار»; preview and apply to stored lines.
- New saved decision kind "unmapped" honoured by import, reprocess/rebuild and backfill.

## Out Of Scope

- Market ETFs with no fund record in Sapio (OQ-532 → `specs/backlog.md`).
- Showing which automatic rule matched a name.
- Bulk actions; non-equity position tables (bonds, deposits, commodity certificates).

## Functional Requirements

1. **Funds list.** `GET funds` returns every `InvestmentFunds` row with: id, name in reports, official name, symbol,
   Codal symbol, instrument id, instrument name, status, months on file, last period (Jalali). Status:
   `Mapped` (instrument set, names agree), `NameDiffers` (instrument set, normalized fund name and instrument name
   share no core after `FundUnitName.Core`/normalization), `Unlisted` (no instrument). Filters: status, `q` (name,
   official name, symbol, Codal symbol, alias). Server paging, page size ≤ 100, ordered by name.
2. **Change fund link.** Reuses `PUT /api/v1/admin/funds/{id}` (existing rules: instrument exists, not used by another fund).
3. **Remove fund link.** `POST funds/{id}/unlink` sets `TradingInstrumentId = null` and `FundSymbol = null`; the old
   symbol is kept as `CodalSymbol` when that is empty, otherwise added to aliases when not already present (so Codal
   sub-fund matching and chat by name keep working — unlisted-funds rule). Refused (409) when the fund has no link.
   Audited; `FundsChanged()` notified.
4. **Securities list.** `GET securities` groups lines of `FundEquityPeriodActivities` from active monthly-import
   reports by `NormalizedSecurityName`, returning: name, one raw sample, current instrument (symbol, name; the most
   recent report's when several), `instrumentCount` (distinct non-null instruments), fund count, line count, latest
   period, source, decision version. Source: `Manual` (saved decision by an admin), `Backfill` (saved, actor
   "backfill"), `NoListedSymbol`, `Unmapped` (new), `Automatic` (no saved decision, line has an instrument),
   `None` (no decision, no instrument). Filters: source, status (mapped / unmapped-any / no-listed), `multiple=true`
   (instrumentCount > 1), `q` (name or symbol). Server paging ≤ 100, SQL grouping.
5. **Security detail.** `GET securities/detail?name=` returns the funds and months that hold the name (latest first,
   ≤ 200 rows), the saved decision (kind, actor, time), and the variant names that inherit this name's decision
   (base-name rule; OQ-533).
6. **Preview.** `POST securities/preview` with a proposed decision returns: lines, snapshots, reports and funds that
   change, and old → new instrument per group. No write.
7. **Decision.** `POST securities/decision` `{ name, kind: Instrument | Unmapped | NoListedSymbol | Automatic,
   tradingInstrumentId?, expectedVersion }`:
   - `Instrument`: instrument must exist (catalog); saved as a manual decision; lines of the name set to it.
   - `Unmapped` / `NoListedSymbol`: saved decision with no instrument; lines set to null, snapshots `Unresolved`.
   - `Automatic`: saved decision deleted; lines re-decided by the current resolver (same code as import:
     `FundLineResolution`), which may set an instrument or null.
   - Applied to the exact name's lines in all monthly-import reports (active and inactive revisions), plus the
     variant names that inherit it and have no own decision (OQ-533).
   - `expectedVersion` is the decision's `ResolvedAtUtc` ticks (0 when none); mismatch → 409.
   - One transaction under the backfill advisory lock; busy → 409 with the backfill's Persian message.
   - Audit row: event `security-mapping-changed`, actor, name, old → new, counts.
   - After commit `FundsChanged()`.
8. **Unmapped decision is honoured everywhere.** `ReadMappingsAsync` returns it (`FundSecurityMapping` with no
   instrument, `Unmapped = true`); `FundLineResolution` treats it as decided and unresolved (resolver not run); import
   preview shows the name as unresolved with the reason «نگاشت آن را مدیر برداشته است»; backfill skips it like
   «نماد بورسی ندارد»; rebuild/reprocess keep it.

## Data / Schema

No migration. `FundPortfolioGovernedMappings.ResolutionJson` (`MappingJson`) gets an optional `unmapped: true`
(omitted otherwise, so old rows read the same). `InvestmentFunds` columns unchanged.

## API (if any)

All under `api/v1/admin/fund-mapping`, `DataAdmin` policy, `AuthenticatedActor` rate limit.

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `funds` | `status, q, page, pageSize` | page of fund rows + counts per status | FR-1 |
| POST | `funds/{fundId}/unlink` | — | fund row | FR-3; 404 / 409 |
| GET | `securities` | `source, status, multiple, q, page, pageSize` | page of security rows + counts per source | FR-4 |
| GET | `securities/detail` | `name` | holders, decision, variants | FR-5 |
| POST | `securities/preview` | decision body | counts, groups | FR-6 |
| POST | `securities/decision` | decision body | new row + counts | FR-7; 400 / 404 / 409 |

## UI (if any)

`/admin/data/fund-mapping`, component `fund-mapping-page.tsx`, pattern of `ime-data-page.tsx` (PageHeader, ops
table classes, `ToneBadge`, side drawer, Persian digits, RTL, light/dark, phone).

- Tab «صندوق‌ها»: status select (همه / نگاشت‌شده / نام متفاوت / بدون نماد معاملاتی) with counts, search, table
  (صندوق، نماد، کدال، وضعیت، آخرین گزارش، ماه‌ها), drawer: instrument card, `FundInstrumentPicker` + «ذخیره»,
  «حذف نگاشت» with confirm text «این صندوق بی‌نماد می‌شود؛ نماد فعلی به‌عنوان نماد کدال/نام دیگر می‌ماند.», link to the
  fund's page.
- Tab «اقلام پرتفوی صندوق‌ها»: source select (همه / خودکار / دستی / تطبیق اقلام بی‌نماد / نماد بورسی ندارد / حذف‌شده /
  بی‌نماد) with counts, «فقط چند نماد» toggle, search, table (نام در گزارش، نماد، منبع، صندوق‌ها، ردیف‌ها، آخرین ماه، ⚠),
  drawer: decision and who/when, holders list, variant names, actions (تغییر نماد / حذف نگاشت / نماد بورسی ندارد /
  بازگشت به تطبیق خودکار), preview line «N ردیف در M گزارش از K صندوق از X به Y تغییر می‌کند», confirm button.
- Menu row «نگاشت صندوق‌ها» in `data-management-shell.tsx` under «ورود دستی».

## Non-Functional Requirements

- Authorization: DataAdmin only; actor from `ICurrentActorContext`, never from the body.
- Writes: one name per request, one transaction, advisory lock shared with backfill, command timeout as backfill.
- Lists: paged in SQL, page size clamped 1..100; `q` trimmed, ≤ 100 chars.
- Logging: structured log per decision (name hash-free, counts, correlation id); no PII.
- Concurrency: optimistic version on decisions; 409 Persian message.

## Acceptance Criteria

- [ ] AC-1 Funds tab lists all funds with the right status; filters and search work; counts per status shown.
- [ ] AC-2 Changing a fund's instrument from the drawer saves it (same rules as the fund page).
- [ ] AC-3 «حذف نگاشت» on a fund makes it unlisted, keeps the old symbol as Codal symbol or alias, and the fund is
      still found by its Codal symbol in a Codal fetch match test.
- [ ] AC-4 Securities tab lists automatic, manual, backfill, no-listed, unmapped and unresolved names with correct
      source, counts and «چند نماد» flag.
- [ ] AC-5 Preview counts equal the rows that the decision then changes.
- [ ] AC-6 «حذف نگاشت» on an automatically matched name clears its lines and snapshots; a rebuild/reprocess of a report
      that holds it and a backfill dry run keep it «بی‌نماد».
- [ ] AC-7 «تغییر نماد» moves all lines of the name (and inheriting variants) to the new instrument; the fund card and
      the holders query show the new share.
- [ ] AC-8 «بازگشت به تطبیق خودکار» removes the decision and lines get the resolver's result again.
- [ ] AC-9 A stale `expectedVersion` returns 409 and changes nothing; a concurrent backfill returns 409.
- [ ] AC-10 Each fund unlink and security decision writes an audit row.
- [ ] AC-11 Page follows the owner's UI rule (tabs, compact table, filters), RTL, light/dark, phone width.

## Assumptions

- Grouping scans `FundEquityPeriodActivities` of active reports; size checked on the local prod restore before release.
- The «نام متفاوت» heuristic is only a hint, like the IME «Conflict» status.
- Inactive revisions are updated too, so a later re-activation does not bring back the old link.
