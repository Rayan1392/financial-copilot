# User Story: «ارزش صندوق اهرم» and a screen after it (BUG-159)

## Feature Folder

`209-fund-total-assets/changes/size-word-fund-symbol`

## Layers / Area

Layers: backend
Area: AI | FinancialData | cross-cutting

## Priority

P1

## Complexity

S

## Depends On

209-fund-total-assets, 199-technical-analysis (phase 1 screen, P/E-only lists)

## References

- `specs/bugs.md` BUG-159
- `specs/209-fund-total-assets/user-story.md` (requirement 7, one-fund size answer)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/FundPortfolio/FundPortfolioIntentRules.cs`
- `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationTaskStateContracts.cs` (dialogue gate, pending actions)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/AiDialogueOutcomePolicy.cs` (language guard)
- `src/backend/FinancialCopilot.Application/Scanner/LlmSymbolLookupParser.cs`, `LlmScannerQueryParser.cs`

## Story

As a Sapio user, when I ask «ارزش صندوق اهرم چقدر است؟» I want the fund's total assets, and a market list I ask next
(«سهم‌های با P/E زیر ۸») must answer as it does in a new chat. I never want to see an internal English message.

## Context (prod 2026-12-16, admin log)

- «ارزش» is the symbol of «صندوق س ارزش آفرین بیدار». The fund rule saw two funds (ارزش, اهرم) and kept the old route;
  the old symbol lookup asked a clarification whose text was `Metric term 'ارزش' is not recognized in the supported
  catalog.` The language guard took it as Persian (it contains «ارزش»), and the web showed it.
- The gate stored a pending "which company?" disambiguation for the two names. The next turn, «سهم‌های با P/E زیر ۸»,
  skipped the screen rule (it steps aside while anything is pending) and got the guide answer. The same question in a new
  chat answered with 125 symbols (2026-12-15 20:40 UTC).

## Scope

A. A Feature 209 size word (ارزش، حجم، اندازه، بزرگی، aum، size) that is also a fund alias is read as the size word when
   another fund is named in the same message.
B. The technical screen and technical radar rules answer a question they read in full even while a pending
   company/symbol question is open; the pending question is dropped by that turn.
C. A Persian chat never shows an English internal clarification: the two parsers write Persian clarification text, and
   the language guard does not accept text whose letters are mostly Latin as Persian.

## Out Of Scope

- Table pagination and per-10-rows credits (screener table redesign thread).
- Other fund symbols that are everyday words in other rules (backlog row after a catalog scan).

## Acceptance Criteria

- [x] AC-1: With a fund catalog holding «ارزش» and «اهرم», «ارزش صندوق اهرم چقدر است؟» routes to `fund_portfolio` with the
      total-assets-only answer for اهرم, and no pending action is stored.
- [x] AC-2: «صندوق ارزش», «پرتفوی ارزش» and «ارزش» alone still mean the fund «ارزش»; «اهرم و ارزش» (two names, no size
      question) keeps today's route.
- [x] AC-3: After a pending company disambiguation, «سهم‌های با P/E زیر ۸» and «RSI زیر ۴۰» route to `technical_screen`,
      and the conversation has no pending action afterwards.
- [x] AC-4: After a pending company disambiguation, a message the screen rule does not read («اولی») still resolves the
      pending question as today.
- [x] AC-5: For reply language fa, a clarification detail such as `Metric term 'ارزش' is not recognized in the supported
      catalog.` is not shown; the Persian text is shown instead. The two parsers' "not recognized" clarification is Persian.
- [x] AC-6: No migration, no configuration change; build and tests green with no failure outside `specs/test-baseline.md`.

## Assumptions

- "Mostly Latin" = more Latin letters than Persian letters, counting letters only (digits, symbols and spaces ignored).
- The English diagnostic stays available in logs/telemetry (learning signal) unchanged.
