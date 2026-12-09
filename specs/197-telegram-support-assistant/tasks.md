# Tasks: Telegram AI support («پشتیبان هوشمند تلگرام»)

Status: Gate A: Approved by Kamran on 2026-12-09 — Gate B: Approved by Kamran on 2026-12-09 (card «تأیید پلن»); implemented 2026-12-09, switches off

## Feature Folder

`197-telegram-support-assistant`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `194-help-assistant` is done (released) and its admin-review change (PR 101) is on develop.
- [x] Read `user-story.md`, the references it lists, and `docs/deployment/deploy-develop-to-vps.md`.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Delivery: 3 PRs into develop, both switches off

### Slice 1 — shared assistant + API + database (PR 1)

- [x] 1.1 `HelpAsker` value object (SignedIn / Conversation) and `HelpAskRequest(HelpAsker …)`; `UserKey` from the
      asker; web controller passes `SignedIn` (key bytes unchanged — test with a fixed salt/id).
- [x] 1.2 `HelpChannels.TelegramSupport`; `HelpAssistantOptions.TelegramSupport` (`Enabled`, `DailyLimitPerChat` 20,
      `HumanReplyPauseHours` 12, `HistoryMinutes` 60, `PublicSiteUrl` https://sapioai.ir, validation);
      `IsChannelEnabled(channel)`; `AskAsync` uses it and the channel's daily limit.
- [x] 1.3 `HelpAssistantPrompt.Build(…, channelNote)`: optional note message after the corpus; Telegram note text.
- [x] 1.4 `HelpAssistantInteraction` + row: `ConversationKey`, `SourceMessageId`; `IHelpAssistantInteractionLog`
      gains `FindBySourceAsync` and `RecentTurnsAsync(conversationKey, since, max)`; unique-violation → treated as
      duplicate.
- [x] 1.5 Domain `SupportConversation` aggregate (+ `SupportConversationId`, `SupportAiState`) with
      `RecordCustomerMessage`, `RecordHumanReply`, `MarkNeedsHuman`, `Pause`, `Resume`, `CanAutoReply(now)`;
      `ISupportConversationRepository`.
- [x] 1.6 `TelegramHelpAnswerRenderer` (escape, path links, related links, split ≤ 4096).
- [x] 1.7 `AnswerTelegramSupportMessage` use case (FR-6, FR-7, FR-8, FR-10, FR-17 burst).
- [x] 1.8 Infrastructure: EF configuration, repository, migration `AddTelegramSupportConversations`, retention of idle
      conversations; DI wiring.
- [x] 1.9 API: `TelegramSupportController` (`ApiClientOnly`), contracts, structured log line; docker-compose/.env.example
      mappings `HELP_ASSISTANT_TELEGRAM_SUPPORT_*`.
- [x] 1.10 Tests: unit (asker key, channel matrix, prompt note, aggregate, renderer, use case incl. duplicate/paused/
      human/bot/non-text/isolation/window/NotInGuide/limits/off); integration (migration, unique-index dedupe with two
      concurrent requests, endpoint auth, off → empty); F194 tests unchanged.

### Slice 2 — gateway support worker (PR 2)

- [x] 2.1 `TelegramSupportSettings` (section `TelegramSupport`: `Enabled`, `BotToken`, `OwnerTelegramUserId`,
      `OffsetFilePath`, `IdempotencyFilePath`, startup validation only when enabled).
- [x] 2.2 `TelegramApiClient` parametrised by token (named instance for main/support; main behaviour unchanged);
      `getUpdates` with configurable `allowed_updates`; `GetBusinessConnectionAsync`; optional
      `business_connection_id` on `SendMessageAsync` / `SendChatActionAsync`; `retry_after` read on 429.
- [x] 2.3 Business update models (`BusinessConnection`, `business_message`, `sender_business_bot`, deleted messages).
- [x] 2.4 `SupportBotPollingWorker`: connection cache + check (FR-12), classification (FR-13), coalescing (FR-15),
      typing + API call + part delivery with idempotency (FR-14), bounded retries (FR-16), own offset file.
- [x] 2.5 `PrimaryApiClient.HandleSupportMessageAsync` (same auth headers).
- [x] 2.6 Gateway compose/.env.example: `TELEGRAM_SUPPORT_*`, state dir `…/telegram-gateway/support/`.
- [x] 2.7 Tests: classification, foreign connection dropped, connection id on every send, coalescing, retry bounds,
      idempotent re-delivery, main worker's `allowed_updates` unchanged, worker idle when off.

### Slice 3 — admin tab + docs (PR 3)

- [x] 3.1 Admin API: conversations list (filters, paging ≤ 50), pause/resume (audited log line), `channel` filter on
      interactions, per-channel totals on summary.
- [x] 3.2 Frontend tab «پشتیبانی تلگرام» in `help-review-page` (compact table, filters, chips, actions), channel
      filter on questions tab, per-channel usage on overview; Vitest.
- [x] 3.3 Docs: activation steps (BotFather Business Mode, Telegram Business → Chatbots, gateway/API `.env`, staging
      checks A-1…A-4, rollback) in `docs/deployment/deploy-develop-to-vps.md`; switch row in `docs/handoff.md`;
      `specs/README.md` index entry.
- [ ] 3.4 Screenshots of the tab (light/dark, desktop/phone) in `/mnt/project-files/telegram-support/`.

## Rollout (after merge, owner)

- [ ] R1 Release API (migration runs; switch off). Redeploy gateway on Linode via RC (worker off).
- [ ] R2 Business Mode + connect bot to `@SapioAI_Support`; set gateway and API `.env`; recreate gateway and api.
- [ ] R3 Staging check A-1…A-4 from a second Telegram account; then CHANGELOG `Added` line in the next release.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
      (2026-12-09 cloud run: architecture 58/58; unit 7732/7736, the 4 failures are Feature141 UAT ×2 and
      TelegramAssistantResponseRenderer089 ×2, untouched code that fails the same way in this environment;
      integration Telegram/HelpAssistant/197 filter 45/45.)
- [x] `dotnet ef migrations has-pending-model-changes --context ConversationDbContext` reports none.
- [x] Frontend: `npm run lint`, `npm run test`, `npm run build` green; no new type errors.
      (Touched files lint-clean; whole-repo lint and 4 vitest failures are pre-existing on develop.)
- [ ] Acceptance criteria AC-1…AC-13 checked (AC-1/3/8 also in staging).
- [x] Reference docs updated; no CHANGELOG line while the switches are off.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
