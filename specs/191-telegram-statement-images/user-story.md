# User Story: Financial statement answers as images in Telegram

## Feature Folder

`191-telegram-statement-images`

## Layers / Area

Layers: backend | frontend | telegram-gateway | ops
Area: Telegram

## Priority

P1

## Complexity

M

## Depends On

None

## References

- `specs/191-telegram-statement-images/design-proposal.md` (approved at Gate A)
- Web images: `src/frontend/src/components/app/quarterly-financial-table-image.ts`,
  `balance-sheet-report/balance-sheet-report-image.ts`, `cash-flow-report/cash-flow-report-image.ts`, `png-brand.ts`
- Web typed-result rules: `src/frontend/src/components/app/message-list.tsx` (typedQuarterly / typedBalanceSheet / typedCashFlow)
- Telegram: `TelegramAssistantResponseRenderer`, `TelegramMonthlyTrendChartRenderer`, `MonthlyTrendBrowserText`,
  `TelegramGatewayClient`, gateway `TelegramApiClient`
- Contracts: `FinancialStatementTableResult` (`QuarterlyResult`, `BalanceSheetReport`, `CashFlowReport`)
- Ops: `docker/api.Dockerfile`, `docker/telegram-gateway.Dockerfile`, memory note on gateway deploy (Linode)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user in Telegram,
I want the quarterly report, balance sheet and cash flow answers as the same picture the web «دانلود تصویر» button makes,
so that I can read them; today they arrive as broken markdown tables with `<br>` tags.

## Scope

- The three answers of the «صورت‌های مالی» group: quarterly income statement (general and banking), balance sheet,
  cash flow statement, when the response carries the typed result the web renders as a card.
- The picture is drawn by the web's own drawing code, run in the API container's headless Chromium.
- Caption: title, period and unit, plus the suggested-action buttons.
- A picture too large for a Telegram photo goes out as a PNG file (document).
- If the picture cannot be made, a readable text fallback (no `|` table, no `<br>`).

## Out Of Scope

Other table answers (ratios, value search, multi-company statement comparison), web UI changes, the mobile web.

## Acceptance Criteria

- [ ] AC1: «عملکرد مالی فصلی فولاد» in Telegram sends one photo whose content equals the web download PNG for the same
      typed result (same drawing function, same chart setting `QuarterlyFinancialTable:ShowChart`; banks always with chart).
- [ ] AC2: «صورت وضعیت مالی فاذر» sends the web balance-sheet download picture (default view, no comparison column).
- [ ] AC3: «جریان وجه نقد اخابر» sends the web cash-flow download picture.
- [x] AC4: The caption has the title, period and unit lines only, plus the same suggested-action buttons as today, and fits
      1024 characters; no `<br>` and no `|` appears in any message.
- [ ] AC5 (switch `TelegramStatementImages:DocumentDeliveryEnabled`, off until the gateway is redeployed): When the PNG is over 10 MB, or width + height > 10000 px, or the aspect ratio > 20, it is sent with
      `sendDocument` as `<symbol>-<kind>.png` with the same caption and buttons.
- [x] AC6: When the bundle is missing, Chromium is busy beyond its wait, times out (20 s), or returns no valid PNG, a
      warning is logged with the statement kind and failure reason, and a text fallback without `|` or `<br>` is sent.
- [x] AC7: The web «دانلود تصویر» buttons produce the same file as before (existing frontend tests and browser PNG
      scripts pass unchanged).
- [x] AC8: The rendered page loads nothing from the network (CSP `default-src 'none'`, all script/fonts/data inline).
- [x] AC9: The monthly trend Telegram image works as before (shared browser runner refactor keeps its behavior).

## Assumptions

- Telegram answers are rendered in the API container (as `TelegramAssistantController` runs there), which already has
  `chromium-headless-shell`.
- The gateway on the Linode host must be redeployed for AC5. The gateway, not the API, sends the reply, so the API cannot
  see a failed send: while `TelegramStatementImages:DocumentDeliveryEnabled` is off (default), a picture too large for a
  photo is not attempted and the text fallback of AC6 is sent.
