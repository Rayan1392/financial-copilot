# User Story: OpenAI relay on the foreign (Telepain) server

## Feature Folder

`198-openai-relay-via-foreign-host`

## Layers / Area

Layers: ops
Area: AI, cross-cutting

## Priority

P0

## Complexity

S

## Depends On

None

## References

- `specs/198-openai-relay-via-foreign-host/design-proposal.md` (approved at Gate A, 2026-12-09)
- `docker-compose.yml` (`AiModelProviders__Providers__*`, shared by `api` and `worker`)
- `src/backend/FinancialCopilot.Application/AI/ModelProviders/AiModelProviderServices.cs` (`CapabilityBasedAiModelProviderResolver`, candidate loop)
- `src/backend/FinancialCopilot.Application/AI/ModelProviders/AiModelContracts.cs` (`IAiModelProviderRoutingPolicy`)
- `src/backend/FinancialCopilot.Infrastructure/AI/ModelProviders/AiModelProviderOptions.cs`
- `specs/014-ai-model-provider-abstraction`, `specs/049-llm-provider-switching-deepseek-support`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want my questions answered even when OpenAI refuses the Iran server's address,
so that answers do not fail at random.

## Business Context

On 2026-12-09, 21 of 56 `gpt-6-luna` calls from prod failed in about 0.5 s with OpenAI's country block (BUG-136).
The foreign host already runs the Telegram gateway behind Caddy and is reachable from prod over HTTPS.

## Scope

- Slice 1 (ops, no code): Caddy site `ai-relay.sapioai.ir` on the foreign host that forwards to `api.openai.com`,
  only for the prod server IP, without `X-Forwarded-*` headers; prod `.env` endpoint switch; verification; rollback note.
- Slice 2: ArvanCloud as automatic fallback through Feature 195 (`AiModelRoutes`, already on `develop`); no new code,
  only `ARVAN_AI_API_KEY` in prod `.env` after 195 is released.
- Help assistant (Feature 194): `HELP_ASSISTANT_BASE_URL` pointed at the relay.

## Out Of Scope

- A new relay service (YARP or other) on the foreign host.
- Moving the OpenAI key to the foreign host (owner chose pass-through).
- BUG-136 error-text logging in `OpenAiHostedAiModelTransport`.
- Fallback from the relay to direct OpenAI (needs a second OpenAI registration; → `specs/backlog.md`).

## Functional Requirements

1. Every model call from `api` and `worker` goes to `https://ai-relay.sapioai.ir/v1/` once slice 1 is live.
2. The relay answers only the prod server IP; other callers get 403.
3. The relay sends OpenAI no header that carries the Iran IP.
4. After Feature 195 is released and the Arvan key is set, a failed OpenAI attempt gets one ArvanCloud call (Feature 195 FR-7).
5. Attempt telemetry records which provider answered (already done by the loop: `ProviderKey`, `AttemptNumber`).

## Data / Schema

None.

## Non-Functional Requirements

- Relay adds no more than ~0.5 s to a pooled call; existing 120 s provider timeout unchanged.
- Caddy change: `caddy validate` before a graceful reload; previous Caddyfile kept as a dated backup; Telepain sites keep
  answering 200.
- Rollback for slice 1: set the endpoint back to `https://api.openai.com/v1/` and `docker compose up -d api worker`.

## Acceptance Criteria

- [x] AC-01 From prod, `GET https://ai-relay.sapioai.ir/v1/models` with the prod key returns 200.
- [x] AC-02 From any other IP the relay returns 403.
- [x] AC-03 A request through the relay reaches OpenAI without `X-Forwarded-For`/`X-Real-IP` (checked on a request-echo upstream during setup).
- [x] AC-04 After the switch, `telepain.ca` and `tg-gw.sapioai.ir` still answer as before.
- [ ] AC-05 For 24 h after the switch, no OpenAI attempt fails with the country-block status (was 21/56 on 2026-12-09).
- [ ] AC-06 After the Feature 195 release and the Arvan key: startup log shows "fallback on Arvan".

## Assumptions

- The owner adds the DNS A record `ai-relay.sapioai.ir` → foreign host before slice 1 goes live.
- The ArvanCloud key already present in prod `.env` is valid (checked live only by the owner; no paid model call by Claude).
