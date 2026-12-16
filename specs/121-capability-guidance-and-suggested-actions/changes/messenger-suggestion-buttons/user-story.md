# User Story: Suggestion buttons in Telegram and Bale

## Feature Folder

`121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons`

## Layers / Area

Layers: backend | telegram-gateway
Area: Telegram · Conversations

## Priority

P1

## Complexity

M

## Depends On

121-capability-guidance-and-suggested-actions, 089-telegram-ai-assistant-adapter, 202-bale-bot-and-mini-app

## References

- `specs/121-capability-guidance-and-suggested-actions/changes/messenger-suggestion-buttons/design-proposal.md` (approved at Gate A, 2026-12-16)
- `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAssistantResponseRenderer.cs` (`AppendSuggestedActions`, `WithGroundedAnalysis`)
- `src/backend/FinancialCopilot.Infrastructure/Authentication/TelegramAiAssistantAdapter.cs` (`HandleCallbackAsync`, `AnswerQuestionAsync`, `RenderResponse`)
- `src/backend/FinancialCopilot.TelegramGateway/TelegramGatewayPollingWorker.cs` (callbacks answered first), `TelegramApiClient.cs` (`Markup`)
- `src/backend/FinancialCopilot.Application/Conversations/ConversationContracts.cs` (`IConversationRepository.FindAsync`, `IMessageRepository.FindAsync`, `AssistantMessagePayload.SuggestedActions`)
- `docs/deployment/bale.md`, `docs/handoff.md` (Linode gateway rebuild)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user in the Telegram or Bale bot,
I want the suggestions under an answer to be buttons on that post,
so that one tap asks the suggested question instead of typing a number that gets a wrong answer.

## Business Context

Users reply «2» to the numbered «پیشنهادها» list; the number is sent to the AI as a question and the answer is wrong.
Suggestions are the main way users discover the next question in the messenger bots.

## Scope

- Inline buttons for the presented suggestions on the last part of an answer (photo or text), Telegram and Bale.
- Callback `sg1:` resolved from the stored assistant message; answered through the typed-question path.
- «❓ {question}» first line on answers started from a suggestion button or a number reply.
- Bare number reply (1–9) to the latest suggestions of the chat's conversation within 24 hours.
- Gateway: `sg1:` callbacks answered before the primary call.

## Out Of Scope

- Web chips (unchanged).
- Editing or removing old buttons after use.
- Reply keyboards.

## Functional Requirements

1. The renderer no longer writes the numbered «پیشنهادها» list (OQ-600). It attaches one button per presented
   suggestion (label = `LocalizedLabel`) to the last rendered part; existing buttons on that part stay first.
2. Paging buttons («قبلی/بعدی») are appended to the first part's existing buttons instead of replacing them.
3. One shared rule picks the presented suggestions (drop `OpenQuestionCatalog`, cap by card type) for the renderer,
   the callback and the number reply.
4. Callback data: `sg1:{conversationId base64url}:{assistantMessageId base64url}:{index}`, ≤ 64 bytes.
5. On `sg1:` the adapter checks the conversation belongs to the actor and tenant, loads the assistant message,
   takes the suggestion at `index` and answers `action.Message` exactly as a typed question, with
   `SuggestedActionId = action.Id`. Missing/foreign/malformed → «این پیشنهاد دیگر در دسترس نیست؛ لطفاً پرسش را بنویسید.» (0 credits).
6. The answer's first part starts with «❓ {question}» for answers started from a button or a number (OQ-601).
7. A message that is only a number 1–9 (Latin/Persian/Arabic digits, optional trailing «.» or «)») answers the
   n-th presented suggestion of the latest assistant message of the chat's bound conversation when that message
   is ≤ 24 hours old and has ≥ n presented suggestions (OQ-603); otherwise the message goes to the AI as today.
8. No switch (OQ-602); behaviour is on after deploy.

## Data / Schema

None. Reads `Messages` (assistant payload) and `Conversations` through existing repositories. No migration.

## API (if any)

No HTTP route changes. Gateway ↔ API contract unchanged (callback data is opaque).

## AI Query Path (if any)

Unchanged: the selected question goes through `IAiQueryOrchestrationService.ExecuteAsync` like a typed message.

## UI (if any)

Telegram and Bale: buttons one per row under the answer post; no numbered list; «❓» first line.

## Non-Functional Requirements

- Ownership: actor + tenant checked through `IConversationRepository.FindAsync`.
- Credits and billing operation id exactly as a typed question / callback today.
- Gateway answers `sg1:` callbacks immediately so the button stops spinning (answers can take ~90 s).
- Log/trace outcome of suggestion callbacks and number replies (selected / expired / not-found / foreign) without question text.

## Acceptance Criteria

- [x] An answer with suggestions shows one button per suggestion on the post (photo or last text part) and no numbered list.
- [x] Pressing a button answers that suggestion's question as if typed (same answer type and credit), also after an API restart.
- [x] Paging and analysis-offer buttons still appear together with the suggestion buttons.
- [x] Replying «2» / «۲» within 24 h of an answer with ≥ 2 suggestions answers the 2nd suggestion; after 24 h or with fewer suggestions it is a normal question.
- [x] Button data of another actor or tenant never answers.
- [x] Callback data ≤ 64 bytes for every suggestion.
- [x] The answer from a button or number starts with «❓ {question}».

## Assumptions

- Bale accepts 52-byte `callback_data` (existing `ask.q.v1:` buttons work there); verified on Bale after deploy.
