# Tasks: interpretation-lines (BUG-168)

Status: Proposed — waiting for Gates A+B (owner).

- [ ] 1. `markdown-message.tsx`: helper `breakBulletLines(content)` adds a hard break before a line starting with «•» and after such a line (skips code fences and `|` table rows); applied to every Markdown block `MarkdownMessage` renders.
- [ ] 2. Unit test in `__tests__/markdown-message.test.tsx` with the owner's interpretation block: 1 paragraph + 6 `<br>`, text unchanged; a plain two-line paragraph gets no `<br>`.
- [ ] 3. Run frontend lint, type check and tests.
- [ ] 4. `specs/bugs.md` BUG-168 status, CHANGELOG [Unreleased] «Fixed» line (Persian).

## Definition of done

- [ ] Acceptance criteria 1–4 of `user-story.md` met; PR into develop.
