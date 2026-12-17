# Tasks: interpretation-lines (BUG-168)

Status: Implemented 2026-12-17 — Gates A+B approved by the owner 2026-12-17.

- [x] 1. `bullet-lines.ts` helper `breakBulletLines(content)`, used by `markdown-message.tsx`, adds a hard break before a line starting with «•» and after such a line (skips code fences and `|` table rows); applied to every Markdown block `MarkdownMessage` renders.
- [x] 2. Unit test in `__tests__/markdown-message.test.tsx` with the owner's interpretation block: the block is one paragraph with 5 `<br>`, text unchanged; a plain two-line paragraph gets no `<br>`.
- [x] 3. Run frontend lint, type check and tests. (Two failures also present on develop before the change: `markdown-message.test.tsx` quarterly table «سال مالی 1405، فصل 2», `monthly-product-trend-chart.test.tsx` failed product trend message; tsc errors only in unrelated routes.)
- [x] 4. `specs/bugs.md` BUG-168 status, CHANGELOG [Unreleased] «Fixed» line (Persian).

## Definition of done

- [x] Acceptance criteria 1–4 of `user-story.md` met; PR into develop.
