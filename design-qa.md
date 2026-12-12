# Design QA — contextual filters

## Comparison target

- Source visual truth:
  - `C:\Temp\codex-clipboard-0952e02b-dd57-476e-af2a-45fbadeabdc7.png` — News compact group picker, 1253 × 581 px.
  - `C:\Temp\codex-clipboard-2c4d5053-0e5a-4849-8e58-96982bdc21d8.png` — Schedule calendar/sidebar, 1279 × 555 px.
  - `C:\Temp\codex-clipboard-a80a5d43-ce7c-487d-becd-d30eae00e15d.png` — Schedule filter dialog, 672 × 524 px.
  - `C:\Temp\codex-clipboard-6a03e5b7-8dcc-4415-952b-70b5b595839f.png` — Release alphabetical artist selector, 1240 × 574 px.
- Rendered implementation:
  - `artifacts/design-qa/news-desktop.png`
  - `artifacts/design-qa/schedule-desktop.png`
  - `artifacts/design-qa/schedule-filter-dialog.png`
  - `artifacts/design-qa/events-desktop.png`
  - `artifacts/design-qa/release-desktop.png`
  - `artifacts/design-qa/release-artist-names.png`
  - `artifacts/design-qa/schedule-mobile.png`
  - `artifacts/design-qa/schedule-filter-mobile.png`
  - `artifacts/design-qa/release-mobile.png`
- Combined comparison evidence: `artifacts/design-qa/comparison-overview.png`.
- Desktop viewport: 1280 × 720 CSS px, device scale factor 1; implementation captures are 1280 × 720 px.
- Mobile viewport: 390 × 844 CSS px, device scale factor 1; implementation captures are 390 × 844 px.
- Density normalization: source and implementation were fitted into equal 640 × 380 comparison cells without cropping. The requested target was the page-specific filter pattern, while the existing H!P Network navigation, aurora background, typography, and content cards remain intentional product context.

## States compared

- News: all groups selected, archive loaded, year selector visible.
- Schedule: July 2026 month view and advanced filter dialog in group mode.
- Events: July 2026, event-only category set.
- Release: 2026 archive, group mode and alphabetical artist-name mode.
- Responsive: Schedule, Schedule dialog, and Release at 390 px width.

## Full-view comparison evidence

`artifacts/design-qa/comparison-overview.png` places each supplied source beside the corresponding H!P Network implementation. The information architecture now matches the references: News exposes one compact editorial picker; Schedule is calendar-led and delegates artist detail to a dialog; Release uses persistent tabs with a kana/Latin index.

## Focused region comparison evidence

- `schedule-filter-dialog.png` verifies the modal hierarchy, fixed header/footer, tabs, group options, category sections, and scrolling region.
- `release-artist-names.png` verifies the tabs, search, kana row, large selectable name collection, and bounded scrolling.
- `schedule-filter-mobile.png` verifies that the modal remains fully accessible at 390 px without horizontal overflow.

## Findings

- Fonts and typography: passed. Existing Orbitron/Poppins hierarchy is preserved; dense option text remains legible and Japanese content uses the browser's appropriate fallback. Labels, tabs, and list hierarchy follow the reference density without copying the official site's branding.
- Spacing and layout rhythm: passed. News is compact, Schedule establishes a clear calendar/sidebar-to-list relationship, and Release separates artist discovery from genre/year/order controls. Desktop and mobile captures show no horizontal document overflow.
- Colors and visual tokens: passed. The reference structure is expressed through the existing glass/indigo H!P Network tokens. Selected states have clear contrast and group result tags retain their assigned colors.
- Image quality and asset fidelity: passed. No new raster assets were required for these filter-only references. Existing release covers remain sharp and use their original source URLs; interface icons use the installed icon library.
- Copy and content: passed. Control labels are concise and page-specific; dynamic Japanese group/member/artist names come from the backend metadata endpoint.
- Accessibility and interaction: passed. Controls expose buttons, pressed states, labels, native selects and checkboxes; the filter dialog is modal, closes from the header/footer, closes with Escape, and prevents background scrolling.

## Interaction verification

- News group selection updated the URL to `?group=29` and the pressed state changed.
- Schedule calendar day selection updated the URL with `day=2026-07-22` and switched to the selected-day result set.
- Schedule dialog switched from groups to members; selecting 北原もも updated the URL with `artistMode=secondary&members=608`.
- Events exposed only ALL, CONCERT, EVENT, STAGE, and STREAM; media categories were absent.
- Release switched to ARTIST NAME; selecting アンジュルム updated the URL with `artistMode=secondary&names=29`.
- Browser console: no errors during the tested flows.

## Comparison history

1. Initial Schedule dialog capture (`artifacts/design-qa/schedule-filter-dialog-before-portal.png`) showed its header underneath the fixed navigation because the dialog was inside the main stacking context. Severity: P1.
2. The dialog was moved to a document-level portal. The revised capture (`artifacts/design-qa/schedule-filter-dialog.png`) shows the complete header, close action, content, and fixed footer above the application. No P0/P1/P2 issue remains.

## Follow-up polish

- P3: the persistent site navigation is intentionally denser than the official source on narrow screens and remains horizontally scrollable. It does not block any filter or content action.

## Final result

final result: passed
