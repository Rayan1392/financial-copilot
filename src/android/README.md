# Sapio Android

This Kotlin and Jetpack Compose client uses Sapio's shared .NET API for chat, history, market, watchlist, account, and inbox. See [Feature 176](../../specs/176-native-android-app/tasks.md) for scope and verification status.

## Local debug build

Install JDK 17 or newer, Android SDK Platform 36 and Android Build Tools 35.0.0. Set `ANDROID_HOME` or create an ignored `local.properties` with `sdk.dir`. A build without an API origin shows the sign-in screen with credential entry disabled. For local emulator work, explicitly pass `-PsapioUseEmulatorBackend=true` to use `http://10.0.2.2:5074` for API calls and `http://10.0.2.2:8080` for web links. Use the HTTPS configuration below for physical devices.

1. Apply the Auth migrations to a development or staging database using [Identity operations](../../docs/owned-identity-operations.md).
2. Set `Authentication__NativeAndroid__Enabled=true` in the API process environment and start the API. Use an existing verified Sapio test account in the same environment.
3. From this directory build and test using the Gradle wrapper.

```powershell
.\gradlew.bat -PsapioUseEmulatorBackend=true :app:lint :app:testDebugUnitTest :app:assembleDebug
```

For Linux or macOS run `bash ./gradlew` with the same tasks. The debug output is `app/build/outputs/apk/debug/app-debug.apk`.

## Staging configuration

Pass the API and web origins for the same environment. Both Gradle properties accept an HTTPS origin without a path. A separately managed staging application ID can be passed as `sapioApplicationId`.

```powershell
.\gradlew.bat :app:assembleDebug '-PsapioApiOrigin=https://api.staging.example' '-PsapioWebOrigin=https://staging.example'
```

The package and signing identity for the private beta remain decisions in [OQ-264](../../specs/open-questions.md) and must be established before delivery. The build's provisional minimum is Android 9, with device validation tracked in OQ-265. TahlilApp-only sign-in and verified App Link testing depend on the confirmed partner return contract in OQ-263.

The client saves the native refresh token and unresolved composer draft in encrypted, backup-excluded storage. If a chat request may have been accepted but its response was lost, the app refreshes history and available credit and preserves the draft for review. Each new user-authorized send is submitted once.
