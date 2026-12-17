# Change: «برداشت من از پرسش» lines each start on their own line on the web (BUG-168)

Status: Proposed — Gates A+B requested together (bug fix of a shipped feature, owner report 2026-12-17). No material design change.

## Feature Folder   `204-sapio-data-mcp` (phase 4 chat screener, AC-9)
## Layers / Area    frontend · Scanner
## Priority         P2
## Complexity       S
## Depends On       None
## References       `src/backend/FinancialCopilot.Application/AI/Orchestration/MarketScreenTextComposer.cs`, `src/frontend/src/components/app/markdown-message.tsx`, `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAssistantResponseRenderer.cs`

## Story

As a user who runs a market-expression screen in chat, I read how my question was understood as a short list: «برداشت من از پرسش:» and then every «•» item, and the «… نماد بررسی نشد» line, each on its own line.

## Discovery

- `MarketScreenTextComposer.Interpretation` already writes one item per line (`\n` between them).
- The web chat renders the answer as Markdown (`react-markdown` + GFM). In Markdown a single line break inside a paragraph is a soft break, shown as a space, so all lines join into one sentence (owner's screenshot, 2026-12-17).
- Telegram and Bale send the text as it is (MarkdownV2 escaped, Bale converted); line breaks are kept there, so they already show one item per line. No change for them.
- The same join happens in any web answer whose composer writes consecutive «• …» lines (for example the option comparison fallback rows, valuation-gauge «unavailable» lines) when that answer is shown as text.

## Design

Frontend only. Before Markdown rendering, `MarkdownMessage` turns the line break before a line that starts with «•», and the line break right after such a line, into a Markdown hard break. Nothing else changes: lines inside code fences and table rows are left alone; Markdown lists (`- `) and blank-line paragraphs are unaffected; the backend text, Telegram and Bale stay as they are.

Alternative considered: change only `MarketScreenTextComposer` to write a Markdown list (`- `). Rejected: Telegram/Bale would then show «-» instead of «•», and other «•» answers would stay joined.

## Acceptance criteria

1. The interpretation block of the owner's question shows «برداشت من از پرسش:», each «•» item and «۱۲۹ نماد بررسی نشد: …» on separate lines in the web chat (light and dark, phone and desktop).
2. A paragraph with no «•» line renders exactly as before; tables, `- ` lists and code are unchanged.
3. Telegram and Bale text of the same answer is unchanged (one item per line).
4. Frontend unit test covers the block; build, lint and the frontend tests are green outside `specs/test-baseline.md`.

## Risks

- A sentence that starts a line with «•» in some other answer now gets its own line; that is the intended reading of a bullet.
