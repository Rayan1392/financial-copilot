# Implementation Report: Sapio Native Android App

## Implemented

- `src/android` contains the Kotlin and Compose client, a Gradle wrapper, dependencies, and emulator/staging configuration. It includes email login, chat and history, market, watched symbols, profile, credits, and inbox. It uses Sapio's existing data and API contracts. The configured web origin opens the same conversation in the PWA.
- The client preserves unresolved chat drafts in actor-scoped encrypted storage and does safe reads on reconnection. Its transport uses one-shot request bodies for chat, with unit coverage for a lost response and `503 Retry-After`.
- The API exposes native password sign-in, refresh and logout behind `Authentication:NativeAndroid:Enabled`, which defaults off. The additive Auth migration stores native refresh families. Rotation serializes per family and reuses the existing account, tenant and security checks. A native replay revokes only its family.

## Verification

- Gradle assembled the debug APK at `src/android/app/build/outputs/apk/debug/app-debug.apk` and the instrumentation test APK. `apksigner` verified the debug APK. Its application ID is `ir.sapioai.android.staging`, with minimum API 28 and target API 36. All five Android contract tests passed. Lint reported zero errors and 13 warnings: 12 dependency and toolchain update notices plus the recommendation for explicit legacy backup rules. Older Android builds disable backup with `allowBackup=false`; session and draft files use the no-backup directory, with modern device-transfer rules in the manifest.
- The focused regression run passed 38 integration tests covering owned web identity, web TahlilApp launch, chat replay characterization, and native auth. A subsequent run passed all 4 native-auth tests, including the added PostgreSQL migration rollback and reapplication check with an existing web session. EF reported no pending Auth model changes.
- The architecture suite passed all 41 tests. The full unit suite passed 5,428 of 5,456 cases. Twenty-seven failed cases matched the documented baseline. The additional analytical-prompt assertion failed identically on the clean `develop` worktree at `5cb5a0c4`.
- The market, watchlist, and inbox check passed 13 of 14 cases. The market-summary fixture returned an empty gainers list and failed identically on clean `develop` at `5cb5a0c4`.
- During the first integration run a fixture inherited the workstation's development database and created one synthetic account with its initial free-credit data. The test data was removed from that local database and the cleanup was verified. The final API tests explicitly bind both Auth and Billing to disposable PostgreSQL databases. The web fake email fixture now explicitly overrides both SMTP credential fields.

## Remaining Acceptance Checks

- OQ-263 requires the confirmed TahlilApp initiation/return contract and access to a linked staging account. The browser handoff, App Links, and its short-lived grant persistence remain pending. The existing web TahlilApp launch passed its regression tests.
- The physical Android device and staging comparison are required to verify chat and credit continuity with PWA, actual financial rendering, `TalkBack`, reconnect behavior on an Iran connection, and signed install and update. The local ADB inventory showed zero connected devices. Existing API contract fixtures are synthetic test data.
- Private beta signing, application identity and distribution depend on OQ-264. Android 9 is provisional until the beta device floor is validated under OQ-265.

## Login Review on a Physical Phone

- The first debug APK used the Android emulator host `10.0.2.2`. The owner's phone could therefore see a connection error on login. A credential-free check returned HTTP 200 from the production API health endpoint and HTTP 404 from `POST /api/auth/mobile/v1/login`. A phone build requires an explicit HTTPS API origin with the native endpoint enabled.
- The sign-in screen now follows PWA's account copy, password reveal, password recovery, and guidance to TahlilApp. A build without an API origin disables credential entry, and the emulator backend requires an explicit build option.
