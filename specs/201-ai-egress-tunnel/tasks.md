# Tasks: AI egress through an SSH tunnel to the foreign host

Status: Gate A: Approved by Kamran on 2026-12-11 — plan proposed, Gate B not approved

## Feature Folder

`201-ai-egress-tunnel`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On done: 195 (released v1.87.0/v1.89.0), 198 slice 1 (relay; reverted, docs only).
- [ ] Read `user-story.md` and its references.
- [x] No open question blocks this spec.

## Implementation Tasks

### 1. Backend: AI egress proxy (Infrastructure, `AI/Egress/`)

- [ ] `AiEgressOptions` (`ProxyUrl`, `Hosts`, `ConnectTimeoutSeconds` = 5) bound from `AiEgress`, validated on start (FR-5).
- [ ] `AiEgressProxy : IWebProxy` — proxy for listed hosts, `IsBypassed` true for all others (FR-2).
- [ ] `AiEgressHandlerFactory` → `SocketsHttpHandler { Proxy, UseProxy, ConnectTimeout }`; no proxy when `ProxyUrl` empty (FR-1, FR-4).
- [ ] Apply via `ConfigurePrimaryHttpMessageHandler` to `OpenAiHostedAiModelTransport`, the Feature 195 gateway
      client and `HelpAssistant.Primary` / `.Fallback` (FR-3), in API and worker.

### 2. Backend: visibility (API)

- [ ] `AiEgressMonitor` (BackgroundService, only when proxy set): 60 s TCP probe, 3 s timeout, logs state changes (FR-7).
- [ ] `AiEgressHealthCheck` tagged `ai-egress`; `/health` predicate excludes it; map `/health/ai-egress` (FR-6).

### 3. Ops

- [ ] `docker/ai-egress.Dockerfile` (Alpine + openssh-client) + entrypoint script (FR-8).
- [ ] `docker-compose.yml` service `ai-egress` + env `AiEgress__*` on api and worker (default empty proxy);
      `docker-compose.local-build.yml` build entry.
- [ ] `ops/deploy/prod-deploy.sh`: add `ai-egress` to `OPTIONAL_SERVICES` (FR-9).
- [ ] Runbook `docs/operations/ai-egress-tunnel.md`: Linode user + restricted key, Iran key + known_hosts, `.env`, verify, rollback.

## Tests

- [ ] Unit: options validation, proxy host matching, handler without proxy (AC-01, AC-03).
- [ ] Integration: fake SOCKS5 `TcpListener` — OpenAI host goes through it, Arvan host does not (AC-02); unreachable proxy fails fast (AC-04).
- [ ] Health: `/health` Healthy with tunnel down, `/health/ai-egress` Degraded; monitor logs only on change (AC-05, AC-06).

## Rollout (each server step with the owner's OK, via Remote Control)

- [ ] Check the Iran server can build the Alpine image (no change).
- [ ] Linode: user `ai-tunnel` + key line (backup), verify forward to another host is refused (AC-07).
- [ ] Iran: key + known_hosts in `/opt/sapio/secrets/ai-egress/` (600), `.env` `AI_EGRESS_PROXY_URL=socks5://ai-egress:1080`.
- [ ] Release; `/health/ai-egress` Healthy; watch 24 h of AI calls (AC-08).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated: `specs/README.md` index, runbook, `docs/handoff.md` state if listed.
- [ ] `CHANGELOG.md`: Persian line under `[Unreleased]` only when the owner switches the tunnel on in prod
      (proposed: «پاسخ‌های هوش مصنوعی دیگر به‌خاطر محدودیت منطقه‌ای OpenAI قطع نمی‌شوند»).
- [ ] Deferred: Claude provider (Anthropic credit + json_schema adapter) → `specs/backlog.md`.
