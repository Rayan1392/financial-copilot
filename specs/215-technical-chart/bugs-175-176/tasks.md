# Implementation plan
Gate A approved by Kamran on 2026-12-19.
Status: Gate B: Approved by Kamran on 2026-12-19
- [x] T1 Reproduce both reports using controlled quote fixtures and advanced tools enabled. Capture baseline at 375 and 1224px. Identify touch route separately from desktop width.
- [x] T2 BUG-175 Measure the formatted quote and inset it inside plot bounds. Avoid legend and axis overlap, clamp at vertical extremes, use a compact fallback when necessary. Keep the dashed guide at the original price. AC1.
- [x] T3 BUG-176 Scope responsive grid to touch tool choices. Replace fixed 40px square with flexible columns, 44px minimum targets, 8px gaps and 12px wrapping text. Keep other controls intact. AC2.
- [x] T4 Test bounds, short and long prices, label separation, selection and focus. Verify both themes at 375, 390, 768 and 1224px, including zoom, resize and full screen. Check desktop separately. AC1–3.
- [ ] T5 Run chart tests and frontend build, record evidence, update specs/bugs.md and Persian Unreleased after verification. No tag or deploy.

## Local verification, 2026-12-19
Chrome with mocked API and auth, actual chart routes and locally compiled toolbar CSS. Reproduced the 375px collision with MA200 and 5.3px of caption overlap. After the change the quote starts at x=247 instead of 9 and the captions have 43px clearance. Both themes passed at 375, 390, 768 and 1224px on the touch route and 1280px on desktop. Exercised touch selection, full screen, resize, zoom, focus and Enter. Seven standalone quote placement checks passed. Local screenshot pairs old/new-375-0.png and old/new-375-1.png are outside Git in price-web-verify/src/frontend.
T5 partial. Automated review blocked Vitest and Vite production build because of attempted external telemetry. Messenger clients and live production data were not tested.
