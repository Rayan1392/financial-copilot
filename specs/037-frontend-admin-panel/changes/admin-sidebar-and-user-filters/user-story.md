# User Story: Admin sidebar that fits the screen, collapsible user filters

## Feature Folder

`037-frontend-admin-panel/changes/admin-sidebar-and-user-filters`

## Layers / Area

Layers: frontend
Area: Administration

## Priority

P1

## Complexity

S

## Depends On

None

## References

- `specs/037-frontend-admin-panel/changes/admin-sidebar-and-user-filters/design-proposal.md` (approved at Gate A)
- `specs/bugs.md` BUG-091 (data links added to the sidebar), BUG-094 (this sidebar overflow)
- `src/frontend/src/components/admin/admin-page.tsx` (`AdminPage`, `UsersPanel`)
- Tests: `src/frontend/src/components/admin/__tests__/admin-data-links.test.tsx`,
  `src/frontend/src/components/admin/__tests__/ai-conversation-logs-panel.test.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an administrator on a laptop,
I want every admin menu item readable inside the sidebar and a compact user search whose filters I open only when I
need them,
so that I can reach every admin page and find users without scanning a wall of controls.

## Business Context

The owner reported on 2026-12-02 that the admin menu is broken on desktop and laptop screens (items below the dark
background are unreadable) and that the user filters are badly placed.

## Scope

- Desktop sidebar layout, grouping, item size, icons and active/focus states.
- The user directory filter form: toolbar, collapsible panel (closed by default), labelled groups, active filter
  chips, clear action.

## Out Of Scope

- Jalali pickers for registration/last-login dates (OQ-317).
- The welcome card above each admin tab (backlog).
- Mobile navigation pattern (kept as today), backend and API.

## Functional Requirements

1. On `lg` screens the admin panel fills the screen under the app header and its content column scrolls inside; the
   sidebar spans that full height, its header and account card do not scroll, and the menu between them scrolls when
   it does not fit. No menu item renders outside the sidebar background.
2. Menu items are one line; the description is the item's tooltip. Items are grouped under «کاربران و پشتیبانی»,
   «دسترسی و سازمان», «مالی و ممیزی» and «مدیریت داده»; a group with no permitted item is not shown.
3. Data links keep their routes and permission rules from BUG-091 and carry an outward-arrow mark.
4. The user filter panel is closed when the users tab opens; the «فیلترها» button toggles it and reports its state
   with `aria-expanded`.
5. The «فیلترها» button shows the number of applied panel filters.
6. Applied panel filters are listed as chips; removing a chip clears that filter and reloads the list from page 1.
   «پاک کردن همه» clears all panel filters and reloads from page 1.
7. Every panel field has a visible label; the panel footer holds «پاک کردن فیلترها» and «اعمال فیلترها».
8. The directory request built from the same inputs is unchanged.

## UI (if any)

`/admin`, users tab. Persian labels as listed above; RTL; tooltips via `title`.

## Non-Functional Requirements

Keyboard: the toggle, chips and menu items are buttons/links with visible focus. Reduced motion: the panel's
entrance animation is skipped.

## Acceptance Criteria

- [x] AC-01: At 1366×768 every sidebar item is on the dark background and the sidebar reaches the bottom of the
      screen; the menu scrolls when it does not fit.
- [x] AC-02: Sidebar groups appear only when they contain an item; the BUG-091 data link tests stay green.
- [x] AC-03: The users tab opens with the filter panel closed (`aria-expanded="false"`); clicking «فیلترها» opens it.
- [x] AC-04: After applying a status filter, a chip «وضعیت: …» and the count «۱» appear; removing the chip reloads
      the directory without the status filter, from page 1.
- [x] AC-05: «پاک کردن همه» reloads the directory with the default query.
- [x] AC-06: The usage filters still send the same request fields as before (existing test, panel opened first).
- [ ] AC-07: Owner checks the admin panel on a laptop and a large desktop screen.

## Assumptions

- Unanswered choices in the Gate A reply were taken the conservative way: Gregorian date-time fields stay (OQ-317),
  the welcome card stays (backlog).
