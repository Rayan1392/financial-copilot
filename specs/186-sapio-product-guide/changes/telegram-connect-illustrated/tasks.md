# Tasks — telegram-connect-illustrated

Status: Gate B approved 2026-12-08 (with Gate A, owner's card «تأیید طرح و برنامه (A+B)»)

- [x] Backend: `ProductGuideImage`, `ProductGuideSection.Images` (validation), API field, telegram steps + pictures, content version.
- [x] Backend unit test: picture steps, files exist, invalid paths/steps rejected.
- [x] Frontend: types, `StepPicture` (2x, light/dark), hash scroll after load, copy-link button; page tests.
- [x] Pictures: `scripts/telegram-guide-pictures.browser.mjs` + fixture → `public/guide/telegram/*.webp`.
- [x] Browser check: desktop light 1280, phone dark 390; hash lands on section, no horizontal scroll.
- [x] Backend build + unit tests on the owner's machine (no .NET SDK in Claude's environment): UnitTests + API build 0 errors/0 warnings; ProductGuide186 + SupportChannels192 34/34; ArchitectureTests 56/56.
- [x] CHANGELOG [Unreleased] Added line.

## Definition of done
- [x] Build green, tests green outside `specs/test-baseline.md`, acceptance criteria met.
