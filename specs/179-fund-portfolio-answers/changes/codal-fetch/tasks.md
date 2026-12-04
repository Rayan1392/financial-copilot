# Tasks: Fetch Fund Portfolio Reports from Codal

Status: Gate B: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه»: design and plan with the recommended answers 1a, 2a, 3a)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch`

## Before Starting

- [x] Gates A and B recorded (see `design-proposal.md` and this file).
- [x] `Depends On`: 179 released; BUG-100 on PR #8 (this branch is stacked on it).
- [x] Codal endpoints verified on 2026-12-04 (design proposal, Discovery).

## Implementation Tasks

- [x] 1. Application `CodalFetch/`: contracts and ports (`ICodalFundDisclosureSource`, `ICodalFetchStore`), `CodalPortfolioTitle`, `CodalAttachmentFundResolver`, `CodalJalali`.
- [x] 2. `CodalFetchRunner` (letters → attachments → fund → preview/confirm, settled keys, correction replace, cap, budget, stop on block), `CodalFetchCycle`, `CodalFetchAdminUseCases`.
- [x] 3. Infrastructure `Codal/`: `CodalFundDisclosureClient` (paced, timed out, bounded retries, size limits, host check), `CodalSearchParser`, `CodalAttachmentPageParser`, `CodalFileName`, `CodalFundPortfolioOptions` (validated at startup).
- [x] 4. Persistence: `InvestmentFunds.CodalSymbol`, `FundPortfolioCodalFetchRuns` (one active run index), `FundPortfolioCodalFetchItems`; `EfCoreCodalFetchStore`; migration `AddFundPortfolioCodalFetch`.
- [x] 5. Worker `CodalFundPortfolioFetchWorker` (10 s cycle, recover then run queued).
- [x] 6. API `FundPortfolioCodalFetchController` (`runs`, `runs/latest`, `runs/{id}`, `funds`, `funds/{id}/codal-symbol`).
- [x] 7. Frontend: `CodalFetchPanel` on `/admin/fund-portfolio`, `CodalSymbolEditor` on the fund page, `fund-portfolio-codal-client.ts`.
- [x] 8. Configuration: `CodalFundPortfolio` in API and Worker `appsettings.json` (off), `.env.example`.
- [x] 9. Docs: `docs/fund-portfolio-source-policy.md`, `CHANGELOG.md` `[Unreleased]`, `specs/README.md`.

## Tests

- [x] Unit `tests/FinancialCopilot.UnitTests/CodalFundPortfolioFetchTests.cs` (25): AC-01 to AC-05.
- [x] Vitest `src/frontend/src/components/admin/__tests__/codal-fetch-panel.test.tsx` (4): AC-06; admin page and fund page tests mock the new client.

## Definition Of Done

- [x] Build green; unit (`Fund*`, `Codal*`), architecture and `components/admin` tests green.
- [x] Migration generated; snapshot diff has only the new column and tables.
- [ ] Deploy: run the migration, set `CodalFundPortfolio__Enabled=true` in the server `.env`, `docker compose up -d api worker`.
- [ ] AC-07 by the owner after release.
