# User Story: Sapio Native Android App

## Feature Folder

`176-native-android-app`

## Layers / Area

Layers: frontend (native Android), backend, database, ops  
Area: cross-cutting (Authentication, Conversations, AI, FinancialData, Billing, Notifications)

## Priority

P1

## Complexity

XL

## Depends On

None requiring completion of another feature before implementation starts. The deployed staging contracts for the existing mobile workspace, identity, market, watchlist, billing, and Feature 165 inbox must pass the checks in task 1 before their respective screens can be verified. TahlilApp partner confirmation is a dependency of beta.

## References

- [Approved design](design-proposal.md), [Feature development workflow](../FEATURE_DEVELOPMENT_WORKFLOW.md), and [V1 orchestration freeze](../POLICY-V1-FREEZE.md).
- [Feature 153 PWA](../153-mobile-pwa-workspace/spec.md), [symbol picker](../153-mobile-pwa-workspace/changes/starter-cards-symbol-picker/design-proposal.md), [Dastkhat](../153-mobile-pwa-workspace/changes/dastkhat-font-typography/user-story.md), and [Feature 165 inbox](../165-admin-in-app-messages/user-story.md).
- [Domain glossary](../../docs/domain-glossary.md) (Conversation, Message, Symbol, Grounded Analysis), [architecture](../../docs/architecture.md), [API design](../../docs/api-design.md), [Identity operations](../../docs/owned-identity-operations.md), and [plan entitlements](../../docs/authorization-and-plan-entitlements.md).
- [Auth persistence](../../src/backend/FinancialCopilot.Infrastructure/Authentication/Persistence/AuthDbContext.cs), [session service](../../src/backend/FinancialCopilot.Infrastructure/Authentication/OwnedIdentityService.cs), [TahlilApp launch](../../src/backend/FinancialCopilot.Application/Authentication/TahlilApp/TahlilAppLaunchUseCase.cs), and [query replay characterization](../../tests/FinancialCopilot.IntegrationTests/AiQueryIdempotentReplayCharacterizationTests.cs).

## Standards Source Of Truth

Follow `.codex/rules/` and its mirrored `.claude/rules/`, the [feature workflow](../FEATURE_DEVELOPMENT_WORKFLOW.md), and the [repo release process](../../docs/release/release-process.md).

## User Story

As a Sapio user on Android, I want to sign into my existing account and use chat, market information, my watchlist, and account messages in a native app so I can resume my work across Android and the web.

## Business Context

The PWA already serves mobile users at `/m`. The Android app is a second client for the same product. The private beta validates cross-client continuity, the TahlilApp sign-in flow, Persian financial rendering, and behavior on phones and networks in Iran before public distribution is considered.

## Scope

- Existing owned-account login and TahlilApp sign-in, short-lived native access sessions, refresh, sign-out, and account switching. The existing browser flows handle registration, verification, and password recovery when needed.
- New chat and follow-ups, existing PWA starter prompts and symbol picker, conversation history and deletion, server-provided suggested actions, and grounded-analysis price, settings, and confirmation when offered.
- Market overview, watchlist quotes, symbol search and follow/unfollow, profile read view, credits and current plan, and inbox with unread state and replies where the existing conversation permits them.
- Persian RTL, light and dark themes, accessibility, reconnect recovery, a signed private test build, and the staging and device verification in the plan.

## Out Of Scope

Public store submission, checkout and credit purchase, push notifications, Telegram account linking, option practice, native profile editing, starting a support conversation from Android, general offline access or background chat submission, and server-side replay of an AI query. Keep existing web entry points available to users through their normal web navigation.

## Functional Requirements

1. Sign in with an existing email/password account or with TahlilApp. A linked account resolves to the same Sapio actor and tenant used by the PWA. App return links are verified HTTPS links. If a valid account switch is requested, confirm before replacing the current account and clear its local data when switching.
2. Show new chat and symbol selection, and submit through the existing AI facade. Keep one in-flight send per composer. Render server-provided text, tables, charts, citations, quote/report times, confidence where supplied, and suggested actions. Render grounded settings, price, and explicit confirmation whenever present, including when a saved answer contains the current hint. Use a readable fallback for an unknown optional block and display the server's fallback text when available.
3. Use server conversation IDs for history, detail, and deletion. Keep a draft across temporary network loss and app recreation. An interrupted request whose result is unknown enters a distinct state. On reconnect, refresh the known thread or the conversation list for a first turn, and reload usage. Keep the draft and make the uncertainty clear until the original request's outcome is known or the user explicitly sets it aside. History proximity or matching text alone is insufficient to identify a specific request. The app issues no further POST for that ambiguous send.
4. Display shared market data and time of last update. A follow or unfollow in either client is visible in the other after refresh. Use the server's symbol IDs, current quotes, available capabilities, effective plan, and credit quota mode. Display «نامحدود» for an unlimited plan when returned by the API.
5. Show inbox summary, list, thread, read acknowledgements and permitted replies. Acknowledge staff messages after the details are displayed. Match the existing auth and inbox policies for actor, tenant, unread counts, and reply eligibility.

## Data / Schema

Existing conversations, billing, watchlist, profile, inbox, and external-identity mappings remain the data sources. Proposed additive `AuthDbContext` changes: store a native session transport and session-family identifier on `RefreshTokens`, preserving the web path for legacy rows, and add short-lived auth handoff records for the browser request and one-time grant. Store digests of opaque state/grant identifiers, the PKCE challenge, expiry and consumption timestamps, and bound user/tenant identifiers after partner resolution. Use a database-enforced claim/consume operation, unique digest indexes, and an expiry index. Persist no partner codes, raw grants, or raw refresh tokens in these tables. Reuse the existing Auth migration stream and verify forward upgrade and application rollback compatibility.

On device, keep the access token in memory and encrypt the refresh token and any persisted draft/recovery marker with Keystore-backed keys. Scope draft storage by actor and tenant and exclude it from device backups. Keep response, market, and inbox data in session memory for the beta.

## API

| State | Method and route | Contract |
|---|---|---|
| Proposed | `POST /api/auth/mobile/v1/login` | Existing owned credentials and policy. Returns native access/refresh tokens, expiries, and the user/tenant summary. |
| Proposed | `POST /api/auth/mobile/v1/refresh` and `POST /api/auth/mobile/v1/logout` | Native refresh token in a TLS request body. Refresh rotates atomically. Logout revokes the native session family and is safe when repeated. |
| Proposed | `GET /api/auth/mobile/v1/tahlilapp/authorize`, partner return adapter, and `POST /api/auth/mobile/v1/tahlilapp/exchange` | Browser start with app state and S256 challenge, partner exchange and identity resolution on the server, verified App Link with one-time Sapio code and state, and native redemption with the verifier. Return method and path follow the confirmed staging partner contract. |
| Existing | `POST /api/ai/v1/query`, `GET /api/ai/v1/conversations`, `GET /api/ai/v1/conversations/{id}/messages`, and `DELETE /api/ai/v1/conversations/{id}` | Direct API consumption. Reuse current action, paging, availability, answer, and usage fields. |
| Existing | `GET /api/v1/market/summary`, `GET /api/ai/v1/metadata/symbols`, `GET /api/v1/watchlists/me`, and `POST` / `DELETE /api/v1/followed-symbols/me/{externalCompanyId}` | Current read model and membership operations. |
| Existing | `GET /api/auth/v1/account`, `GET /api/auth/v1/profile`, `GET /api/v1/usage/me`, and `/api/v1/in-app-messages/me` routes | Account/profile, plan and available credit, plus inbox summary, list, detail, read acknowledgement, and permitted reply. |

## AI Query Path

Run the existing V2 orchestration through the public facade. The Android app uses API types and server availability to render answers and controls. Respect the current outcome and permission rules for unsupported, gated, or no-data queries. The path segment `/v1` identifies the public HTTP contract version.

## UI

Base the Compose information architecture on `/m` and preserve the existing Persian labels and Dastkhat styles where licensed. Account links expose «پیام‌ها» with its unread indicator. Test back navigation, touch targets, system font scaling, `TalkBack`, chart/table alternatives, Persian dates in Tehran time, and bidirectional strings such as Persian explanations containing `P/E`, `EPS`, signed percentages, or Latin tickers. Keep the composer available above the IME and allow multiline input.

## Non-Functional Requirements

- Use the same bearer actor rules and server-side entitlement checks on shared routes. Enforce native/web refresh transport isolation, per-family atomic rotation and revocation for native tokens, and existing global revocation on password reset or security policy where applicable. Use one client refresh in flight per active session. When an ambiguous rotation cannot be resolved, require a new sign-in and retain recoverable drafts for that actor.
- Use HTTPS for staging and beta, no embedded partner secret or service API key, fixed approved redirect hosts/paths, request rate limits, and `no-store` for sensitive auth responses. Never log passwords, tokens, partner codes, financial prompts, inbox content, or callback query values. Restrict telemetry to operation outcomes, latency, and redacted diagnostics.
- When the user signs out, always clear local session data and cancel pending actor-scoped work, even offline. Revoke the session through the server when reachable. Missing network alone cannot confirm remote revocation. Ignore any late callbacks or API results from a prior session.

## Acceptance Criteria

- [ ] **AC-01** On a physical Android device, an active owned user can sign in, close/reopen the app with an expired access token, and restore the session. A concurrent burst of authorized calls causes one client refresh; server-side concurrent redemption can produce at most one replacement.
- [ ] **AC-02** An existing TahlilApp-only user can return through the verified App Link to the same actor, tenant and plan as on PWA. Wrong state or verifier, an expired or reused code, disabled account, cancellation, link-routing failure, and app absence have safe outcomes. The normal PWA partner launch still works.
- [ ] **AC-03** A chat created on Android opens in PWA and vice versa. A new turn charges as recorded by the shared ledger. History and deletion reflect the same server state after refresh, and unauthorized actor/tenant combinations are rejected.
- [ ] **AC-04** Run parity cases for scanner/lookup, monthly trend, a financial report, a sourced analysis, and a priced grounded action, including live versus saved responses. Verify text/number/unit/source fidelity, rendering of an older payload and unknown optional type, unsupported prompts, and no-data results. No paid action can be taken from a displayed offer until its required confirmation.
- [ ] **AC-05** Across interruption before dispatch and ambiguity after dispatch, the draft is preserved and the app does not replay the POST. On reconnect the app refreshes the applicable history and usage, including a committed first-turn response whose HTTP result was lost. Unresolved status remains visible and the app does not silently discard the draft.
- [ ] **AC-06** Market data timestamps, watchlist sync, finite and unlimited credit display, insufficient-credit state, and inbox unread/read/permitted-reply behavior match the same staged account in PWA.
- [ ] **AC-07** A signed build passes the small-phone, large-font, dark-theme, `TalkBack`, mixed-direction and IME checks, and cold/warm App Link checks. No previous user's data or pending results appear after sign-out or switching accounts. Web refresh isolation and backup exclusions are verified.
- [ ] **AC-08** A signed private build can be installed and upgraded on physical devices with the planned signing identity. Complete the critical paths on internet access in Iran, capture pass/fail evidence and aggregate outcomes, and record operating and rollback steps before distribution.

## Assumptions

- The staging environment exposes the required existing APIs against real Identity, Billing, and PostgreSQL test data, with owned and TahlilApp-linked test users. A mock may exercise the UI, but cannot satisfy the partner or end-to-end acceptance criteria.
- Open decisions on the partner return, private signing/distribution, and supported Android floor are OQ-263–OQ-265 in [open questions](../open-questions.md). Those decisions block the named task or beta acceptance only.
