# Tasks: codal-fetch-resilience (BUG-104)

Status: Gate B: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه», design and plan together)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch-resilience` — design, root cause and acceptance criteria in
[design-proposal.md](design-proposal.md).

## Implementation Tasks

- [x] 1. Application: `CodalSourceFailure.Throttled`, `CodalFetchRunStatus.PartialSuccess`, outcomes `LettersUnavailable`
  and `AttachmentsUnavailable`, `CodalFetchOutcomes.IsSourceFailure`, `CodalFetchSettings.MaxConsecutiveSourceFailures` (3);
  `CodalFetchRunner` records a failed symbol / letter / download and goes on, breaker, `PartialSuccess`, block still stops
  and names the letter.
- [x] 2. Infrastructure: `CodalVerificationPage` (title «تأیید کاربر»), parser and download report `Throttled`; client
  cool-down and bounded retry, then `Blocked`; options `ThrottleCooldownSeconds` (60), `MaxThrottleRetries` (2), pace 2000 ms,
  lease includes the cool-downs; `EfCoreCodalFetchStore` logs every failed row (structured warning). No migration.
- [x] 3. Frontend: labels and tones for the new outcomes and «تمام شد با خطا» in `codal-fetch-panel.tsx` and the client types.
- [x] 4. Tests (fakes only): runner (AC-01 to AC-05), parser and client with a scripted handler; Vitest for the panel.
- [x] 5. Docs: `specs/bugs.md` BUG-104, `CHANGELOG.md` `[Unreleased]`, `docs/fund-portfolio-source-policy.md`, `appsettings.json` (API, Worker).

## Definition of Done

- [x] `dotnet build -c Release` green, 0 warnings.
- [x] Unit tests `Codal*`/`Fund*` (488) and architecture tests (45) green; full unit suite: 4 failures, all also failing on
  clean `develop` in this container (2 `Feature141DeveloperUatAuthorizationTests`, 2 `TelegramAssistantResponseRenderer089Tests`).
- [x] Vitest `components/admin` green (115); `tsc` shows only the known baseline errors, none in touched files.
- [ ] Deploy (no migration): restart `worker` and `api`; a server `.env` override of `CodalFundPortfolio__DelayBetweenRequestsMilliseconds`, if any, should be 2000 or more.
- [ ] AC-06 by the owner in production.
