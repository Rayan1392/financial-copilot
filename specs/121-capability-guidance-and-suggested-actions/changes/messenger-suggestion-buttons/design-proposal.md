# Design proposal — suggestion buttons in Telegram and Bale

Status: Approved at Gate A by Kamran on 2026-12-16 (21:43 UTC, card «تأیید طبق پیشنهادها»; OQ-600..603 as recommended)

## Feature Folder   `121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons`
## Layers / Area    backend|telegram-gateway · Telegram · Conversations
## Priority         P1
## Complexity       M
## Depends On       121-capability-guidance-and-suggested-actions, 089-telegram-ai-assistant-adapter, 202-bale-bot-and-mini-app
## References       `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAssistantResponseRenderer.cs` (`AppendSuggestedActions`), `TelegramAiAssistantAdapter.cs` (`HandleCallbackAsync`, `AnswerQuestionAsync`, `RenderResponse`), `src/backend/FinancialCopilot.TelegramGateway/TelegramGatewayPollingWorker.cs`, `TelegramApiClient.cs` (`Markup`), `ConversationTaskStateContracts.cs` (`FindSelectedActionAsync`), `docs/deployment/bale.md`

## Problem (owner, 2026-12-16)

Answers in the Telegram bot and the Bale bot end with a numbered text list:

```
پیشنهادها:
1. جریان وجوه نقد ساینا — جریان وجوه نقد ساینا
2. گزارش فصلی ساینا — گزارش فصلی ساینا
...
```

Users reply with the number («2»). The number goes to the AI as a new question and the answer is wrong
(«2» is not a symbol or a question). The owner wants each suggestion to be an inline button on the same post;
pressing it asks that suggestion's question exactly as if the user had typed it.

## What exists today (discovery)

- The renderer writes the list as text in `AppendSuggestedActions` (photo caption or last text part). It drops
  `OpenQuestionCatalog` and caps the count (`FollowUpSuggestionPipeline.Maximum…`).
- The gateway already sends inline keyboards: `TelegramAssistantRenderedMessage.Actions` → `reply_markup.inline_keyboard`,
  one button per row, for `sendMessage` and `sendPhoto`. Bale runs the same gateway binary (`bale-gateway`) and
  already shows our pagination / askable-question / alert buttons, so no Bale-specific code is needed.
- Callback routing lives in `TelegramAiAssistantAdapter.HandleCallbackAsync` (prefixes `ask.q.v1:`, `dlp1:`, `tr.`, …).
  Feature 183 askable-question buttons already "run a question as if typed" through `AnswerQuestionAsync`, and the
  gateway answers such callbacks *before* the long primary call so the button stops spinning.
- Every assistant message stores its `SuggestedActions` (`AssistantPayload`), and the web chips send
  `SuggestedActionId` with the message; `FindSelectedActionAsync` checks it (30-minute window, only telemetry
  and context — the question text is what is answered).
- Suggestion ids are long (`quarterly-report:` + 64 hex), so they cannot go into `callback_data` (Telegram limit:
  64 bytes; we keep the same limit for Bale).

## Proposed design

### 1. Buttons instead of the numbered list

- `AppendSuggestedActions` stops writing the numbered list. The renderer returns the same selected suggestions
  as buttons on the **last** part of the answer (the photo when the answer is a picture, else the last text part).
  One button per row; button text = `LocalizedLabel` (Telegram shortens long labels with «…»).
- Existing buttons on that part (analysis offer, «قبلی/بعدی» paging) stay first; suggestion buttons follow.
  Today `RenderResponse` overwrites the first part's actions with the paging buttons; it will append instead.
- The selection rule (drop `OpenQuestionCatalog`, cap by card type) moves into one helper used by both the
  renderer and the callback/number resolver, so "the 3rd suggestion" means the same list everywhere.
- Caption room: removing the list frees ~200–400 characters of the 1024-character photo caption.

### 2. Short, durable callback data

`callback_data = "sg1:" + conversationId(base64url, 22) + ":" + assistantMessageId(base64url, 22) + ":" + index`
→ at most 52 bytes. No new table and no expiry: the question is read from the stored assistant message, so a
button still works days later and after a deploy (unlike the in-memory paging token).

On press the adapter:
1. Parses the data; malformed → short «این پیشنهاد دیگر در دسترس نیست؛ پرسش را بنویسید.» message.
2. Loads the conversation and checks it belongs to this actor and tenant (same rule as the web), then
   `IMessageRepository.FindAsync(conversationId, messageId)`; takes the suggestion at `index` from the shared list.
3. Calls `AnswerQuestionAsync(action.Message, …)` with `SuggestedActionId = action.Id`, i.e. the exact typed-question
   path: same credits, same billing operation id rule (callback id), same conversation binding.

The gateway adds `sg1:` to the "answer the callback first" list (like askable questions and analysis offers),
because a suggestion runs a full answer that can take up to ~90 s.

### 3. Show what was asked

A button press leaves no user message in the chat, so the answer's first line will be
`❓ {question}` (e.g. «❓ جریان وجوه نقد ساینا») — only for answers started from a suggestion button or a number.
(See OQ-601.)

### 4. Number reply fallback (cheap, recommended)

When the whole message is a number 1–9 (Latin, Persian or Arabic digits, optional «.» / «)»), the adapter looks
at the latest assistant message of the chat's bound conversation; if it has that many presented suggestions and
is at most 24 hours old, it answers that suggestion (same path as the button, with the «❓» line). Otherwise the
number goes to the AI as today. This also fixes old posts that were sent before the buttons existed.

## Alternatives considered

| Option | Why not |
|---|---|
| Put the question text in `callback_data` | Persian is 2 bytes/char; most questions exceed 64 bytes. |
| In-memory token (like paging, 15 min) | Buttons die after 15 min and on every API restart; suggestions are tapped later. |
| New table for suggestion tokens | A migration for data we already store on the assistant message. |
| Reply keyboard (buttons under the input box) | Not "attached to the post"; Bale and Telegram show one global keyboard; stale after the next answer. |
| Keep the numbered list as well as buttons | Duplicate text; long captions get cut. Can keep it if the owner prefers (OQ-600). |

## Risks

- Button labels longer than ~35 characters are cut with «…» on phones; the full question is still sent and shown
  in the «❓» line.
- A user who deletes the conversation from the web → old buttons answer «دیگر در دسترس نیست».
- Number fallback could catch a real one-digit message; limited to a bare number and 24 h after a suggestion list.
- Bale: the `callback_data` limit is not documented; 52 bytes is well under Telegram's 64 and our existing
  `ask.q.v1:` ids work on Bale today. Verify on Bale after deploy.

## Release / operations

- No migration, no new config switch (proposed: ship on; OQ-602 if the owner wants a switch).
- Gateway code changes (answer `sg1:` callbacks first): the Linode Telegram gateway image must be rebuilt at release
  (`docs/handoff.md`); `bale-gateway` in the Iran compose is rebuilt by the normal prod deploy.
- CHANGELOG `Changed` line (Persian): suggestions in Telegram and Bale are buttons.

## Open questions

- **OQ-600** Remove the numbered text list once buttons exist? Recommended: remove.
- **OQ-601** Start the answer with «❓ question» after a button/number? Recommended: yes.
- **OQ-602** Behind a switch, or on at release? Recommended: on (no switch); old behaviour is the bug.
- **OQ-603** Number-reply fallback in scope? Recommended: yes, 24 h window, numbers 1–9.

## Acceptance (draft, finalized after Gate A)

1. An answer with suggestions in Telegram/Bale shows one inline button per suggestion on the post (photo or last
   text part) and no numbered list.
2. Pressing a button answers that suggestion's question exactly as if typed (same answer type, same credit),
   including after an API restart and days later.
3. Paging and analysis-offer buttons still appear with the suggestion buttons.
4. Replying «2» within 24 h of an answer with ≥2 suggestions answers the 2nd suggestion.
5. Another user's / another tenant's button data never answers (ownership check).
6. Callback data ≤ 64 bytes for every suggestion (test).
