# User Story: Switch OpenAI models to ArvanCloud (or any Responses gateway) by configuration

## Feature Folder

`195-ai-model-provider-routes`

## Layers / Area

Layers: backend | ops
Area: AI | Billing | cross-cutting

## Priority

P1

## Complexity

M

## Depends On

None (194-help-assistant is on prod; this spec extends its provider presets)

## References

- `specs/195-ai-model-provider-routes/design-proposal.md` (approved at Gate A, 2026-12-08)
- `specs/bugs.md` BUG-136 (OpenAI 403 `unsupported_country_region_territory` from the prod IP, ~45 % of calls)
- Code: `FinancialCopilot.Application/AI/ModelProviders/AiModelProviderServices.cs` (resolver, execution service),
  `FinancialCopilot.Infrastructure/AI/ModelProviders/OpenAiHostedAiModelTransport.cs`,
  `FinancialCopilot.Infrastructure/AI/ModelProviders/AiModelProviderOptions.cs`,
  `FinancialCopilot.Infrastructure/ServiceCollectionExtensions.cs` (provider registrations),
  `FinancialCopilot.Infrastructure/AI/OrchestrationV2/Bridge/FinancialCopilotChatClientAdapter.cs` (tool loop, `previous_response_id`),
  `FinancialCopilot.Infrastructure/AI/OrchestrationV2/FinancialCopilotAgentWorkflowRunner.cs` and
  `Workflow/FinancialCopilotWorkflowDefinition.cs` (`ResolveCandidates(...).FirstOrDefault()`),
  `FinancialCopilot.Application/AI/GroundedAnalysis/GroundedAnalysisModelCall.cs`,
  `FinancialCopilot.Application/AI/ProductGuide/LlmProductGuideAnswerModel.cs`,
  `FinancialCopilot.Application/AI/HelpAssistant/HelpAssistantOptions.cs`,
  `FinancialCopilot.Infrastructure/AI/HelpAssistant/OpenAiCompatibleHelpAssistantModel.cs`,
  `FinancialCopilot.Billing/Pricing/UsageBasedCreditPolicy.cs` (`ModelPrices`)
- Config: `appsettings.json` (`AiModelProviders`, `AiProvider`, `GroundedAnalysis`, `ProductGuide`,
  `Billing:UsageBasedCredits:ModelPrices`), `docker-compose.yml`, `.env.example`
- ArvanCloud AI gateway: base `https://api.arvancloudai.ir/v1`, header `Authorization: apikey <key>`,
  models `GPT-6-Luna`, `GPT-6.2-Sol` (checked live on the owner's server 2026-12-08)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the Sapio operator,
I want every place that uses gpt-6-luna or gpt-6.2-sol to call ArvanCloud (or another Responses-compatible
gateway) instead of OpenAI by changing one setting,
so that answers keep working when OpenAI refuses the Iranian server, without code changes per feature.

## Business Context

OpenAI refuses about 45 % of calls from the production IP (BUG-136). The help assistant retries, but the main chat,
grounded analysis, the product guide answer, report discussion, interpretation and Codal summaries do not. Arvan
serves the same models from Iran with the OpenAI Responses API shape. Users see the same answers; only the route of
the model call changes.

## Scope

- One switch `AI_MODEL_ROUTE_PROVIDER` (`AiModelRoutes:Provider`) = `OpenAI` (default, today's behaviour) or `Arvan`
  (or any other configured Responses provider key) for **all** model calls that today go to OpenAI (D1).
- A provider registration `Arvan` that reuses the OpenAI Responses transport with its own endpoint, auth scheme
  (`apikey`) and key (`ARVAN_AI_API_KEY`), and a model-name map (`gpt-6-luna → GPT-6-Luna`,
  `gpt-6.2-sol → GPT-6.2-Sol`).
- Capability guard: calls that need `WebSearch` stay on OpenAI when the routed provider does not declare it (D2).
- One fallback call on the other provider when the routed call fails with a transport-level failure (D4).
- The help assistant can use Arvan as a provider preset (`HELP_ASSISTANT_PROVIDER=Arvan`).
- Telemetry and usage records name the provider actually called; credits per answer stay the same (D3).

## Out Of Scope

- Arvan's own token prices in credit calculation (D3: unchanged; later spec if the owner wants it).
- Other Arvan models (DeepSeek, Qwen, GLM, GPT-6.2-Astra) as new logical models.
- Per-feature or per-model switch granularity (D1 chose one switch; per-model overrides exist in config only).
- Changing the existing `Abravran` chat/completions adapter (left as is, disabled).
- Telegram gateway (no model calls there).

## Functional Requirements

1. FR-1 Route switch. `AiModelRoutes:Provider` (env `AI_MODEL_ROUTE_PROVIDER`, default `OpenAI`) names the provider
   that serves the logical models. With `OpenAI` nothing changes: same requests, same headers, same model names.
2. FR-2 Logical model names stay. Features keep naming `gpt-6-luna` / `gpt-6.2-sol` (descriptor model key,
   `ModelKeyOverride`, `GroundedAnalysis:Model`, `ProductGuide:Model`). The routed client maps the logical name to the
   provider's name through the provider registration's `ModelNames` map
   (`AiModelProviders:Providers:N:ModelNames:<logical>`); an unmapped name is sent unchanged.
3. FR-3 Provider selection. Where selection today asks for provider `OpenAI` (`AiProvider:DefaultProvider`,
   `GroundedAnalysis:ProviderKey`, `ProductGuide:ProviderKey`), the resolver returns the routed provider first and
   OpenAI second (fallback candidate). Other provider keys (DeepSeek, Ollama, Fake) are not affected.
4. FR-4 Arvan transport. Same `OpenAiHostedAiModelTransport` (Responses API), configured per registration: endpoint,
   auth scheme `Bearer` | `apikey`, key from `CredentialSecretReference`. Error text and telemetry name the provider
   key instead of the hard-coded "OpenAI". No key → registration disabled, startup log says so (no crash).
5. FR-5 Tool-loop continuation. A continuation turn (`previous_response_id`) always goes to the provider that issued
   the response id; it never falls back across providers. If the routed provider does not keep responses
   (registration flag `StatefulContinuation=false`, set from the live probe), the adapter replays the full message
   history including the `function_call` items instead of sending `previous_response_id`.
6. FR-6 Web search (D2). A call that needs `WebSearch` goes to a provider that declares it. If Arvan does not declare
   it, "with web" grounded analysis stays on OpenAI (with OpenAI's own behaviour), the "no web" analysis goes to Arvan.
7. FR-7 Fallback (D4). When the routed call fails with 403 region refusal, 401/403 auth, 408/429, 5xx, timeout or
   network error, one call is made on the other provider (OpenAI ↔ Arvan). Truncation and client bugs do not fall
   back. In the execution service a structured answer that fails validation still moves to the next candidate, as it
   did before this feature (existing contract kept; implementation note 2026-12-08); the V2 tool loop has no
   structured output. `AiModelRoutes:FallbackEnabled` (default `true`) turns it off. Applies to the
   execution service (all non-V2 calls) and to the first turn of the V2 tool loop; the rest of that loop is pinned to
   the provider that answered.
8. FR-8 Credits (D3). Usage records keep the logical model key and the provider actually called; `ModelPrices` gets
   `Arvan` rows equal to the OpenAI rows so usage-based credit numbers do not change.
9. FR-9 Help assistant. `HelpAssistantProviders` gains `Arvan` (Responses API, `apikey` header, default base URL
   `https://api.arvancloudai.ir/v1/`, model map as FR-2); existing retry and fallback rules apply. Default stays OpenAI.
10. FR-10 Visibility. Startup logs the route (provider, model map, fallback on/off, whether each registration has a
    key) without secrets. Each attempt's telemetry has provider, provider model name, attempt, fallback flag.
    The admin AI-provider endpoint shows the active route.

## Data / Schema

No database change, no migration. Configuration only (`appsettings.json`, `docker-compose.yml`, `.env.example`).

## API / Contracts

No public API change. Admin AI-provider diagnostics response gains route fields (additive).

## Acceptance Criteria

- [ ] AC-1 With `AI_MODEL_ROUTE_PROVIDER` unset, the OpenAI request body, URL, headers and model names are byte-for-byte
  what they are today (unit test on the captured request).
- [ ] AC-2 With `AI_MODEL_ROUTE_PROVIDER=Arvan`, the main chat, the interpretation/rewrite call, report discussion,
  product guide answer, Codal summary and grounded analysis "no web" call
  `https://api.arvancloudai.ir/v1/responses` with `Authorization: apikey <key>` and model `GPT-6-Luna` /
  `GPT-6.2-Sol` (tests with a fake HTTP handler).
- [ ] AC-3 A V2 tool loop on Arvan completes: the continuation goes to Arvan only, using `previous_response_id` or full
  replay per the registration flag (tests for both).
- [ ] AC-4 "With web" analysis on route Arvan: goes to OpenAI when Arvan lacks `WebSearch`; goes to Arvan when it has it.
- [ ] AC-5 Routed call fails with 403 `unsupported_country_region_territory` / 429 / 5xx / timeout → exactly one call
  on the other provider; a truncated answer or a 400 → no fallback; `FallbackEnabled=false` → no fallback.
- [ ] AC-6 Usage of an Arvan call is priced with the same credits as the OpenAI call of the same logical model.
- [ ] AC-7 `HELP_ASSISTANT_PROVIDER=Arvan` sends to Arvan's `/responses` with the `apikey` header.
- [ ] AC-8 Missing `ARVAN_AI_API_KEY` with route Arvan: the app starts, logs a warning, and calls go to OpenAI.
- [ ] AC-9 After deploy with `AI_MODEL_ROUTE_PROVIDER=Arvan`, a real chat question, a grounded analysis and a help
  question are answered on prod and the logs show provider Arvan (owner-run check).

## Assumptions

- A1 Arvan keeps Responses-API semantics for `function` tools, `json_schema` strict output and usage fields
  (to be confirmed by `arvan-probe.sh`; the plan has a branch for each result).
- A2 The same key serves both models; Arvan's model names are case-sensitive as listed by `/v1/models`.
- A3 The owner sets `ARVAN_AI_API_KEY` in the prod `.env`; no key in the repository.

## Owner Decisions

- D1 One switch for all models (Gate A Q1).
- D2 Web-search calls stay on OpenAI if the routed provider has no web search (Gate A Q2).
- D3 Credit prices unchanged (Gate A Q3).
- D4 On failure, one fallback call on the other provider (Gate A Q4).
