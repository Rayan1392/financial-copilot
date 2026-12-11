# Design proposal: AI egress through an SSH tunnel to the foreign host

Status: Gate A: Approved by Kamran on 2026-12-11 (defaults Q1–Q4: compose service, ai-tunnel user, only OpenAI/Anthropic hosts, Arvan fallback stays off)

## Feature Folder   `201-ai-egress-tunnel`
## Layers / Area    backend|ops · AI
## Priority         P0 (prod AI answers fail with OpenAI's country block)
## Complexity       M
## Depends On       195-ai-model-provider-routes, 198-openai-relay-via-foreign-host (replaces its relay)
## References       specs/198-openai-relay-via-foreign-host/, specs/195-ai-model-provider-routes/, docker-compose.yml,
##                  src/backend/FinancialCopilot.Infrastructure/ServiceCollectionExtensions.cs (AI HttpClients)

## Owner request (2026-12-11)

Calls to OpenAI from the Iran prod server get `403` country block; Anthropic always refuses Iran. Owner wants AI
traffic to leave through a server outside Iran with a real tunnel, not the Caddy relay of spec 198. Option 1 is
OpenAI through the tunnel (Claude later, once the Anthropic account has credit). Option 2 is ArvanCloud, as today.
Owner rule: test before code.

## Tests done (2026-12-11, Iran prod → Linode, all temporary, cleaned up)

| Check | Result |
|---|---|
| Path MTU Iran → Linode | 1200–1472 all pass; not an MTU problem |
| HTTPS POST through Caddy relay `ai-relay` | 10 KB ok; 30/60 KB `502` after 16 s; 120 KB stalls; Caddy logs HTTP/2 `PROTOCOL_ERROR` |
| OpenAI from Linode with `X-Forwarded-For: <Iran IP>` | 401 (location accepted). Headers are not the cause; Caddy strips them anyway |
| Anthropic / OpenAI direct from Iran | Anthropic always 403; OpenAI 401 for small, 403 for ≥ 60 KB |
| SSH SOCKS tunnel (`ssh -N -D`, restricted key) → OpenAI / Anthropic, 10–120 KB, no key | all 401 in 1.2–2.0 s, no stall; exit IP = Linode (India) |
| Same tunnel, prod OpenAI key, `gpt-6-luna` | `/models` 200; 3 small `/responses` 200 (3.4–6.3 s); strict json_schema 200; **68 KB `/responses` 200 in 3.3 s** |
| Same tunnel, Anthropic key, `claude-sonnet-5-5` | key accepted, `400 credit balance is too low` (account has no credit) |

Conclusion: large HTTPS bodies from Iran to the Linode IP are broken in transit (filtering), but the same bytes inside
an SSH session pass. The SSH tunnel is the working transport.

## Proposed design

1. **Tunnel service on the Iran server** — a small compose service `ai-egress` (Alpine + `autossh`) that runs
   `ssh -N -D 0.0.0.0:1080` to the Linode host on port 22033 with `ServerAliveInterval=15`, `ServerAliveCountMax=3`,
   `ExitOnForwardFailure=yes`, a pinned `known_hosts`, `restart: unless-stopped`, and a healthcheck (SOCKS port open).
   The port is reachable only on the compose network, never published on the host. Image built from
   `docker/ai-egress/Dockerfile` in the repo, so it is versioned and deployed with the app.
2. **Restricted login on Linode** — a dedicated user `ai-tunnel` (no shell, no password) whose single key line is
   `restrict,port-forwarding,permitopen="api.openai.com:443",permitopen="api.anthropic.com:443"`. The tunnel can reach
   only those two hosts; no shell, no other forwarding. The private key lives on the Iran server in
   `/opt/sapio/secrets/ai-egress_ed25519` (mode 600), mounted read-only into the container.
3. **Only AI hosts use it (backend)** — one setting block `AiEgress` (`ProxyUrl`, `Hosts`, `ConnectTimeoutSeconds`).
   A single handler factory gives the AI HttpClients (`OpenAiHostedAiModelTransport`, the Feature 195 gateway client,
   `HelpAssistant.Primary` / `.Fallback`) a `SocketsHttpHandler` with a proxy that is used **only** for hosts in
   `Hosts` (default `api.openai.com, api.anthropic.com`). Arvan (an Iranian host), Codal, TSETMC, NADPCO, TahlilApp
   and Telegram gateway calls stay direct. .NET 10 supports `socks5://` natively; the host name is resolved on the
   Linode side. Empty `ProxyUrl` = today's behaviour (that is the rollback).
4. **Failure behaviour** — `ConnectTimeout` 5 s on these handlers, so a dead tunnel fails fast instead of waiting the
   120 s provider timeout. The failure is a transport failure, so the existing Feature 195 one-call fallback to Arvan
   applies when `AI_MODEL_ROUTE_FALLBACK_ENABLED=true` and an Arvan key is set. With the Arvan key off (as now), a
   tunnel outage means AI answers fail with the normal error message.
5. **Visibility** — a readiness sub-check `ai-egress` (TCP connect to the SOCKS port, result cached 30 s) reported as
   Degraded, not Unhealthy, so a tunnel outage never takes the API down. Log one structured warning per state change
   (up → down, down → up), not per request.
6. **Spec 198 relay** — the Caddy site `ai-relay.sapioai.ir` stays untouched in this change; removing it is a separate
   small ops step after the tunnel runs in prod.

Claude: once the Anthropic account has credit, Claude can be added as another provider through the same tunnel.
Anthropic's OpenAI-compatible endpoint may not honour `response_format` (json_schema), which our analyses need, so
Claude as primary is a separate change (native Messages adapter or verified compat endpoint) — out of scope here.

## Rollout (after Gate B, each server step with the owner's OK)

1. Linode: create user `ai-tunnel` + key line (backup `authorized_keys`).
2. Iran: generate key into `/opt/sapio/secrets/`, pin Linode host key, set `.env` `AI_EGRESS_PROXY_URL=socks5://ai-egress:1080`.
3. Release; `docker compose up -d ai-egress api worker`. Check: readiness shows `ai-egress` healthy, logs show OpenAI
   answers without 403.
4. Rollback: `AI_EGRESS_PROXY_URL=` (empty) + `docker compose up -d api worker`.

## Risks

- The SSH session itself could later be throttled or blocked by the same filtering. Plan B: Xray VLESS+Reality or
  Hysteria2 on Linode behind the same `AiEgress:ProxyUrl` (SOCKS stays the interface, no app change).
- Single foreign host (Linode, 1 vCPU, shared with Telepain). SSH forwarding is cheap; no extra load beyond the bytes.
- Exit is India: OpenAI and Anthropic both accept it today (tested).

## Questions for the owner (Gate A)

- Q1 Tunnel runs as a compose service on the Iran server (recommended: versioned, deployed with the app) or as a
  systemd unit on the host?
- Q2 Dedicated `ai-tunnel` user on Linode limited to the two AI hosts (recommended) or root's key?
- Q3 Only OpenAI and Anthropic hosts go through the tunnel (recommended), or all foreign hosts?
- Q4 Keep the Arvan fallback off for now (a tunnel outage = failed answers) or turn it on with Claude Haiku (cheapest)?
