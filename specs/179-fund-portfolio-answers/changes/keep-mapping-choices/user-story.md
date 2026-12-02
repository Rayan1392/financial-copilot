# User Story: Keep The Admin's Mapping Choices (BUG-093)

## Feature Folder

`179-fund-portfolio-answers/changes/keep-mapping-choices`

## Layers / Area

Layers: frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0)

## References

- `specs/179-fund-portfolio-answers/user-story.md` — preview and confirm of the monthly import (preview lifetime 30 minutes).
- `specs/bugs.md` — BUG-093.
- Code: `src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`, `src/frontend/src/lib/fund-portfolio/import-choices.ts`.
- API: `POST /api/v1/admin/fund-portfolio-imports/{previewId}/confirm` refuses with `PREVIEW_EXPIRED` (410) or `PREVIEW_NOT_FOUND` (404). No API change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin mapping the names of a fund's monthly portfolio workbook,
I want my symbol and link choices to survive an expired preview and a page reload,
so that a long mapping session is never lost.

## Business Context

On 2026-12-02 the owner spent more than 30 minutes picking symbols for the Ahrom workbook. When he pressed «ثبت گزارش», the server answered «مهلت پیش‌نمایش (۳۰ دقیقه) تمام شده است؛ فایل را دوباره بارگذاری کنید.» and every choice was lost: choices lived only in the page state, and a new upload starts them empty.

## Scope

- When confirm is refused with `PREVIEW_EXPIRED` or `PREVIEW_NOT_FOUND`, the page uploads the same file again, carries the choices over to the new preview by normalized name, and confirms once more (one retry only).
- The choices are kept in the browser (`localStorage`), keyed by the file's SHA-256 from the preview. Uploading the same file again restores them, and the page says how many were restored. A successful confirm removes them. Saved drafts older than 14 days are dropped.

## Out Of Scope

- The preview lifetime on the server (stays 30 minutes).
- Saving mappings on the server before confirm.
- Matching rules (BUG-092).

## Functional Requirements

1. **Retry on a gone preview.** On `PREVIEW_EXPIRED` or `PREVIEW_NOT_FOUND`, and only when the selected file is still on the page: preview the file again, show the new preview, keep the fund choice, carry each line choice whose normalized name is still unresolved, then confirm with the new preview id. Any other refusal, or a failure of the retry, is shown as before and the choices stay on the page.
2. **Draft in the browser.** Every change of a line choice is saved under the file's SHA-256. A new preview of a file with a saved draft starts with the saved choices for the names that are still unresolved; the others start as before. Only choices that carry a value (a picked symbol, or a non-empty linked name) are saved.
3. **Untrusted storage.** A draft that cannot be read, has the wrong shape, or is older than 14 days is ignored. Storage failures (quota, private mode) never block the import.
4. **Cleanup.** A successful confirm removes the draft of that file.

## Acceptance Criteria

- [x] AC-01: When confirm is refused with `PREVIEW_EXPIRED`, the page uploads the same file, confirms with the new preview id, and sends the admin's earlier choices.
- [x] AC-02: Uploading the same file again after a reload restores the saved choices and says how many were restored.
- [x] AC-03: A successful confirm removes the saved choices of that file.
- [x] AC-04: A broken or old draft is ignored and the page works as before.
- [ ] AC-05: On production, an admin can pick symbols for more than 30 minutes and still save the report (owner's check).

## Assumptions

- The preview's `fileSha256` is the same for the same file bytes (it is computed by the server from the content).
