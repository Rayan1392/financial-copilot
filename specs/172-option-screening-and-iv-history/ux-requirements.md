# Feature 172 — Senior Frontend Engineering & UI/UX Requirements

Source: the owner, 2026-11-29, given together with the Gate A approval. Recorded verbatim. `user-story.md` and
`tasks.md` trace their frontend criteria to the section numbers below.

Act as a **Senior Frontend Engineer, Senior UI/UX Designer, and Financial Product Design Specialist** with extensive experience designing professional investment platforms, trading terminals, financial dashboards, and mobile-first applications.

When implementing the frontend of Feature 172 (`172-option-screening-and-iv-history`), treat usability, visual quality, information hierarchy, and responsiveness as first-class acceptance criteria, not secondary implementation concerns.

## 1. Design Principles

- Deliver a modern, minimal, elegant, and professional financial interface.
- Prioritize readability, usability, information hierarchy, and visual consistency.
- Design for both professional options traders and retail investors.
- Avoid unnecessary visual clutter, excessive borders, decorative elements, and wasted space.
- Make complex financial information easy to understand without sacrificing analytical depth.
- Maintain consistency with Sapio's existing design system, typography, components, and visual identity.
- Inspect the existing frontend architecture and reusable components before introducing new ones.

## 2. Desktop Experience

- Design a professional, compact, and highly readable screening table.
- Ensure numerical columns are consistently aligned and formatted.
- Keep the active sorting column and sorting direction visually clear.
- Display applied filters as compact, readable elements above the results.
- Provide appropriate visual indicators for theoretical versus market price differences, IV, Greeks, and liquidity metrics.
- Use subtle visual emphasis to highlight meaningful numerical differences without implying buy or sell recommendations.
- Provide contextual tooltips for specialized financial terms.
- Optimize the layout for laptop, desktop, and wide-screen resolutions.
- Avoid unnecessary horizontal scrolling wherever possible.

## 3. Mobile Experience

Mobile must be treated as an independent design experience, not a scaled-down desktop interface.

- Follow a mobile-first approach.
- Support viewport widths of 320px, 375px, 390px, 414px, and 430px.
- Use dedicated responsive contract cards instead of squeezing desktop tables into narrow screens.
- Prioritize the most important information within each card:
  - Contract symbol and type
  - Underlying asset
  - Market price
  - Theoretical price
  - Theoretical versus market price difference
  - Implied volatility
  - Delta
  - Bid/ask spread
  - Days to expiry
- Organize secondary metrics using a compact expandable section where appropriate.
- Maintain a consistent layout across cards to make contract comparison easy.
- Make sorting and filter information easily accessible.
- Ensure comfortable touch targets of at least 44px.
- Eliminate horizontal scrolling at 320px.
- Integrate naturally into Sapio's existing mobile PWA workspace.

## 4. IV History and Volatility Visualization

Design intuitive visual components for IV Rank and IV Percentile.

- Consider compact gauges, range bars, or percentile indicators where they genuinely improve comprehension.
- Clearly distinguish IV Rank from IV Percentile.
- Display the historical window, available observation count, and data basis.
- Clearly communicate when historical data includes backfilled closing-price observations.
- Handle insufficient historical data gracefully without displaying misleading zero values.
- Ensure visualizations remain readable on small mobile screens.
- Avoid implying that high or low IV automatically represents a trading opportunity.

## 5. Persian and RTL Experience

- Ensure complete RTL compatibility.
- Use the existing Persian typography and localization conventions.
- Handle mixed Persian text, Latin contract symbols, financial abbreviations, numbers, and percentages correctly.
- Follow existing Sapio conventions for Jalali dates, currency units, and numerical formatting.
- Use consistent Persian terminology for financial metrics.
- Prevent text overlap, incorrect bidirectional rendering, and numerical alignment issues.

## 6. Light and Dark Themes

Both themes must receive equal design attention.

- Use existing semantic design tokens.
- Ensure text, icons, charts, tables, and cards remain readable in both themes.
- Maintain WCAG AA contrast requirements of at least 4.5:1 for normal text.
- Never rely exclusively on color to communicate financial meaning.
- Avoid hardcoded colors that conflict with the active theme.

## 7. User Experience States

Explicitly design and implement all relevant states:

- Loading and skeleton states
- Empty screening results
- Insufficient IV history
- Missing or unavailable metrics
- Stale market data
- Backfilled historical data
- API errors
- Partial data availability
- Expanded and collapsed contract details
- Show more results

Each state must be visually polished, informative, and easy to understand.

## 8. Financial Accuracy and Neutrality

- Never present missing data as zero.
- Clearly distinguish market prices from theoretical prices.
- Clearly distinguish snapshot-derived analytics from current market-book data where relevant.
- Do not introduce misleading rankings, trading signals, or investment recommendations.
- Do not use terms such as "Best Buy", "Top Pick", or "Strong Buy".
- Preserve all approved business rules, feature flags, and billing requirements.
- Do not duplicate financial calculation logic in the frontend.

## 9. Frontend Quality Assurance

Do not consider the feature complete simply because the components render or automated tests pass.

Perform actual browser-based visual inspection at the following viewport widths:

- 320px
- 375px
- 390px
- 414px
- 430px
- 768px
- 1024px
- 1280px
- 1440px
- 1920px

Verify both light and dark themes, including realistic Persian financial datasets, long contract symbols, large numerical values, missing metrics, and the maximum supported result count.

Capture screenshots of representative desktop and mobile layouts. Review them critically from the perspective of a professional financial product designer and resolve identified visual and usability issues before final delivery.

## 10. Implementation Constraints

- Follow the approved Feature 172 scope and existing project architecture.
- Reuse existing components and design patterns wherever appropriate.
- Do not introduce unnecessary dependencies.
- Do not regress existing desktop or mobile functionality.
- Do not silently expand the approved feature scope.
- If a UX improvement requires a change to the approved backend contract or business rules, document it separately for owner approval.

## 11. Final Delivery Report

Include:

- Frontend architecture and component decisions
- Desktop UX implementation
- Mobile UX implementation
- RTL and theme compatibility
- Responsive screenshots
- Automated and browser-based test results
- Accessibility verification
- Remaining limitations or unresolved UX concerns

**The final result should feel like a mature, premium financial analytics product comparable in usability and visual quality to modern professional investment platforms, rather than a generic AI-generated dashboard.**

Take ownership of the visual quality. If the first implementation is functional but visually mediocre, refine it before marking the feature complete.
