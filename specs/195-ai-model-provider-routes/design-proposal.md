# Provider switch for OpenAI models (ArvanCloud or any Responses-compatible gateway)

Status: Approved at Gate A by Kamran on 2026-12-08 (all recommended defaults: Q1 one switch, Q2 web search stays on OpenAI, Q3 credits unchanged, Q4 one fallback call). Owner request 2026-12-08 20:52 UTC.

## Goal
Wherever Sapio calls OpenAI models (gpt-6-luna: chat, interpretation/rewrite, product guide, help assistant, report
discussion; gpt-6.2-sol: grounded/deep analysis), the provider can be switched by configuration only, e.g. to
ArvanCloud AI (`https://api.arvancloudai.ir/v1`, models `GPT-6-Luna`, `GPT-6.2-Sol`), without code changes per feature.

## Facts checked (2026-12-08, owner's server)
- Arvan answers `POST /v1/responses` (200, usage incl. `input_tokens_details.cached_tokens`), `POST /v1/chat/completions`
  (200, model `openai/gpt-6.2-sol`) and `GET /v1/models` (GPT-6-Luna, GPT-6.2-Sol, GPT-6.2-Astra, DeepSeek, Qwen, GLM...).
- Auth header: `Authorization: apikey <key>`.
- OpenAI direct from the prod IP: ~45% of calls refused with 403 `unsupported_country_region_territory` (BUG-136).
- Main chat tool loop (OrchestrationV2 `FinancialCopilotChatClientAdapter`) needs Responses `previous_response_id`
  continuation; deep analysis "with web" uses OpenAI's hosted `web_search` tool. The existing `Abravran` adapter is
  chat/completions only and supports neither.
- Not verified yet: Arvan `previous_response_id` (stored responses), function tools in Responses, `web_search` tool,
  `json_schema` strict structured output. Verified first in implementation with a live probe; design falls back below.

## Design
1. **One Responses transport, any gateway.** `OpenAiHostedAiModelTransport` gets per-registration `Endpoint` and
   `AuthScheme` (`Bearer` | `apikey`). A new registration `Arvan` (Adapter `OpenAIResponses`, Endpoint
   `https://api.arvancloudai.ir/v1/`, AuthScheme `apikey`, key from `ARVAN_AI_API_KEY`). OpenAI stays as is.
2. **Model routes.** New section `AiModelRoutes`: logical model → provider + provider model name, e.g.
   `gpt-6-luna → Arvan / GPT-6-Luna`, `gpt-6.2-sol → Arvan / GPT-6.2-Sol`. Every feature keeps naming the logical model
   it uses today; the execution service resolves the route (provider selection, `RequiredProviderKey`, model override).
   One env switch `AI_MODEL_ROUTE_PROVIDER=OpenAI|Arvan` sets all routes; per-model overrides optional.
3. **Capability guard.** If the routed provider lacks `WebSearch` (probe result), "with web" analysis either goes to
   OpenAI for that call or the web option is hidden (owner decision Q2). Never silently dropped.
4. **Help assistant.** Provider `Arvan` preset (Responses API, `apikey` header, default base URL); same retry rules.
5. **Billing.** `ModelPrices` get `Arvan` rows; credits per answer stay as today unless the owner gives Arvan prices (Q3).
6. **Fallback.** Optional: on 403 region / 429 / 5xx from the routed provider, one call on the other provider (Q4).

## Owner questions
- Q1 Switch granularity: one switch for all models (recommended) or per model/feature.
- Q2 Web search when the routed provider has none: keep those calls on OpenAI (recommended) or hide the web option.
- Q3 Credits: keep today's credit prices (recommended) or set Arvan's real token prices.
- Q4 Automatic cross-provider fallback: yes, one call (recommended) or no.

## Risks
- Arvan may not store responses → tool loop must replay full history for that provider (adds tokens; implemented as a
  transport flag `StatefulContinuation=false`).
- Usage fields differ slightly; billing reads only standard fields.
- Data leaves via an Iranian gateway instead of OpenAI directly (owner accepted by request).
