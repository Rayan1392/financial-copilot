# Tasks: Switch OpenAI models to ArvanCloud by configuration

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`195-ai-model-provider-routes`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Live probe result (`/mnt/project-files/provider-switch/arvan-probe.sh` on prod) recorded below; it only sets
  the flags in task 1.3 / 5.2, it does not change the plan.
- [ ] Read `user-story.md` and the references it lists.

## Probe results (fill in)

| Probe | Result | Consequence |
|---|---|---|
| function tool call | | must pass, else V2 chat cannot route to Arvan (stop and report) |
| `previous_response_id` continuation | | pass → `StatefulContinuation=true`; fail → full replay (FR-5) |
| full replay with `function_call` items | | must pass if the line above fails |
| `json_schema` strict | | must pass, else structured calls stay on OpenAI (capability `StructuredOutput` off) |
| Sol + `reasoning.effort` | | pass → as today; fail → effort dropped for Arvan |
| Sol + `web_search` | | pass → `WebSearch` capability on Arvan; fail → web calls stay on OpenAI (D2) |
| lowercase model name | | informs the default model map only |

## Implementation Tasks

One PR (backend + config), switch default `OpenAI` so the merge changes nothing in prod.

### 1. Transport and registration

- [ ] 1.1 `AiModelProviderRegistration` gains `AuthScheme` (`Bearer` default | `apikey`) and
  `StatefulContinuation` (default `true`). HTTP client setup for Responses registrations is one helper used by
  OpenAI and Arvan (no copy of the OpenAI block).
- [ ] 1.2 `OpenAiHostedAiModelTransport` takes the provider key for error text and streaming usage (no hard-coded
  "OpenAI"), and treats 403 `unsupported_country_region_territory` as a fallback-eligible failure code
  (`hosted_provider_region_refused`).
- [ ] 1.3 New registration `Arvan` in `appsettings.json` (Adapter `OpenAIResponses`, Endpoint
  `https://api.arvancloudai.ir/v1/`, AuthScheme `apikey`, `CredentialSecretReference` `ARVAN_AI_API_KEY`, capabilities
  from the probe, Enabled only when the key is set, timeout 120 s).

### 2. Routes and resolver

- [ ] 2.1 `AiModelRoutesOptions` (`AiModelRoutes`: `Provider`, `FallbackEnabled`, `Models` map) validated on start
  (provider must be a registered key; unknown → startup error naming the key).
- [ ] 2.2 Resolver: where the selected/required provider is `OpenAI` and the route is another provider, return
  [routed, OpenAI] (routed first; OpenAI only when `FallbackEnabled`); route `OpenAI` with Arvan enabled →
  [OpenAI, Arvan] when `FallbackEnabled`. Capability filtering unchanged, so a `WebSearch` call skips Arvan when it
  lacks it (FR-6).
- [ ] 2.3 Model-name map applied in the routed client's `ModelKeyFor` (descriptor key or `ModelKeyOverride` →
  provider name); usage keeps the logical key, telemetry adds the provider model name.

### 3. Fallback

- [ ] 3.1 `AiModelExecutionService`: try the next candidate only for fallback-eligible failure codes (region refusal,
  auth, rate limit, 5xx, timeout, network); others rethrow at once. At most one fallback call. Telemetry marks it.
- [ ] 3.2 V2 (`FinancialCopilotAgentWorkflowRunner`, `FinancialCopilotWorkflowDefinition`): the adapter receives the
  ordered candidates; first turn falls back once on an eligible failure, then the loop is pinned to the client that
  answered. Continuations never switch provider (FR-5).
- [ ] 3.3 Adapter full-replay mode when the pinned client's registration has `StatefulContinuation=false`: send the
  whole history with `function_call` + `function_call_output` items and no `previous_response_id`.

### 4. Billing, help assistant, config

- [ ] 4.1 `ModelPrices`: `Arvan` rows for `gpt-6-luna` and `gpt-6.2-sol` equal to OpenAI's (D3).
- [ ] 4.2 Help assistant: provider `Arvan` preset (Responses, `apikey` header, default base URL, model map); options
  validation and admin endpoint updated.
- [ ] 4.3 `docker-compose.yml` + `.env.example`: `AI_MODEL_ROUTE_PROVIDER` (default `OpenAI`),
  `AI_MODEL_ROUTE_FALLBACK_ENABLED` (default `true`), `ARVAN_AI_API_KEY`, `ARVAN_AI_BASE_URL`; comments on how to switch
  and roll back (`AI_MODEL_ROUTE_PROVIDER=OpenAI` + `docker compose up -d api worker`).
- [ ] 4.4 Startup route log and admin AI-provider endpoint route fields (FR-10), no secrets.

### 5. Docs

- [ ] 5.1 `docs/handoff.md` and the provider doc: how to switch, roll back, read the logs.
- [ ] 5.2 Probe table above filled; `specs/README.md` index line; CHANGELOG line only when the owner turns the route
  on (switch default off = no user-visible change).

## Tests

- [ ] Unit: request capture for OpenAI unchanged (AC-1) and for Arvan (URL, header, model name) (AC-2).
- [ ] Unit: resolver ordering for route OpenAI/Arvan, fallback on/off, WebSearch filtering (AC-4).
- [ ] Unit: execution-service fallback eligibility per failure code, single extra call (AC-5).
- [ ] Unit: V2 adapter pinned continuation, stateful and replay modes, first-turn fallback (AC-3).
- [ ] Unit: credit calculation equal for OpenAI and Arvan usage (AC-6); help assistant Arvan preset (AC-7);
  missing key falls back to OpenAI (AC-8).
- [ ] Architecture tests stay green (no new inward dependency).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md` (cloud env has pre-existing integration failures on develop).
- [ ] Acceptance criteria AC-1…AC-8 checked; AC-9 after the owner turns the route on in prod.
- [ ] Reference docs updated (`specs/README.md`, `docs/handoff.md`, `.env.example`).
- [ ] CHANGELOG: no line while the default is OpenAI; a Persian line when the owner switches prod to Arvan.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
