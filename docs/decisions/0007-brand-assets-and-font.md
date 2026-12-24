# 0007: Brand assets and bundled font

- Date: 2026-12-24
- Status: Accepted

## Context
The logo SVGs use live text set in Manrope with fallbacks. Without Manrope, the wordmark changes appearance. Manrope is licensed under the SIL Open Font License 1.1, which allows bundling.

## Decision
- Keep the supplied SVGs unchanged as source assets.
- Bundle Manrope locally (OFL 1.1 notice kept in `THIRD_PARTY_NOTICES.md`) so the wordmark renders as designed. Do not load fonts from a CDN.
- Derived raster icons (favicon, `.ico`) come from the supplied SVG sources, not redrawn.

## Consequences
- The font files are added in Milestone 1, with the notice.
- Update the palette doc to include the app-icon gradient stops (#172A40, #081321), which appear in the SVG but not in the palette table.
