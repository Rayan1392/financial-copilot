# Tasks: OpenAI relay on the foreign (Telepain) server

Status: Gate A: Approved by Kamran on 2026-12-09 — Gate B: Approved by Kamran on 2026-12-09 («برنامه مورد تایید است») — slice 1 rolled back 2026-12-09 (see "Rollback")

## Feature Folder

`198-openai-relay-via-foreign-host` (drafted as 193; renumbered because 193 is taken on `develop`)

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On`: None.
- [x] Owner has added the DNS record `ai-relay.sapioai.ir` (2026-12-09).

## Implementation Tasks

### 1. Slice 1 — relay (ops, no code) — done 2026-12-09 ~23:30 Tehran

- [x] 1.1 Caddyfile backed up (`/etc/caddy/Caddyfile.bak-202612092325`); `ai-relay.sapioai.ir` site appended; `caddy validate` → valid; graceful reload; Caddy active.
- [x] 1.2 AC-03 checked with a one-shot localhost echo upstream: a client-sent `X-Forwarded-For` and the caller IP were not forwarded (only `Host`, `User-Agent`, `Accept`, `Authorization`, `Via`, `Accept-Encoding`). Then pointed at `https://api.openai.com`.
- [x] 1.3 AC-01: from prod, `/v1/models` with the prod key → 200 (×3, ≈ 1.9 s each on new connections); direct call at the same time → 403. AC-02: from a non-allowlisted IP → 403. AC-04: `telepain.ca` 200.
- [x] 1.4 Prod `.env` backed up (`.env.bak-before-ai-relay-20261209T195823Z`); `AiModelProviders__Providers__0__Endpoint=https://ai-relay.sapioai.ir/v1/`; `docker compose up -d api worker`; both containers up, env confirmed, API health 200, no errors in logs.
- [x] 1.4b Help assistant (Feature 194): `HELP_ASSISTANT_BASE_URL=https://ai-relay.sapioai.ir/v1/` added to prod `.env` (backup `.env.bak-before-help-relay-*`); api/worker recreated; env confirmed.
- [x] 1.5 Rollback (also in the design proposal): remove `HELP_ASSISTANT_BASE_URL`, set `AiModelProviders__Providers__0__Endpoint=https://api.openai.com/v1/`, `docker compose up -d api worker`. Relay removal: restore the Caddyfile backup and `systemctl reload caddy`.

### 2. Slice 2 — ArvanCloud automatic fallback

- [x] 2.1 Code: not needed. Feature 195 (`AiModelRoutes`, `AiProviderFallback`) already does one fallback call `OpenAI → Arvan` while the route is `OpenAI` (on `develop`, commit 85d982fa; not in prod image a97b5d7).
- [ ] 2.2 After the release that contains Feature 195: set `ARVAN_AI_API_KEY` in prod `.env` (route stays `OpenAI`, `AI_MODEL_ROUTE_FALLBACK_ENABLED` default `true`), `docker compose up -d api worker`, check the startup line "AI model route: … fallback on Arvan".

## Tests

- [x] No code in this spec. Feature 195's unit tests cover the fallback (its AC-4, AC-5).

## Definition Of Done

- [x] Relay live and verified (AC-01…AC-04).
- [ ] AC-05 after 24 h of prod traffic (no country-block failures on OpenAI attempts).
- [ ] 2.2 after the Feature 195 release.
- [ ] `specs/README.md` index entry.
- [ ] `CHANGELOG.md`: no line (no user-visible change beyond fewer failures; the owner may add one at the next release).

## Rollback 2026-12-09 20:17 UTC

- The help assistant timed out (20 s) through the relay at 20:12 UTC (before: answered in ~3 s).
- Cause: uploads from prod to the foreign host stall above ~20–30 KB (8 and 16 KB pass in ~1.1 s; 32 and 64 KB never
  finish; the same happens towards another site on that host, so it is the Iran→abroad path, not Caddy). A help
  request is ~80 KB and chat requests are large too. The slice-1 check used only a small `GET /v1/models`.
- Prod `.env` rolled back (endpoint `https://api.openai.com/v1/`, `HELP_ASSISTANT_BASE_URL` empty). During the rollback
  `docker compose up -d api worker` stopped on RabbitMQ's slow healthcheck (`rabbitmq-diagnostics -q ping` > 5 s), which
  left api/worker in `Created` for ~2 min until they were started with `docker start`.
- Status: relay not used. Recommendation: ArvanCloud route of Feature 195 (`AI_MODEL_ROUTE_PROVIDER=Arvan`).
  Lesson: verify a relay with a request the size of a real one.
