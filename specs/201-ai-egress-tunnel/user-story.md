# User Story: AI egress through an SSH tunnel to the foreign host

## Feature Folder

`201-ai-egress-tunnel`

## Layers / Area

Layers: backend | ops
Area: AI

## Priority

P0

## Complexity

M

## Depends On

195-ai-model-provider-routes, 198-openai-relay-via-foreign-host

## References

- `specs/201-ai-egress-tunnel/design-proposal.md` (approved at Gate A, 2026-12-11)
- `specs/195-ai-model-provider-routes/` (route + one-call fallback), `specs/198-openai-relay-via-foreign-host/` (relay this replaces)
- `src/backend/FinancialCopilot.Infrastructure/ServiceCollectionExtensions.cs`: HttpClients `OpenAiHostedAiModelTransport`,
  the Feature 195 gateway client (`ResponsesGatewayHttpClientName`), `HelpAssistant.Primary` / `HelpAssistant.Fallback`
- `src/backend/FinancialCopilot.API/Program.cs` (`/health`), `ops/deploy/prod-deploy.sh` (needs `/health` == `Healthy`,
  optional services), `docker-compose.yml`, `docker-compose.local-build.yml`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the operator of Sapio,
I want calls to OpenAI (and later Anthropic) to leave the Iran server through an SSH tunnel to the foreign host,
so that AI answers stop failing with the providers' country block, including large prompts.

## Business Context

Since 2026-12-09 OpenAI refuses part of the prod traffic (`403` country block) and on 2026-12-11 nearly all of it.
The spec 198 Caddy relay breaks for bodies above ~20 KB (tests 2026-12-11). The same bytes inside an SSH session pass
(68 KB `/responses` 200 in 3.3 s). Chat, analyses, help assistant and the Telegram support bot all depend on it.

## Scope

- Compose service `ai-egress`: SSH dynamic forward (SOCKS5) from the Iran server to the Linode host, not published.
- Backend setting `AiEgress` (`ProxyUrl`, `Hosts`, `ConnectTimeoutSeconds`) applied to the four AI HttpClients, used
  only for the listed hosts.
- Health endpoint `/health/ai-egress` and state-change log lines; `/health` unchanged.
- Runbook for the one-time server setup (Linode user, key, known_hosts, `.env`) and rollback.

## Out Of Scope

- Claude as a provider / primary (needs Anthropic credit and a json_schema-capable adapter) → `specs/backlog.md`.
- Removing the spec 198 Caddy site `ai-relay.sapioai.ir` (separate ops step after the tunnel runs).
- Plan B transports (Xray Reality, Hysteria2).
- Changing the Feature 195 route or fallback rules; Arvan fallback stays as configured (off now).

## Functional Requirements

1. `AiEgress:ProxyUrl` empty (default) → AI HttpClients have no proxy: behaviour identical to today.
2. `ProxyUrl` set (`socks5://ai-egress:1080`) → requests whose host is in `AiEgress:Hosts` (default
   `api.openai.com,api.anthropic.com`, case-insensitive, exact host match) go through the proxy; every other host
   (e.g. `api.arvancloudai.ir`) is direct, even on the same HttpClient.
3. Only the four AI HttpClients get this handler. No other HttpClient (Codal, TSETMC, NADPCO, TahlilApp, Telegram
   gateway, SMS) changes.
4. The AI handlers use `ConnectTimeout = AiEgress:ConnectTimeoutSeconds` (default 5 s), so a dead tunnel fails fast
   as a transport failure (Feature 195 fallback applies when enabled).
5. An invalid `ProxyUrl` (not an absolute `socks5://` or `http://` URL) or empty `Hosts` while a proxy is set stops the
   API/worker at startup with a clear message.
6. API registers health check `ai-egress` (tag `ai-egress`): Healthy "disabled" when no proxy; otherwise the last probe
   result. It is excluded from `/health` and served at `/health/ai-egress`; a down tunnel reports Degraded.
7. A background monitor (API only, only when a proxy is set) probes the proxy every 60 s (TCP connect, 3 s timeout)
   and logs one warning when it goes down and one information line when it comes back.
8. `ai-egress` container: `ssh -N -D 0.0.0.0:1080` to `${AI_EGRESS_SSH_USER}@${AI_EGRESS_SSH_HOST}:${AI_EGRESS_SSH_PORT}`
   with `ServerAliveInterval=15`, `ServerAliveCountMax=3`, `ExitOnForwardFailure=yes`, `StrictHostKeyChecking=yes`
   against a mounted `known_hosts`; key and known_hosts mounted read-only from `AI_EGRESS_SECRETS_DIR`;
   `restart: unless-stopped`; Docker healthcheck on port 1080; no `ports:`.
9. `prod-deploy.sh` builds and recreates `ai-egress` as an optional service (a failure is a warning, never a rollback).

## Data / Schema

None. No migration.

## Non-Functional Requirements

- No secret in logs, compose output or the deploy log. Key file mode 600.
- Linode login restricted: user `ai-tunnel`, no shell, key line
  `restrict,port-forwarding,permitopen="api.openai.com:443",permitopen="api.anthropic.com:443"`.
- Rollback: `AI_EGRESS_PROXY_URL=` + `docker compose up -d api worker`.

## Acceptance Criteria

- [ ] AC-01 With `ProxyUrl` empty, AI HttpClients send no request through a proxy (unit test).
- [ ] AC-02 With `ProxyUrl` set, a request to `api.openai.com` reaches a fake SOCKS5 listener; a request to
  `api.arvancloudai.ir` on the same client does not (test).
- [ ] AC-03 Invalid `ProxyUrl` fails startup options validation (test).
- [ ] AC-04 With the proxy unreachable, an AI call fails in ≤ `ConnectTimeoutSeconds` + 1 s (test).
- [ ] AC-05 `/health` stays `Healthy` when the tunnel is down; `/health/ai-egress` reports Degraded (test).
- [ ] AC-06 State-change logging: one warning on down, one line on recovery, nothing while state holds (test).
- [ ] AC-07 Prod rollout: `ai-egress` healthy, a forward to a host other than the two AI hosts is refused by Linode,
  `/health/ai-egress` Healthy.
- [ ] AC-08 Prod: for 24 h after the switch no OpenAI attempt fails with the country block; large analysis prompts succeed.

## Assumptions

- .NET 10 `SocketsHttpHandler` supports `socks5://` proxies and sends the host name to the proxy (remote DNS);
  verified by the AC-02 test.
- The Iran server can build an Alpine image with `openssh-client` (checked before rollout; if not, the image is built
  elsewhere and loaded, or the tunnel runs as a systemd unit — owner decides then).
