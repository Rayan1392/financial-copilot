# User Story: «عملیات داده» console redesign

## Feature Folder

`055-frontend-data-management-console/changes/data-operations-redesign`

## Layers / Area

Layers: frontend
Area: Administration

## Priority

P1

## Complexity

L

## Depends On

None (builds on change `037-frontend-admin-panel/changes/admin-sidebar-and-user-filters`, same branch)

## References

- `specs/055-frontend-data-management-console/changes/data-operations-redesign/design-proposal.md` (Gate A)
- `specs/037-frontend-admin-panel/changes/admin-sidebar-and-user-filters/` (sidebar look)
- `docs/ui-copy-glossary-fa.md`
- Components: `src/frontend/src/components/admin/data-management-*.tsx`, `archive-import-page.tsx`,
  `noavaran-current-api-page.tsx`, `stock-market-db-page.tsx`, `cyclicalwaves-v2-page.tsx`, `data-sync-monitor-page.tsx`,
  `reconciliation-page.tsx`
- Backend codes: `CyclicalWavesV2SyncScope`, `CyclicalWavesV2SyncTrigger`, `CyclicalWavesV2SyncRunStatus`
  (`src/backend/FinancialCopilot.Application/FinancialData/CyclicalWavesV2/CyclicalWavesV2SyncRunContracts.cs`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data administrator,
I want the «عملیات داده» console in Persian, with the same navigation as the admin panel, readable run tables and
Tehran times,
so that I can see the state of every data source and act on it without decoding English codes and UTC dates.

## Scope

- Menu, shell and guard of `/admin/data/*` (also used by `/admin/fund-portfolio*`, whose pages are not changed).
- Pages: نمای کلی (with the fund-portfolio block restyled only), ورود آرشیو, رابط فعلی نواوران, پل StockMarketDB,
  CyclicalWaves v2, پایش زنده, تطبیق داده‌ها.

## Out Of Scope

- `/admin/fund-portfolio*` page content, `/admin/getCompanyId` page content, backend, API, permissions.

## Functional Requirements

1. The data shell uses the admin console's dark grouped sidebar, with a back item to `/admin`.
2. Every visible label on these pages is Persian; technical codes appear in Persian per the label table, the raw code
   in a tooltip; unknown codes show the code.
3. Times are Jalali Tehran time; the UTC time is in the tooltip. Cron settings stay UTC and say so.
4. Table headers align with their cells; numbers use tabular digits; dates do not wrap.
5. Risky actions ask for confirmation in a dialog; a running action shows a spinner and disables the others as today.
6. Errors in run rows open in a side panel, not inline.
7. API calls, parameters, polling and permissions are unchanged.

## Acceptance Criteria

- [x] AC-01: The data menu shows the groups and tags of the design; the active page is marked; «بازگشت به پنل مدیریت»
      goes to `/admin`; «دریافت تولید و فروش ماهانه» links to `/admin/getCompanyId`.
- [x] AC-02: CyclicalWaves v2 run rows show Persian domain, trigger and status, Tehran times, separate count columns,
      and an error opens in a side panel.
- [x] AC-03: «رابط فعلی نواوران» is Persian, split into tabs, with aligned tables.
- [x] AC-04: «پایش زنده», «ورود آرشیو», «پل StockMarketDB», «تطبیق داده‌ها» and the guard are Persian.
- [x] AC-05: Import, Freeze, Re-import, full sync and «اجرای اکنون» ask for confirmation before calling the API.
- [x] AC-06: The fund-portfolio block on «نمای کلی» matches the new look and calls the same APIs.
- [x] AC-07: Existing behaviour tests (actions disabled during an active run, error messages) still pass.
- [ ] AC-08: Owner checks the pages on a laptop and a large screen.
