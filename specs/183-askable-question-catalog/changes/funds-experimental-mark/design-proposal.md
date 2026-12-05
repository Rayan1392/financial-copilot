# Design Proposal: «آزمایشی» mark for the funds topic

Status: Gate A: Approved by Kamran on 2026-12-05

## Request

The owner (2026-12-04): on the empty chat page, write a small «آزمایشی» next to «صندوق‌ها», well placed and without an
ugly combination with the existing «تازه» mark, because not every fund's portfolio has been imported into Sapio yet.

## Design

- **Owner of the fact.** The askable question catalog (`AskableQuestionCatalogContent`) is the single owner of topics,
  so "this topic is experimental" lives there: `AskableTopic` gets an optional `ExperimentalNote` (the reason). A topic
  is experimental exactly when it has a note. Removing the note later removes the mark everywhere; no frontend change.
- **API.** `GET /api/ai/v1/questions/catalog` adds `experimentalNote: string | null` to each topic. Additive and
  backward compatible.
- **Desktop chip row.** «تازه» stays inline and green; «آزمایشی» is a small gold outlined tag on the chip's top edge
  (like a fieldset legend). The chip keeps its size; gold never reads as a second «تازه»; the outlined tag stays quieter
  than the filled marks.
- **Opened catalog (desktop) and phone sheet.** The topic title gets «تازه» and an outlined gold «آزمایشی» pill, and
  the note is a muted line under the title.
- **Out of scope.** Telegram `/ask` and the help reply are unchanged; the phone sheet's jump chips stay plain.

## Verification

Unit (catalog content, topic rule, read keeps the note), integration (endpoint field), Vitest (chip, desktop section,
phone sheet) and the Feature 183 browser script (tag position, contrast >= 4.5:1, nothing clipped, both themes, desktop
and phone widths). Evidence: `evidence/browser/`.
