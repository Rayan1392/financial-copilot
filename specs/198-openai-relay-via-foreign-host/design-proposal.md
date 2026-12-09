# Design proposal — Feature 198: OpenAI relay on the foreign (Telepain) server

Status: Approved (Gate A) by Kamran on 2026-12-09, all three open questions as recommended (pass-through key, ArvanCloud fallback, `ai-relay.sapioai.ir`)

## Feature Folder   `198-openai-relay-via-foreign-host`
## Layers / Area    ops · AI, cross-cutting
## Priority         P0 (production AI answers fail intermittently)
## Complexity       S
## Depends On       None
## References       docker-compose.yml (api `AiModelProviders__Providers__0__Endpoint`, worker shares the same env anchor),
                    src/backend/FinancialCopilot.Infrastructure/ServiceCollectionExtensions.cs (`OpenAiHostedAiModelTransport` HttpClient, BaseAddress = registration Endpoint),
                    src/backend/FinancialCopilot.Infrastructure/AI/ModelProviders/OpenAiHostedAiModelTransport.cs (POST `responses`, Bearer key),
                    src/backend/FinancialCopilot.Application/AI/ModelProviders/AiModelProviderServices.cs (candidate loop by Priority),
                    docs/deployment/deploy-develop-to-vps.md (Linode gateway, SSH port 22033), specs/014-ai-model-provider-abstraction, specs/049-llm-provider-switching-deepseek-support

## Owner request (2026-12-09)

Prod (<prod-server-ip>, Iran) gets random `403 unsupported_country_region_territory` from OpenAI (BUG-136; 21 of 56
`gpt-6-luna` calls failed on 2026-12-09). Run a light service on the foreign server <foreign-host-ip> (the one that runs the
Telegram gateway; owner calls it the Telepain server) that makes the OpenAI calls, and have Sapio call it instead of OpenAI.

## Discovery (read-only, 2026-12-09 ~23:15 Tehran)

Reachability from the Iran prod server to <foreign-host-ip>:

| Check | Result |
|---|---|
| ICMP ping | 4/4, RTT ≈ 232 ms |
| TCP 80 / 443 | open (Caddy) |
| TCP 22033 (sshd) | open; TCP 22 and 8080 closed |
| HTTPS `tg-gw.sapioai.ir` (already resolves to <foreign-host-ip> on prod) ×5 | all answered; connect ≈ 0.33 s, TLS done ≈ 0.59 s, total ≈ 0.82 s on a new connection |
| `https://api.openai.com/v1/models` directly from Iran | 403 in 0.39 s (the country block) |
| `https://api.openai.com/v1/models` from Linode (no key) | 401 in 0.30 s, connect 3 ms: OpenAI accepts the Linode location |

So Iran → Linode over HTTPS works today, and prod **already** calls `tg-gw.sapioai.ir` on that host. Linode → Iran
also works (the gateway posts to the Sapio API).

The Linode host (Ubuntu 24.04, **1 vCPU, 2 GB RAM, ~900 MB available, load ≈ 1.0**, disk 66 %) is shared with the
Telepain product (`telepain.ca`, its frontend/backend/rabbit/postgres/redis containers). Caddy fronts ports 80/443 and
already has the pattern we need:

```
tg-gw.sapioai.ir {
	@iran remote_ip <prod-server-ip>
	handle @iran { reverse_proxy 127.0.0.1:5088 }
	respond 403
}
```

Sapio side: the OpenAI endpoint is configuration, not code. Both `api` and `worker` read
`AiModelProviders__Providers__0__Endpoint` (prod `.env` today: `https://api.openai.com/v1/`); the transport posts
`responses` relative to it with `Authorization: Bearer <OPENAI_API_KEY>`. Calls are not streamed. The candidate loop
already tries the next enabled provider by `Priority` when one fails; ArvanCloud (`Abravran`, priority 20) is
registered but disabled. Only one `OpenAI` registration can be active (the named HttpClient picks the first OpenAI
adapter), so "relay first, then direct OpenAI" is not possible without code.

Help assistant (Feature 194, on prod): its own section `HelpAssistant:Primary` with `BaseUrl` (`HELP_ASSISTANT_BASE_URL`,
empty = `https://api.openai.com/v1/`). It needs the same relay address. *(Corrected 2026-12-09 after Gate B: the first
draft was read from an old local checkout and said the helper calls no model.)* With these two settings every
OpenAI call in `api` and `worker` goes through the relay.

## Proposed design

**No new service. Use the Caddy already on the Linode host as the relay.** A new .NET/YARP container would cost RAM and
CPU on a box that is already at load 1.0 on one core, and would need its own build, image, deploy and health story.
Caddy is already running, has TLS, and already enforces the Iran-IP allowlist for the gateway.

1. **DNS**: new record `ai-relay.sapioai.ir` → `<foreign-host-ip>` (owner, in the sapioai.ir DNS panel). Caddy gets the
   certificate itself (port 80 is open). A separate hostname keeps the AI relay independent of the Telegram gateway.
2. **Caddy site** (appended to `/etc/caddy/Caddyfile`, existing sites untouched; `caddy validate` before a graceful
   `systemctl reload caddy`, previous file kept as `Caddyfile.bak-<date>`):

   ```
   ai-relay.sapioai.ir {
   	@iran remote_ip <prod-server-ip>
   	handle @iran {
   		reverse_proxy https://api.openai.com {
   			header_up Host {upstream_hostport}
   			header_up -X-Forwarded-For
   			header_up -X-Forwarded-Host
   			header_up -X-Forwarded-Proto
   			header_up -X-Real-IP
   		}
   	}
   	respond 403
   }
   ```

   The `X-Forwarded-*` lines matter: without them Caddy would tell OpenAI the Iran IP. Exact syntax is checked with
   `caddy validate` at Gate B.
3. **Key handling (recommended for slice 1): pass-through.** Sapio keeps sending its own OpenAI key; the relay stores
   no secret. Only the prod server IP can use the relay. Alternative (OQ-a): the key lives only on Linode, Sapio sends a
   relay token, Caddy checks it and swaps in the real key (needs a systemd `EnvironmentFile` for Caddy on the shared host).
4. **Sapio switch (prod `.env`, no code, no image)**:
   `AiModelProviders__Providers__0__Endpoint=https://ai-relay.sapioai.ir/v1/`, then `docker compose up -d api worker`.
   Rollback = put `https://api.openai.com/v1/` back and the same command.
5. **Fallback if Linode is filtered from Iran**: enable ArvanCloud as priority 20 (OQ-b); the existing candidate loop
   then falls back on a failed relay call. Its capabilities lack WebSearch, so web-search answers would still fail.
6. **Verification**: from prod, `curl https://ai-relay.sapioai.ir/v1/models` with the key → 200; a request from another
   IP → 403; then watch a day of AI attempt telemetry for `hosted_provider_unavailable` (expected ≈ 0, was 21/56).

## Cost and risk

- Latency: +1 Iran↔Linode round trip per call (≈ 0.25–0.5 s with pooled connections, ≈ 0.8 s on a new TLS connection),
  small against model calls of several seconds.
- Single point of failure: the Linode host and the Iran→Linode path. Mitigated by OQ-b and by the one-line rollback.
- Shared host: a Caddy reload touches the Telepain sites; `caddy validate` first and a graceful reload keep them up.
- OpenAI policy: traffic will come from a Linode (US) IP; the account and billing are unchanged.

## Alternatives considered

- **.NET YARP service on Linode** (coordinator's first idea): more control (logging, auth, metrics), but a new deployable
  on a 1-core box for a job Caddy already does. Worth it only if we later need per-call logging or quotas on the relay.
- **Path on `tg-gw.sapioai.ir`** (`/openai/*`): no DNS change, but couples the AI path to the gateway hostname.
- **ArvanCloud only**: already wired, but a different model (Gemini) and no web search.

## Open questions for the owner

- **OQ-a** Key: pass-through (recommended) or key only on Linode with a relay token?
- **OQ-b** Enable ArvanCloud as automatic fallback (priority 20) now, or keep it off?
- **OQ-c** Hostname `ai-relay.sapioai.ir` OK? You add the DNS A record.

## Out of scope / noticed in passing

- BUG-136 logging: the transport still hides OpenAI's error text on 403; separate change.
- Hardening of other services on the foreign host was handled outside this spec.

## Post-Gate-B notes (2026-12-09)

- The spec number moved from 193 to 198: 193 is taken on `develop` (`193-public-guides-crawlable`).
- Slice 2 (ArvanCloud fallback) needs no new code: Feature 195 (`AiModelRoutes`, on `develop`, not yet released) already
  sends one fallback call to `Arvan` on region refusal, 429, 5xx or timeout while the route stays `OpenAI`. After 195 is
  released, setting `ARVAN_AI_API_KEY` in prod `.env` turns the fallback on.
