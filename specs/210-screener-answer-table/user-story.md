# User Story: Screener answer table — one shell, no sideways scroll, pages of 10

## Feature Folder

`210-screener-answer-table`

## Layers / Area

Layers: frontend | backend | database
Area: Scanner | Billing

## Priority

P1

## Complexity

L

## Depends On

116-ai-sales-growth-symbol-scanner, 199-technical-analysis, 204-sapio-data-mcp (all on develop)

## References

- `specs/210-screener-answer-table/design-proposal.md` (approved at Gate A, 2026-12-16)
- Mockups: project files `screener-table/screens/` (desktop/tablet/phone, light/dark), source `screener-table/mockup-source/`
- Frontend: `src/frontend/src/components/app/message-list.tsx` (`ScannerResultTable`, `SalesGrowthTableStatus`, `formatScannerCell`),
  `src/frontend/src/components/app/technical-screen-card.tsx`, `src/frontend/src/components/app/follow-symbol-button.tsx`,
  `src/frontend/src/lib/chat/use-chat-thread.ts` (`changeScannerPage`), `src/frontend/src/lib/chat.functions.ts` (`ScannerTable`)
- Backend: `Application/Scanner/ExplainableAnswerServices.cs` (`BuildSalesGrowthExplanation`),
  `Infrastructure/Financial/Scanner/EfCoreScannerExecutionService.cs` (HardCap 500, in-memory paging),
  `Application/FinancialData/Technical/Screen/TechnicalScreenQuery.cs` (Skip/Take, MaxTake 100),
  `Application/AI/Orchestration/MarketScreenBillingPolicy.cs`, `TechnicalOverview/TechnicalScreenCapability.cs` (credits),
  `Infrastructure/Conversations/Persistence/OptionSelectionSnapshotPersistence.cs` (snapshot pattern to follow)
- Open questions: OQ-513 (screen credits), OQ-558–OQ-560 (this spec)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who asks for a filtered list of shares (sales growth, P/E, RSI, volume, combined),
I want a compact, readable table that fits my screen and shows 10 rows at a time with an inexpensive «next 10»,
so that I can scan the best candidates quickly on phone or desktop and pay only for the rows I open.

## Scope

- One screener shell for the F116 sales-growth, P/E-P/S scanner and F204 expression-screen answers; the F199 technical
  screen card gets the same header, footer and paging.
- No horizontal scroll at any width (owner's Gate A condition).
- 10 rows per page; «۱۰ نماد بعدی · ۲ اعتبار» appends the next rows to the same card, read from a saved screen snapshot.
- Shorter F116 answer text; Jalali month names; billion-toman sales.

## Out Of Scope

- Telegram list paging and layout (OQ-560; backlog if deferred).
- F190 green ranking card, disclosure listing table, admin tables.
- Pushing filters into SQL per page (see design: one evaluation per question).
- A «low base» badge for growth from tiny previous sales (backlog).

## Functional Requirements

1. The shell renders title, subtitle, count, chips (filter, basis, coverage, warnings), rows, unit footnote and paging.
2. Rows: rank, symbol (button that asks the follow-up question), company (hidden when equal to the symbol, truncated),
   up to 4 data columns, a headline badge, a follow icon button. No `.mono` on Persian text; numbers use Dastkhat FaNum.
3. Layout by container width: table from 576 px (≤ 2 data columns) or 768 px (3–4); stacked list below. The card never
   has horizontal overflow; nothing in the chat column gains a horizontal scrollbar.
4. Sales growth: month-named columns, billion toman (one decimal under 1,000), growth badge «▲ ۸۹۰٪» green / «▼» rose with
   a log-scale bar on wide layouts; coverage chip; Jalali period everywhere (no `۲۰۲۶/۱۰`).
5. First answer shows 10 rows. If more exist, the footer shows «۱–۱۰ از N» and «X نماد بعدی · ۲ اعتبار» (X = min(10, rest)).
6. «بعدی» calls a page endpoint for that answer; it returns the next 10 rows from the snapshot, appends them, charges 2
   credits, adds no message to the conversation, and makes no model call. Reloading the conversation shows the rows
   already opened.
7. Snapshot: saved when the answer has more than 10 rows; at most 500 rows; owner-only (tenant + actor); expires after
   7 days. An expired snapshot returns a clear «فهرست منقضی شده؛ دوباره بپرسید» state with a re-ask button (free until asked).
8. Credits: each page after the first costs 2 credits; insufficient credit shows the usual insufficient-credit message and
   appends nothing. A failed page read charges nothing. First-page credits per OQ-558.
9. F116 answer text: one sentence with count, month and basis; period/basis/coverage lines removed from the text
   (Telegram keeps them, since it has no card).

## Data / Schema

- New table `ScreenResultSnapshots` in `ConversationDbContext`: `Id`, `TenantId`, `ActorId`, `ConversationId`,
  `AssistantMessageId` (unique), `Kind`, `StoredRows`, `TotalMatches`, `PagesOpened`, `CreatedAt`, `ExpiresAt`,
  `LastPageOperationId`; index `(TenantId, ActorId)`. Migration `Feature210ScreenResultSnapshots`.
- The rows themselves stay in the assistant message's stored payload (the answer runs once with up to 100 rows); the
  snapshot row only says how many pages the owner opened, so a reload re-renders them without charging.

## Implementation Notes (deviations from the plan, 2026-12-16)

- Rows are kept in the stored assistant message, not in a compressed snapshot payload: the message already stores the
  answer's table, so a second copy would duplicate it. The snapshot table holds the paging state only.
- Row cap 100 (ten pages), not 500: every scanner and screen executor caps a page at 100. The footer says when more
  matches exist than are kept. Raising it is OQ-561.
- Endpoint under the chat API prefix: `POST /api/ai/v1/conversations/{conversationId}/messages/{messageId}/screen-pages`.
- Button text «X نماد بعدی (۲ اعتبار)»: a «·» beside a Persian digit reads as «۰».
- No expired-row cleanup job: a snapshot row is the paging state of its message and is as small as a message row;
  deleting it would let a reload show every stored row. An expired answer shows «منقضی شده؛ دوباره بپرسید» (no re-ask
  button; the user asks again in the composer).
- Partner API clients (`ApiClientId`) and Telegram keep their own paging; only the web chat sends `screenPaging`.

## Acceptance Criteria

- [x] AC-1: Sales-growth, P/E and expression answers render in the new shell in light and dark, matching the mockups.
- [x] AC-2: An automated browser test finds no horizontal overflow in the card or chat column for each answer type at
      every width from 300 to 1000 px (step 10).
- [x] AC-3: No Persian text in these tables uses the mono font; company equal to symbol is not repeated.
- [x] AC-4: Sales values show in billion toman with Persian digits; growth shows a signed, coloured percentage; periods show
      Jalali month names.
- [x] AC-5: The first answer lists 10 rows; «بعدی» appends 10 more in the same card, charges 2 credits, adds no message and
      no model call; total and order match the first answer.
- [x] AC-6: Reloading the conversation shows every opened page without new charges.
- [x] AC-7: Insufficient credit, expired snapshot and read failure each show their own state and append nothing; only a
      successful page is charged.
- [x] AC-8: The technical screen card shows 10 rows and the same «بعدی» paging.
- [x] AC-9: The F116 answer text is one sentence plus any warnings; Telegram text keeps the coverage line.

## Assumptions

- Billion toman matches other Sapio money answers (`salesValueBillionToman`).
- 7-day snapshot life and the 500-row cap are enough for chat use (HardCap is already 500).
- Owner's «۲ اعتبار برای هر ۱۰ تا» applies to every page after the first; the first page follows OQ-558.
