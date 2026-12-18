# Tasks: BUG-171 Help assistant survives a slow AI egress path

Status: Gate A: Approved by Kamran on 2026-12-18 15:14 UTC — Gate B: Approved by Kamran on 2026-12-18 15:15 UTC (card «Approve plan as written»)

## Feature Folder

`194-help-assistant/changes/tunnel-timeout`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done (194, 201).
- [x] Read `user-story.md` and its references.

## Part A — operations (no code; owner OK per server step, given at Gate A)

- [ ] A1 After the v2.8.0 deploy finishes, ask the helper once and read the admin log.
- [ ] A2 If it still times out: two read-only curl tests through `ai-egress:1080` (small GET /v1/models, 100 KB POST /v1/responses, expect 401) with timings.
- [ ] A3 If the path is slow but alive: `HELP_ASSISTANT_TIMEOUT_SECONDS=45` in prod `.env` (backup first) and `docker compose up -d api`; retest.

## Implementation Tasks

### 1. Options

- [x] `HelpAssistantOptions`: `FirstByteTimeoutSeconds` (15), `IdleTimeoutSeconds` (15), `TimeoutSeconds` default 45, max 90; validation per AC-09; compose + appsettings + `.env.example`.

### 2. Streamed Responses call

- [x] `OpenAiCompatibleHelpAssistantModel`: Responses body gets `stream: true`; send with `ResponseHeadersRead`; SSE reader (`data:` lines) with first-byte / idle / total clocks; assemble `output_text` deltas; read `response.completed` / `response.incomplete` / `error`; non-2xx before streaming keeps today's error mapping (region refusal, 429/5xx).
- [x] Exceptions carry `timeout_first_byte` / `timeout_idle` / `timeout_total`; only first-byte is `Retryable` for one extra attempt (`HelpModelCalls`), within the total budget.
- [x] Chat-completions path unchanged (total timeout only).

### 3. Outcome and text

- [x] `AskHelpAssistant.Failed`: any `timeout_*` reason → outcome `timeout`; answer `HelpAssistantTexts.Slow` for timeouts, `Unavailable` otherwise. F186 `HelpEngineProductGuideAnswerModel` maps `timeout_*` to its `timeout`.
- [x] Telegram support renderer uses the same slow text.

### 4. Real egress probe

- [x] `AiEgressMonitor`: for `socks5://` proxies, TCP connect → SOCKS5 greeting/CONNECT (domain name, port 443) → `SslStream` handshake to the host, 10 s limit; record failing step + latency in `AiEgressState`; `http://` proxies keep the TCP probe.
- [x] `AiEgressHealthCheck` message includes the step; admin `help-assistant/status` adds `egress` {state, reason, checkedAtUtc}; status tab shows it (frontend, compact chip).

### 5. Docs

- [x] `docs/deployment/ai-egress-tunnel.md` (what the probe checks), help-assistant docs (timeouts), `specs/bugs.md` BUG-171, CHANGELOG `Fixed` line (Persian), `specs/backlog.md`: build images off the prod server.

## Tests

- [x] Unit: SSE parsing (deltas, completed usage, incomplete, error event), three timeouts with a fake handler stream, first-byte retry once, chat-completions unchanged, options validation.
- [x] Unit: probe against an in-process fake SOCKS5 server (accepts TCP but stalls; refuses CONNECT; works up to TLS with a test cert).
- [x] Integration: `/health/ai-egress` Degraded message; admin status contains `egress`.
- [x] Vitest: status tab chip.

## Definition Of Done

- [x] `dotnet test` (unit, all) green except the 4 known cloud-env failures (Feature141DeveloperUat ×2, TelegramRenderer089 ×2); help/egress/product-guide integration tests green.
- [x] Frontend lint/test/build green; typecheck adds no new error.
- [x] Acceptance criteria AC-01..AC-09 checked; AC-10 after release.
- [x] CHANGELOG line under `[Unreleased]`.
