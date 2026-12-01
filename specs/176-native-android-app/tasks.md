# Tasks: Sapio Native Android App

Status: Gate B: Approved by the owner on 2026-12-01

## Feature Folder

`176-native-android-app`

## Before Starting

- [x] Record explicit Gate B approval on this file before changing code, migrations, or runtime behavior. The owner confirmed «Gate B مورد تایید است» on 2026-12-01 in the conversation.
- [x] Review the [user story](user-story.md), its references, the [repository test baseline](../test-baseline.md), and the [open decisions](../open-questions.md) (OQ-263–OQ-265). Check any blocking decision before its affected task.

## Implementation Tasks

### 1. Confirm contracts and establish the Android build (week 1)

- [ ] Capture sanitized staging fixtures from existing chat live and history, market, watchlist, account, usage, and inbox endpoints. Verify that owned JWT actors have the expected permissions and exercise a scoped read for each capability. Inventory PWA answer blocks and action cards from `src/frontend/src/lib/chat.functions.ts` and the relevant `/m` screens. Identify each renderer's typed fields and fallback, including decoding responses from older conversations.
- [ ] Verify the TahlilApp initiation and return flow with the partner in staging using a linked account. Confirm partner URL, callback method, correlation, browser cancellation, app-absent behavior and preservation of the existing `/launch` entry. Document the result under OQ-263. A mock flow may support UI development while this check is pending. Revisit design approval if the confirmed partner contract requires a material change.
- [ ] Bootstrap a Kotlin Gradle Android project under `src/android`, using Compose, one app module, and a checked-in wrapper and dependency catalog. Set up staging HTTPS and environment-scoped app identity and link configuration. Keep secrets in local or CI secret stores. Add Android CI under `.github/workflows` for lint, unit tests and unsigned or debug builds. An environment-specific test identity can be used until OQ-264 is resolved. Establish supported SDKs from OQ-265 and check Android SDK requirements before selecting the build toolchain.

### 2. Implement native sessions and the first end-to-end pass (weeks 1–3, after task 1 contract checks)

- [x] Add native password login, refresh, and logout on the separate auth API with API and PostgreSQL coverage. Reuse owned Identity rules. Keep native refresh-token families isolated from the web and other mobile devices.
- [ ] Integrate the native session API with the existing TahlilApp application logic after confirming the partner contract.
- [x] Add the additive `AuthDbContext` migration for native refresh families. Serialize rotation, replay handling, and logout per family and verify the bound tenant and security stamp. Cover the rotation race, other device and web isolation, and migration rollback and reapplication on isolated PostgreSQL.
- [ ] Add short-lived broker state/grants and bounded expiry/cleanup as specified in the story once the partner return contract is confirmed.
- [ ] Implement the browser handoff within the confirmed partner contract. Bind the browser request and callback, reuse partner exchange, identity provisioning and entitlement sync, and issue a new Sapio grant for app redemption. Bind it to the initiating state and S256 verifier. Atomically consume the grant and persist the native Auth session, and return tokens only after the commit. Use a configured redirect allowlist, short expiry, replay-safe consumption across instances, and redaction at the proxy, application and app. Serve `/.well-known/assetlinks.json` for the staging and beta hosts that need verified App Links. Scope manifest filters to the planned callback paths. Verify behavior using each actual signing certificate. Preserve the normal web launch for the existing route and exercise it end to end.
- [ ] Build email login, Custom Tabs/system-browser TahlilApp sign-in, callback and account switch, encrypted session persistence, serialized refresh, and sign-out. Restore only the current actor's state. On logout/switch, cancel old work and clear the token, actor caches, and the previous account's draft; ignore late work from the previous session. Transient or ambiguous refresh failures must not trigger a retry loop using the previous refresh token.
- [ ] Complete the vertical slice on a physical staging device: sign in, submit one question, render its response, check a single server-side usage outcome, and reopen the same conversation in PWA. Repeat with an existing TahlilApp-only user once the staging partner path is ready. Capture redacted evidence for AC-01, AC-02 and AC-03 before considering this slice accepted.

### 3. Complete chat and history (weeks 3–5, on the shared API and Android build)

- [ ] Implement Compose shell, composer, starter cards, symbol picker, conversation list/detail/delete and lifecycle-aware state. Reuse the same IDs and server-side actions and capability gates. Render core text, tables, charts, report evidence and links, as well as saved answers, grounding controls and displayed pricing. Require explicit confirmation for credit-consuming actions when required by the same API fields as PWA. Decode old and unknown response blocks without losing readable content. Add checked-in sanitized fixtures with source/test case mapping.
- [ ] Preserve drafts across device rotation, app recreation and temporary disconnection, with actor-scoped encrypted storage and backup exclusions. Distinguish a draft before dispatch from an ambiguous post-dispatch outcome. On reconnect perform safe reads of thread/list and usage; present an unresolved state and a way to set the draft aside. Configure the HTTP client to avoid automatic retry of billable chat POSTs, including low-level connection-failure retry. Verify a response lost after commit and a failure before commit against staging and with deterministic contract tests.
- [ ] Compare live and reopened answers across platforms for the AC-04 representative cases. Verify units, amounts, sources and dates, mixed-direction labels, display of allowed action prices, and a confirm-before-charge interaction where required.

### 4. Complete market, watchlist, account and inbox (weeks 4–6, alongside chat work where practical)

- [ ] Implement market summary, quote freshness, symbol lookup and following via the existing routes. Refresh after mutations and resumption. Verify follow/unfollow in both directions across Android and web with the same account.
- [ ] Implement the basic profile and plan/credit views with the server quota mode and expiry. Refresh usage on appropriate foreground and chat outcomes. Handle insufficient credit and forbidden actions using server problem details without adding a checkout action.
- [ ] Implement inbox summary, unread indicator, page-aware detail/read acknowledgement and allowed reply. Use the existing reply idempotency contract, distinguish inbox reads from chat sends, and keep unread state until acknowledgement succeeds. Compare badge and reply state between clients after refresh.

### 5. Private beta readiness (weeks 6–9, after feature and acceptance checks)

- [ ] Run the staging device matrix: oldest supported Android and current Android, at least two physical phones including a small-screen device, and a physical-device run on internet access in Iran. Exercise verified link routing, expired sessions, network interruption, back navigation, keyboard, dark mode, large text and `TalkBack`, plus installation and update of the signed package. Record device, OS, build, network category and results without test-user data.
- [ ] Confirm package/signing custody and private distribution from OQ-264. Produce a signed APK with `apksigner` verification and test installation and update using the same signing identity. Exclude private keys and credentials from the repo and normal build artifacts. Prepare a support and rollback note covering what to monitor, how to stop distributing a beta build, how to disable the native auth entry without disabling the web flow, and how users can continue in the PWA.
- [ ] Record aggregate login/refresh, App Link, query and rendering outcomes and latency in staging. Establish the initial measured baselines and escalation ownership before distribution. Verify telemetry contains no user text or credentials. Obtain the applicable authorization for distribution and any deploy under the repo release process.

## Data and Change Boundaries

Expected code paths are `src/android`, Android CI, `FinancialCopilot.API` native-auth endpoints and configuration, Application TahlilApp flow and auth ports as needed, and Infrastructure Auth persistence and migrations. Keep the existing chat, conversation, Billing, inbox, market and watchlist storage models. A partner callback adapter and static link association may require a narrow web hosting/configuration change. Continue to verify the existing web launch and affected frontend paths if this adapter touches `src/frontend`. Apply the additive Auth migration before enabling native auth. Test older API code against the upgraded schema so application rollback can preserve existing sessions and stored data.

## Tests

- [ ] Backend: `dotnet test src/backend/FinancialCopilot.sln --configuration Release`, plus focused API/PostgreSQL cases for rotation/consumption races, failure rollback, native/web isolation, actor scope, rate limits, revocation, partner launch, and session eligibility. Track existing failures against `specs/test-baseline.md`.
- [ ] Database: run `dotnet ef migrations has-pending-model-changes --context AuthDbContext` with the Infrastructure and API projects; apply the migration with existing web sessions and partner links in a disposable PostgreSQL instance; verify rollback compatibility and reapply.
- [x] Android: run lint and contract tests, build the debug and instrumentation APKs, and verify the debug signature. Record build and lint results in the implementation report.
- [ ] Run `:app:connectedDebugAndroidTest` and verify UI/navigation, accessibility, lifecycle, signing, upgrade, and App Links on physical devices with the appropriate staging or beta build.
- [ ] Cross-client: verify shared actor/tenant identity, billing, watchlist and inbox using real staging API responses. Cover saved-versus-live answers and ambiguous chat outcomes with a controlled interruption. If web code changes, run the web lint, test, build and typecheck checks and a real-browser partner launch regression pass.

## Definition Of Done

- [ ] Every story acceptance criterion is verified with documented evidence. The full backend and required web/Android checks introduce no failures beyond the repository baseline, and the Android build adds no unexplained lint warnings.
- [ ] OQ-263–OQ-265 are resolved for their affected tasks. Partner, device, migration, signed update and web regression results are recorded. Open deficits and deferred work are recorded in the corresponding repository files.
- [ ] Update affected API, Android setup, rollout and support docs. Coordinate any user-visible changelog entry through the repository release-manager process before a relevant merge. Record the signed beta artifact and distribution authorization when applicable.

## Implementation Evidence

See the [implementation report](ImplementationReport.md) for completed work, test results, and remaining acceptance checks.
