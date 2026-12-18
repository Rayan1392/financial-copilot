# BUG-171 Help assistant times out through the AI egress tunnel — design proposal

Status: Approved at Gate A by Kamran on 2026-12-18 15:14 UTC (option «A now + B code fix»)
Date: 2026-12-18
Layers / Area: backend, ops · AI (HelpAssistant), AI egress (F201)

## What happened

- 2026-12-18 15:07, 15:08 (owner) and 15:10 (Claude's test) UTC: `/api/ai/v1/help/ask` answered
  «دستیار راهنما الان در دسترس نیست…» after exactly 20 s. Admin log: outcome `timeout`, provider OpenAI,
  gpt-6-luna, attempts 1, tokens 0, no fallback. API log: `Help assistant timeout … latencyMs=20004`.
- Last successful model answer: 2026-12-16 22:43 (26.6k input tokens, 3.8 s). Corpus grew only ~2 % since
  (hash babaf5affe0d → a0aae2de1b35), so prompt size is not the cause.
- `/health/ai-egress` = Healthy (28 ms) and the ai-egress container log is empty for 3 h.
- Server at 15:12: load 2.6, swap full (127/127 MB), the v2.8.0 deploy (started 14:41) was still in
  `dotnet restore` after 31 min, i.e. the server's outbound network was slow/busy. All containers still on
  ef817b8 (v2.7.0). Main chat answered at 14:48–14:53 (one LLM answer took 36.5 s).

## Cause (as far as proven)

1. The OpenAI call through the SSH tunnel got no response within 20 s while the server's outbound network was
   congested (deploy build downloading packages). Not yet proven whether the tunnel path or OpenAI itself was
   slow: the two curl tests through the SOCKS proxy (small and 100 KB body) were not run.
2. The helper has no slack for a slow path: one attempt, a 20 s total timeout on a non-streamed request
   (`HELP_ASSISTANT_TIMEOUT_SECONDS` default 20), timeout is not retried, no fallback (Arvan off).
3. The egress health check only opens a TCP connection to `ai-egress:1080` (AiEgressMonitor). A tunnel whose
   SSH session is up but carries nothing useful still shows Healthy, so nobody is warned.
4. Every deploy builds images on the prod server and shares its slow outbound link with live AI calls.

## Proposed fix

A. Now, no code (needs owner OK for each server step): once the v2.8.0 deploy finishes, ask the helper again.
   If it still times out, run the two read-only curl tests through the tunnel. If the path is just slow, set
   `HELP_ASSISTANT_TIMEOUT_SECONDS=45` in prod `.env` and recreate api.

B. Code (recommended, one small PR):
   1. Stream the Responses API call (`stream: true`) with a first-byte timeout (15 s) and an idle timeout
      (15 s between chunks) under a total cap (60 s). A slow but working model finishes; a dead path fails in
      15 s instead of 20. One retry on a first-byte timeout when the total budget allows.
   2. Real egress probe: AiEgressMonitor opens a SOCKS5 CONNECT to api.openai.com:443 and completes a TLS
      handshake every 60 s (no request, no key). Health shows Degraded with the reason when that fails, and the
      admin help-assistant status tab shows the last probe result and time.
   3. Separate user text for a timeout («دستیار راهنما الان کُند پاسخ می‌دهد؛ چند لحظهٔ دیگر دوباره بپرسید»)
      from "not available"; no allowance unit is used (already refunded today).
   4. Backlog only: build images off the prod server (GitHub Actions → registry) so deploys don't compete with
      live AI traffic. Separate feature, not in this fix.

## Alternatives

- Only raise the timeout (A without B): cheapest, but users still wait 45 s on a dead path and health stays
  blind.
- Turn the Arvan fallback back on: works around the tunnel but owner turned it off for cost.

## Risks

- Streaming changes response parsing (JSON answer assembled from deltas); covered by unit tests with a fake
  SSE stream. Main chat transport is not touched.
- The probe adds one TLS handshake per minute to OpenAI through the tunnel (negligible).
