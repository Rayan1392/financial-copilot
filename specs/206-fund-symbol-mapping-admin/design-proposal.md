# Feature 206 — Admin page to see and change fund and portfolio-line symbol mappings

Status: Gate A: Approved by Kamran on 2026-12-14 (OQ-531..534 as recommended)
Date: 2026-12-14 · Requested by the owner (thread "Add admin mapping page for funds")

## Feature Folder   `206-fund-symbol-mapping-admin`
## Layers / Area    backend · frontend — FinancialData (FundPortfolio), Administration
## Priority         P2 (proposed)
## Complexity       M
## Depends On       179-fund-portfolio-answers (monthly import, unresolved-backfill, unlisted-funds, fund-unit-names changes); 205 (IME producers page, UI pattern only)
## References       src/frontend/src/components/admin/ime-data-page.tsx, fund-admin-detail-page.tsx, fund-instrument-picker.tsx, fund-symbol-backfill-panel.tsx; FundSecurityResolver.cs, MonthlyPortfolioImportUseCases.cs (FundLineResolution), EfCoreFundPortfolioImportStore.cs (ReadMappingsAsync, SaveMappings), EfCoreFundSymbolBackfillStore.cs; specs/179-fund-portfolio-answers/changes/unresolved-backfill/, changes/unlisted-funds/

## 1. Why

The owner's words (2026-12-14): the IME «producer → symbol» page works well; the same is wanted for tradable funds:
(1) see the funds themselves as a list and map a fund to its symbol or remove that mapping, and (2) see how company
names inside fund portfolios are mapped to symbols. Automatic matches are welcome, but the admin must be able to see
them and take one off.

## 2. What exists today (checked in code on develop 9b7b434)

**Funds.** `InvestmentFunds` rows carry `FundSymbol`, `TradingInstrumentId`, `CodalSymbol`, `OfficialName`, aliases.
The fund link can already be changed, one fund at a time, on `/admin/fund-portfolio/{fundId}` (instrument picker,
`UpdateIdentityAsync`). There is no list that shows all funds by mapping state, and no "remove the link" action.
A fund without `TradingInstrumentId` is an unlisted fund (unlisted-funds change); the cleanup panel strips its
`FundSymbol` and keeps the Codal symbol.

**Portfolio lines.** Each stored line (`FundEquityPeriodActivities`, `FundEquityPositionSnapshots`) keeps its
`NormalizedSecurityName` and the `TradingInstrumentId` decided at import time. The decision comes from two places:

| Source | Stored where | Visible today |
|---|---|---|
| Saved decision (admin pick at import, «انتخاب دستی», backfill, «نماد بورسی ندارد») | `FundPortfolioGovernedMappings` (one row per name, actor + time) | Only inside import preview / backfill CSV |
| Automatic match (exact name, fund unit, bond numbers, rights, parenthesized symbol) | **Only on the lines** — not saved as a decision; the resolver runs again at every import/reprocess | Nowhere |

Saved decisions win over the resolver; a name with no saved decision is matched again every time. So today an
automatic match **cannot be removed**: clearing the line would be undone by the next reprocess, and the backfill
fills empty lines again.

## 3. Proposal

A new admin page **«نگاشت صندوق‌ها»** at `/admin/data/fund-mapping`, in the «ورود دستی» menu group next to
«پرتفوی صندوق‌ها». Same look as the IME page: compact table, status filter + search, server paging, a side drawer
per row. Two tabs (owner rule: tabs, not stacked sections).

### Tab 1 — «صندوق‌ها»

| Column | Content |
|---|---|
| صندوق | name in reports (official name under it, small) |
| نماد | symbol of the linked instrument, or «—» |
| کدال | Codal symbol when different |
| وضعیت | «نگاشت‌شده» · «بدون نماد معاملاتی» · «نام متفاوت» (fund name and instrument name do not match after normalisation, same idea as IME «Conflict») |
| آخرین گزارش / ماه‌ها | last report month, months on file |

Filters: status, search (name, symbol, Codal symbol). Drawer: current link with instrument name and ISIN,
instrument picker (existing `fund-instrument-picker`) to change it, **«حذف نگاشت»** which turns the fund into an
unlisted fund (old symbol is kept as the Codal symbol or an alias, so Codal sub-fund matching and chat by name still
work — the unlisted-funds rule). Confirmation text says what changes. Uses the existing identity update use case plus
a new "unlink" command; audited.

### Tab 2 — «اقلام پرتفوی صندوق‌ها»

One row per distinct security name found in stored monthly reports (active revisions), grouped server-side.

| Column | Content |
|---|---|
| نام در گزارش | normalized name (raw sample on hover) |
| نماد | symbol + instrument name, or «بی‌نماد» / «نماد بورسی ندارد» |
| منبع | «خودکار» · «دستی» (admin pick) · «تطبیق اقلام بی‌نماد» (backfill) · «حذف‌شده» (new, §4) |
| صندوق‌ها / ردیف‌ها | how many funds and lines carry this name |
| آخرین ماه | latest report month with the name |
| ⚠ | «چند نماد»: the same name sits on different instruments in different reports |

Filters: source, status (نگاشت‌شده / بی‌نماد / نماد بورسی ندارد / حذف‌شده), «فقط چند نماد», search by name or symbol.
Drawer: the funds and months that hold the name; actions:

- **تغییر نماد** — pick an instrument; saved as a manual decision.
- **حذف نگاشت** — the name becomes and stays «بی‌نماد» (§4).
- **نماد بورسی ندارد** — existing decision kind.
- **بازگشت به تطبیق خودکار** — delete the saved decision; the resolver decides again.

Before saving, the drawer shows a preview: "N lines in M reports of K funds change from X to Y". Save applies the
decision **to the stored lines too** (§5), not only to future imports.

## 4. Domain change: an explicit "unmapped" decision

Add a decision kind to the saved mapping (`ResolutionJson`): `Unmapped = true`, no instrument. Read rules:

- `ReadMappingsAsync` returns it as a mapping with no instrument and a flag; `FundLineResolution` treats the name as
  decided (resolver not run) and **unresolved**.
- The «تطبیق اقلام بی‌نماد» backfill skips such names (like it already skips «نماد بورسی ندارد»).
- Reprocess/rebuild of stored reports keep it.
- Base-name inheritance (a variant name taking its base name's decision, BUG-108 rules) applies to "unmapped" the
  same way as to other decisions — see OQ-533.

No schema change: the decision lives in the existing `FundPortfolioGovernedMappings` row (`ResolutionJson`), old rows
read the same. No migration.

## 5. Applying a change to stored reports

One use case `ChangeFundSecurityMapping` (Application) with port methods on the existing backfill store:

1. Validate: instrument exists; expected version (row `ResolvedAtUtc`) still matches → else 409 «این نگاشت را مدیر
   دیگری تغییر داده است».
2. One transaction under the same advisory lock as the backfill (no two writers at once): update
   `FundEquityPeriodActivities` and `FundEquityPositionSnapshots` rows with that `NormalizedSecurityName` (set the new
   instrument or null and the resolution status), upsert/delete the saved decision, write an audit row
   (`FundPortfolioOperationAudits`: actor, name, old → new, line counts, correlation id).
3. After commit: `IFundPortfolioChangeNotifier.FundsChanged()` so fund cards and holder answers (Feature 180) stop
   serving the old link.

Bounded: one name per request; explicit command timeout like the backfill; the list endpoint is paged (max 100) and
grouped in SQL.

## 6. API (DataAdmin policy, AuthenticatedActor rate limit)

- `GET /api/v1/admin/fund-mapping/funds?status=&q=&page=&pageSize=`
- `POST /api/v1/admin/fund-mapping/funds/{fundId}/unlink` (link change reuses the existing fund identity endpoint)
- `GET /api/v1/admin/fund-mapping/securities?source=&status=&conflict=&q=&page=&pageSize=`
- `GET /api/v1/admin/fund-mapping/securities/detail?name=` (funds, months, preview counts for a proposed change)
- `POST /api/v1/admin/fund-mapping/securities/decision` `{ name, kind: instrument|unmapped|noListedSymbol|auto, tradingInstrumentId?, expectedVersion }`

## 7. Out of scope

- Market ETFs that have no fund record in Sapio (OQ-532).
- Showing *which* automatic rule matched a name (exact name, fund unit, …) — the rule is not stored; can be added later
  by running the resolver for the page.
- Bulk actions (select many rows → one decision).
- Non-equity sections (bonds/deposits/commodity certificates) beyond what the equity line tables already hold.

## 8. Risks

- **Wrong unmap hides real holdings** from fund cards and «کدام صندوق‌ها X دارند». Mitigation: preview counts,
  confirmation, audit, «بازگشت به تطبیق خودکار» to undo.
- **Reprocess consistency**: every path that resolves names must read the new decision kind; covered by tests on
  `FundLineResolution`, backfill and rebuild.
- **List query cost** over all stored lines: grouped and paged in SQL; checked on the local prod restore before
  release.

## 9. Open questions for Gate A

| OQ | Question | Recommendation |
|---|---|---|
| OQ-531 | What does «حذف نگاشت» of a portfolio name mean? | (a) The name stays «بی‌نماد» until an admin maps it again (automatic matching is blocked for it). Alternative (b): only clear the current lines and let the next import match it again — that would undo the removal. |
| OQ-532 | Should the funds tab also list market ETFs that have no fund record in Sapio yet? | Not in this feature; backlog. The tab shows the funds Sapio holds reports for. |
| OQ-533 | Does a decision on a base name («آریا دانا») also apply to its variants («آریا دانا ۲») the way saved mappings do today? | Yes, same inheritance rule as today (rights and retired names excluded); the drawer lists the variant names it affects. |
| OQ-534 | Apply a change to stored past reports, or only to future imports? | Stored reports too, with the preview count before saving. |
