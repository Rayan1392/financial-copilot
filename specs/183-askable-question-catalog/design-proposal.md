# Design Proposal: Askable Question Catalog and New-Chat Redesign

Status: Gate A: Approved by Kamran on 2026-12-03

## Feature Folder

`183-askable-question-catalog`

Layers: backend, frontend, telegram-gateway · Area: AI, Conversations, Telegram

## Problem

The new-chat page (`/chat`, and `/m` on the phone) shows one starter card per product capability. The list has ten
cards and cannot keep growing: it no longer covers every answer type, and a long grid confuses the user.

Findings from discovery (2026-12-03):

- "What can I ask?" has three separate owners with three different lists:
  - `src/frontend/src/lib/chat/starter-prompts.ts`: the ten starter cards of web and phone.
  - `AssistantHelpReplyComposer` (Feature 121): five samples in the answer to «چه کارهایی بلدی؟».
  - `TelegramAiAssistantAdapter.HandleCommandAsync`: a fixed `/start` and `/help` text with five other samples, which
    still calls the product "Financial Copilot".
- None of the three lists the fund answers (Features 179 and 180), the option contract analysis, volatility and
  scenario answers (Features 170 and 171), or the production and sales quantity chart (change 077).
- The Telegram bot registers no command menu (`setMyCommands` is never called). The gateway sends inline keyboards
  only, one button per row.

## Approved Design

Visual reference (private artifact of the owner): https://claude.ai/artifact/H4LVQYxUcN4MyCQcKmwdPG

### One catalog

One catalog of askable questions lives in the backend Application layer. Each entry is a question in natural
language, grouped under a topic. The web page, the phone page, the Telegram bot and the assistant help reply all read
it. An entry is listed only while its capability can answer.

### Three rules that keep the product a "just ask" product

1. Every item is a question, not a feature name. Selecting it asks that question.
2. Two levels only: topic, then question.
3. No second search box. The composer stays the only text field.

### Web (`/chat`, empty state)

- A large clickable headline «الان به چه پرسش‌هایی پاسخ می‌دهم؟».
- A summary line under it: the number of questions and topics, and the number of new questions.
- The composer moves to the middle of the column while the chat is empty, and returns to the bottom with the first
  question.
- One row of topic chips under the composer.
- Selecting the headline or a chip opens the catalog in place (no dialog): anchor chips and the topics as sections of
  plain rows, in two columns.

### Phone (`/m`)

- The content sits at the bottom of the screen, near the thumb: headline block, then «دیده‌بان من».
- The catalog opens in a bottom sheet with 56 px rows.
- A «چه بپرسم؟» button next to the composer opens the same sheet, on the home page and inside a conversation.
- The ten-row starter list is removed.

### Telegram

- One new item in the bot's command menu (`setMyCommands`), visible to existing users without sending `/start` again:
  `/ask` — «از ساپیو چه می‌توانم بپرسم؟».
- `/ask` sends the topics as buttons; a topic sends its questions as buttons.
- Catalog and callback identifiers do not depend on the messenger, so a later Bale bot can use the same catalog.

## Decisions Made At Gate A (2026-12-03)

| # | Decision | Outcome |
|---|---|---|
| 1 | Headline text | «الان به چه پرسش‌هایی پاسخ می‌دهم؟» |
| 2 | Composer position on the empty web page | In the middle; back to the bottom after the first question. |
| 3 | Owner of the list | One catalog in the backend, read by web, phone, Telegram and the help reply. |
| 4 | Sample buttons in Telegram | The button runs the question with its example symbol, through the normal question path. |
| 5 | Bot command menu | `/ask` «از ساپیو چه می‌توانم بپرسم؟» and `/credits` «اعتبار من». |
| 6 | Telegram user who has not linked an account | Sees the catalog; a question still needs a linked account. |
| 7 | A «به‌زودی» (coming soon) row | Not shown. |
| 8 | Topic name | «تولید و فروش», not «فروش و تولید» (owner correction). |

## Alternatives Considered

- **Hide everything behind one button.** Rejected: an empty page lowers the rate of first questions. The topic chips
  stay visible and are bounded (topics grow far slower than capabilities).
- **Keep the catalog in the frontend and a second list for Telegram.** Rejected: two owners of one fact; the lists
  have already drifted apart.
- **Tabs per topic.** Rejected: hidden tabs are rarely opened. Sections in one scroll with anchor chips show
  everything and work the same on web and phone.
- **A persistent reply keyboard in Telegram.** Rejected: it appears only after the bot sends a message and takes
  chat space. The command menu is there at once for every user.

## Risks

- A catalog question whose wording does not route to its capability gives a wrong first impression. Mitigation: a
  test per entry where routing is deterministic, and an owner check list for the rest.
- Sample buttons in Telegram run a real question. They follow the normal question path, including its billing.
- Moving the composer changes a page every web user sees. Mitigation: the thread page and the pending state are
  unchanged; tests cover the transition.
