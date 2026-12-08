# User story — Illustrated «اتصال تلگرام» steps on /guide

## Feature Folder   `186-sapio-product-guide/changes/telegram-connect-illustrated`
## Layers / Area    backend, frontend · Telegram, cross-cutting
## Priority         P2
## Complexity       S
## Depends On       186-sapio-product-guide
## References       design-proposal.md (this folder), src/backend/FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs, src/frontend/src/components/app/product-guide/product-guide-page.tsx

As a user who wants Sapio in Telegram, I want the guide to show each step of connecting my account with a picture,
and support wants to send one link that opens exactly that part of the guide.

## Scope
- Six text steps for section `telegram` (one owner: server content; the chat guide answer reads the same text).
- Optional pictures per step (`images`: step, light path, dark path, alt) on any guide section; Telegram has four.
- Pictures redrawn with a neutral user (no real name, email or credit), 2x, light and dark; the Telegram screen is the
  owner's screenshot of the public bot.
- `/guide#<section>` scrolls to the section after the guide is read; copy-link button beside each section title.

## Out of scope
The Telegram link flow itself; pictures for other sections.

## Acceptance criteria
1. `/guide#telegram` opens with the «تلگرام» section at the top (desktop and phone).
2. Steps 2–5 each show their picture; the dark theme shows the dark files.
3. No picture shows a real person's name, email or credit.
4. A picture path outside `/guide/`, or for a step the section does not have, fails at startup (constructor check);
   a test fails when a picture file is missing.
5. Older clients and servers keep working (`images` optional in the frontend type).

## Assumptions
- The Telegram screenshot (Chrome «Open Telegram Desktop» prompt + bot page) stays one version for both themes.
