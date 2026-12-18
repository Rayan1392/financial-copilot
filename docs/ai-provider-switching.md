# AI Provider Switching

Financial Copilot routes LLM calls through the provider-neutral `IAiModelClient` abstraction. Application workflows request capabilities such as chat completion, structured output, tool calling, streaming, and usage reporting; they do not call OpenAI or DeepSeek APIs directly.

## Configuration

Use `AiProvider:DefaultProvider` to select the active hosted LLM provider. Restart the API after changing the value.

```json
{
  "AiProvider": {
    "DefaultProvider": "OpenAI",
    "OpenAI": {
      "ApiKey": "",
      "Model": "gpt-6-luna"
    },
    "DeepSeek": {
      "ApiKey": "",
      "Model": "deepseek-chat",
      "BaseUrl": "https://api.deepseek.com",
      "ThinkingEnabled": false,
      "ReasoningEffort": null
    }
  }
}
```

The existing `AiModelProviders` list is still supported for advanced registrations. When `AiProvider:DefaultProvider` is set, provider resolution is filtered to that provider key.

## Secrets

Prefer environment variables or secret stores over checked-in settings:

```powershell
$env:AiProvider__OpenAI__ApiKey = "<openai-key>"
$env:AiProvider__DeepSeek__ApiKey = "<deepseek-key>"
```

For Docker Compose, copy `.env.example` to the ignored `.env` file and set:

```dotenv
AI_PROVIDER_DEFAULT_PROVIDER=OpenAI
OPENAI_API_KEY=<openai-key>
OPENAI_MODEL=gpt-6-luna
ABRAVRAN_ENABLED=false
```

For `AiModelProviders`, set `CredentialSecretReference` to the environment variable name, such as `OPENAI_API_KEY` or `DEEPSEEK_API_KEY`. For the `AiProvider` section, leave `ApiKey` empty in committed files and override it locally or in deployment configuration.

## DeepSeek

The DeepSeek adapter uses the Chat Completions API at:

```text
POST https://api.deepseek.com/chat/completions
```

Supported normalized capabilities:

- Chat completion
- JSON structured output through `response_format: { "type": "json_object" }`
- Function tool calling
- Streaming through the existing single-completion streaming adapter contract
- Usage reporting from prompt and completion token fields

Set `ThinkingEnabled` for reasoning-capable DeepSeek deployments. `ReasoningEffort` is optional and provider-specific.

## Diagnostics

Data admins can inspect the selected provider:

```http
GET /api/admin/ai/provider
GET /api/v1/admin/ai/provider
```

The response includes configured provider, resolved provider, model, capabilities, and availability. It never returns API keys or prompt payloads.

## Grounded Analysis Model Override

Features 162 and 163 analyses call `gpt-6.2-sol` through `AiModelRequest.ModelKeyOverride` and may add the hosted `web_search` tool (OpenAI only, capability `WebSearch`); every other workload keeps the registration model. See `docs/providers/openai-grounded-analysis.md` and `docs/grounded-analysis-operations.md`.

## Usage Accounting

AI query finalization stores provider usage facts on `billing_usage_ledger_entries`:

- `ProviderName`
- `ModelName`
- `PromptTokens`
- `CompletionTokens`
- `TotalTokens`
- `EstimatedCost`

Billing credits remain calculated by Financial Copilot pricing policy. Provider-reported cost is persisted for diagnostics and reconciliation, not as the source of billing truth.

## Troubleshooting

- `hosted_provider_credentials_missing`: configure the provider API key through secrets or environment variables.
- `compatible_provider_not_configured`: ensure `AiProvider:DefaultProvider` matches an enabled provider with the requested capabilities.
- `hosted_provider_authentication_failed`: verify the provider key and account status.
- `hosted_provider_rate_limited`: retry later or review provider-side rate limits.

## Help Assistant (Feature 194, independent settings)

The «دستیار راهنمای ساپیو» helper does **not** use `AiProvider`, `AiModelProviders` or `IAiModelExecutionService`. It has
its own section `HelpAssistant` and its own adapter (`Infrastructure/AI/HelpAssistant/OpenAiCompatibleHelpAssistantModel`),
which sends one request (JSON output, no tools) to the configured service: OpenAI through the Responses API
(`/v1/responses`, like the main chat, so a key restricted to Responses works), Gemini and `OpenAICompatible` through
Chat Completions. A refused call logs the provider's error code, e.g. `reason=http_403:insufficient_permissions`. Changing
the chat's model never changes the helper's, and the other way round.

| Key (`.env`) | Meaning |
|---|---|
| `HELP_ASSISTANT_ENABLED` | `false` by default; off = endpoints answer 404, no model call, UI hidden |
| `HELP_ASSISTANT_PROVIDER` | `OpenAI` (`https://api.openai.com/v1/`), `Gemini` (`https://generativelanguage.googleapis.com/v1beta/openai/`) or `OpenAICompatible` (needs a base URL) |
| `HELP_ASSISTANT_BASE_URL` | optional override, e.g. a gateway or proxy reachable from the server |
| `HELP_ASSISTANT_API_KEY`, `HELP_ASSISTANT_MODEL`, `HELP_ASSISTANT_REASONING_EFFORT` | key, any model name of that provider, optional effort |
| `HELP_ASSISTANT_FALLBACK_*` | optional second provider/model, called once on timeout, 429, 5xx or network failure |
| `HELP_ASSISTANT_QUICK_REFUSAL_RETRIES` | repeats of the same model after OpenAI's intermittent region 403 (`unsupported_country_region_territory`) from the production IP (4) |
| `HELP_ASSISTANT_MAX_OUTPUT_TOKENS`, `HELP_ASSISTANT_TIMEOUT_SECONDS` | output budget incl. reasoning tokens (1500), total time for one question, repeats included (45 s since BUG-171; the corpus is ~27k input tokens) |
| `HELP_ASSISTANT_FIRST_BYTE_TIMEOUT_SECONDS`, `HELP_ASSISTANT_IDLE_TIMEOUT_SECONDS` | BUG-171: OpenAI calls are streamed; no event within the first-byte limit (15 s) = stuck path, asked once more if the total still allows a full wait; the longest silence inside an answer (15 s). Failure reasons `timeout_first_byte`, `timeout_idle`, `timeout_total`; the user sees «… کُند پاسخ می‌دهد …» |
| `HELP_ASSISTANT_DAILY_LIMIT_PER_USER`, `HELP_ASSISTANT_GLOBAL_DAILY_LIMIT` | free questions per user and Tehran day (30), total calls per day (3000) |

Start-up validation runs only while the helper is on. Before choosing Gemini, check from the production host that the
API is reachable (Google blocks some regions):

```bash
curl -sS -m 10 https://generativelanguage.googleapis.com/v1beta/openai/models -H "Authorization: Bearer <key>"
```

Diagnostics: `GET /api/admin/help-assistant/provider` (data admin) shows provider, host, model, fallback, breaker state,
calls today and the corpus hash, never the key. Every call writes one `HelpAssistantInteractions` row (tokens, cached
tokens, latency, outcome) and one structured log line «Help assistant …».

Chat guide answer (Feature 186): once `HELP_ASSISTANT_API_KEY` is set (with a known provider), the chat's guide
answer for Unsupported turns runs on the helper's provider and model too, even while `HELP_ASSISTANT_ENABLED=false`;
its prompt, 20/day allowance and timeout stay Feature 186's. With no key it keeps the chat's model path
(`PRODUCT_GUIDE_MODEL`). The admin endpoint's `productGuideUsesHelpEngine` says which one is active.

Corpus: the product guide (`/guide`, rendered by the API) plus the frontend guides (`/options-guide`, `/funds-guide`,
`/hedge-guide`, `/market-guide`, `/support`) from the embedded file
`Application/AI/HelpAssistant/Corpus/frontend-guides.generated.md`. **After changing a frontend guide's content run
`npm run help-corpus` in `src/frontend` and commit the file**; `src/lib/help-assistant/__tests__/corpus.test.ts` fails
while it is stale. The file is about 55,000 characters (the options guide is two thirds of it); the corpus hash in the
admin endpoint changes with it.

## Adding Future Providers

Add a new `IHostedAiModelTransport` or `IAiModelClient` implementation, map provider DTOs into `AiModelRequest`, `AiModelResult`, `AiToolCall`, and `AiExecutionUsageFacts`, then register it through DI with an `AiModelProviderDescriptor`. Do not introduce provider SDK types into Application, Billing, Scanner, or orchestration contracts.

## Feature 201: egress tunnel

Calls to foreign AI hosts (`api.openai.com`, `api.anthropic.com`) can leave the Iran server through the `ai-egress` SSH tunnel (`AI_EGRESS_PROXY_URL`). ArvanCloud stays direct. See `docs/deployment/ai-egress-tunnel.md`.
