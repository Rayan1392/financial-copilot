# User Story: BUG-171 Help assistant survives a slow AI egress path

## Feature Folder

`194-help-assistant/changes/tunnel-timeout`

## Layers / Area

Layers: backend | ops
Area: AI | cross-cutting

## Priority

P1

## Complexity

M

## Depends On

194-help-assistant, 201-ai-egress-tunnel

## References

- `specs/194-help-assistant/changes/tunnel-timeout/design-proposal.md` (approved at Gate A 2026-12-18)
- `specs/201-ai-egress-tunnel/` and `docs/deployment/ai-egress-tunnel.md`
- `src/backend/FinancialCopilot.Infrastructure/AI/HelpAssistant/OpenAiCompatibleHelpAssistantModel.cs`
- `src/backend/FinancialCopilot.Application/AI/HelpAssistant/AskHelpAssistant.cs`, `HelpAssistantContracts.cs` (HelpModelCalls), `HelpAssistantOptions.cs`, `HelpAssistantPrompt.cs` (texts)
- `src/backend/FinancialCopilot.Infrastructure/AI/Egress/AiEgressMonitor.cs`, `AiEgressState.cs`, `src/backend/FinancialCopilot.API/Health/AiEgressHealthCheck.cs`
- OpenAI Responses API streaming events (`response.output_text.delta`, `response.completed`, `response.incomplete`, `error`)

## Story

As a Sapio user asking the help assistant, I want an answer even when the foreign AI path is slow, and a clear
"try again in a moment" when it is really stuck; as the owner, I want the health check to tell me when the tunnel
is up but carries nothing.

## Context

2026-12-18 15:07–15:10 UTC every helper question ended after exactly 20 s with «دستیار راهنما الان در دسترس نیست»
(outcome `timeout`, 1 attempt, 0 tokens) while `/health/ai-egress` said Healthy and the prod server's outbound
network was busy with the v2.8.0 build. The helper makes one non-streamed call with a 20 s total limit, does not
retry a timeout, has no fallback, and the egress probe only opens a TCP connection to the local SOCKS port.

## Scope

1. OpenAI Responses calls of the help engine are streamed (`stream: true`) and limited by three clocks: first
   byte (`FirstByteTimeoutSeconds`, default 15), idle gap between stream events (`IdleTimeoutSeconds`, default
   15) and total (`TimeoutSeconds`, default raised 20 → 45, max 90). The answer text is assembled from
   `response.output_text.delta` events; usage, model and truncation come from `response.completed` /
   `response.incomplete`; an `error` event maps to the same reasons as today's HTTP errors.
2. A first-byte timeout (no event at all) is retried once on the same target when the total budget still allows a
   full first-byte wait; an idle or total timeout is not retried (tokens may already be spent).
3. Failure reasons are split: `timeout_first_byte`, `timeout_idle`, `timeout_total` (outcome stays `timeout`).
4. A timeout answer gets its own text: «دستیار راهنما الان کُند پاسخ می‌دهد. چند لحظهٔ دیگر دوباره بپرسید یا
   راهنمای کامل ساپیو را در صفحهٔ راهنما ببینید.» Other failures keep today's «در دسترس نیست». Allowance refund
   unchanged.
5. AiEgressMonitor probes the real path every 60 s: SOCKS5 CONNECT through the proxy to the first configured
   host on 443 plus a TLS handshake (no HTTP request, no key), limit 10 s. `/health/ai-egress` is Degraded with
   the step that failed (`proxy_connect`, `socks_connect`, `tls`) and its latency. Only state changes are logged.
   HTTP proxies (`http://`) keep the TCP-only probe.
6. The admin help-assistant status tab shows the egress state (reachable / unreachable + reason, last probe time).
7. Chat-completions providers (Gemini, Arvan) and the F186 product-guide path through the help engine keep
   working; chat-completions stays non-streamed with the total timeout only.

## Out of Scope

- Main chat transport (OrchestrationV2) timeouts and streaming.
- Building images off the prod server (goes to `specs/backlog.md`).
- Turning the Arvan fallback on.

## Acceptance Criteria

- [x] AC-01 A streamed reply whose first event arrives after 10 s and ends at 30 s is answered (fake SSE server).
- [x] AC-02 No event in 15 s → one retry; the second also silent → outcome `timeout`, reason `timeout_first_byte`, attempts 2, the timeout text, allowance refunded.
- [x] AC-03 Events stop for 15 s mid-answer → `timeout_idle`, no retry.
- [x] AC-04 `response.incomplete` with `max_output_tokens` → `output_truncated`; `error` event / HTTP 403 region refusal behave as today (BUG-136 retries kept).
- [x] AC-05 Usage (input, cached, output tokens) and model name are stored from `response.completed` as today.
- [x] AC-06 With a SOCKS proxy that accepts TCP but refuses or stalls CONNECT, `/health/ai-egress` is Degraded with `socks_connect`; with a working path it is Healthy; one log line per state change.
- [x] AC-07 Admin status tab shows the egress state and last probe time.
- [x] AC-08 Gemini/Arvan chat-completions tests and the F186 help-engine tests still pass.
- [x] AC-09 Options validation: FirstByte/Idle 2–60 s, total 5–90 s and ≥ first byte; compose passes `HELP_ASSISTANT_FIRST_BYTE_TIMEOUT_SECONDS` / `HELP_ASSISTANT_IDLE_TIMEOUT_SECONDS`; total default 45.
- [ ] AC-10 On prod after release: a helper question is answered, `/health/ai-egress` Healthy, admin log shows the new reasons only on failures.

## Assumptions

- The help request is synchronous for the browser; the web client has no own timeout, so 45–90 s server-side waits are not cut off by the client (checked `help-assistant.ts`). Telegram support answers run in the background and tolerate the longer wait.
- A TLS handshake through the tunnel is enough to tell a dead path from a live one; it does not prove OpenAI is fast.
