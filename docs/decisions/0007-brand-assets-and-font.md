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

## Update 2026-12-25: 70s theme

The UI moved to a 70s theme (approved from mockups). Manrope is replaced by Shrikhand (logo, headings, big buttons) and Nunito (body text), both SIL OFL 1.1 and bundled in `wwwroot/fonts/` with their licence texts. The logo is inlined in `Brand.razor` with the theme colours; the source files in `branding/Logo` are unchanged.

## Update 2026-12-26: Retro Cinema refresh

Headings now use Fraunces, interface text Inter and labels Barlow Condensed (all SIL OFL 1.1, bundled in `wwwroot/fonts/` with licence texts). Shrikhand stays, but only inside the logo, which is unchanged. Nunito is no longer bundled.

## Update 2026-12-28: Reelhouse 2049

The Retro Cinema theme is retired. Space Grotesk (headings), Inter (interface text) and JetBrains Mono (technical data and labels) replace Fraunces, Barlow Condensed and Shrikhand; all are SIL OFL 1.1 and bundled in `wwwroot/fonts/` so Reelhouse works offline. The Fraunces, Barlow Condensed and Shrikhand files and the retro mockup are removed. The wordmark is plain text in Space Grotesk (`Brand.razor`).
