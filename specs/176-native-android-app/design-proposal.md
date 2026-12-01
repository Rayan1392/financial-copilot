# Design Proposal: Sapio Native Android App

Status: Gate A: Approved by the owner on 2026-12-01

The owner approved the proposal in the conversation with «گیت A مورد تایید است» on 2026-12-01. The approved scope is a private native Android beta, with TahlilApp sign-in required for beta and native purchases and push deferred.

## Product and architecture

- Build the Android app in Kotlin and Jetpack Compose. Use the existing `/m` workspace as the reference for Persian copy, navigation, typography, and supported product behavior. Preserve the existing account, tenant, conversations, followed symbols, inbox, and Billing entitlements across clients.
- The first beta covers chat and conversation history, market overview, watchlist, basic account and credit display, and inbox. Ship a signed private beta. Evaluate public stores and their payment requirements as a subsequent decision. Option practice, Telegram linking, native purchases, and native push are later work.
- Use one app module under `src/android`, with distinct UI and data packages, ViewModels, lifecycle-aware state, and an HTTPS API client. Compose renders answer cards, tables, and charts from the API. Use shared response fixtures and the PWA as comparison points for financial values, units, labels, and provider links.
- Use the existing .NET AI facade and V2 orchestration, with shared conversations and existing server-side permissions, pricing, and metering. Read available capabilities and any deep-analysis offer or price from the server. The first dependency check is a complete login → question → answer → PWA history walkthrough.

## Sessions and continuity

- Add a native session contract backed by existing Identity, with rotating refresh tokens, a distinct native session transport, and a Keystore-backed encryption key on the device. Reuse existing identity linking, entitlement synchronization, and security-stamp rules. Use the same user and tenant for both channels.
- For TahlilApp sign-in, open the system browser and use a verified HTTPS Android App Link to return a short-lived Sapio code bound to the app's authorization request. Establish the exact supported partner callback and browser behavior in staging, including app absence, cancellation, and preserving the existing web launch. TahlilApp sign-in must work for existing linked users before private beta distribution.
- Keep an unsent draft through temporary disconnects. After an ambiguous chat send, reload relevant server history and billing state; the current query contract can persist duplicate exchanges when replayed. A beta user can review history or set the draft aside. Automatic replay and a resend action depend on a separately scoped server replay contract. See [Feature 153 B-3](../153-mobile-pwa-workspace/tasks.md#153-b3--idempotent-replay-of-the-original-query-result).

## Alternatives and delivery assumptions

A Trusted Web Activity could reuse the PWA surface and reduce initial UI work. Compose is the approved direction for native navigation, rendering, accessibility, and device integration. It requires a separate renderer and compatibility fixtures for the shared API. Shipping only owned email sign-in would simplify the first build, but the approved private beta includes the TahlilApp audience.

The working estimate is 7–9 weeks for a private beta with one Android developer and part-time backend and QA support, conditional on the partner flow, device coverage, and the answer-renderer inventory. The package identity, signing custody, supported-device floor, and partner return contract are tracked in [open questions](../open-questions.md) (OQ-263–OQ-265). See the [user story](user-story.md) and [implementation plan](tasks.md).

Sources: [Feature 153](../153-mobile-pwa-workspace/spec.md), [Sapio API design](../../docs/api-design.md), [Android architecture](https://developer.android.com/topic/architecture/recommendations), [Android App Links](https://developer.android.com/training/app-links/about), and [RFC 8252](https://www.rfc-editor.org/info/rfc8252/).
