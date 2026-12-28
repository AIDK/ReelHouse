# Design direction: Reelhouse 2049

Status: approved 2026-12-28 and being applied across the app.

## Identity
Routes explored:
1. **Neon street** (rejected): rain, signage, glow everywhere. The obvious Blade Runner reading, and it fights the artwork.
2. **Wallace** (chosen): an austere private cinema. Near-black, hairlines, square corners, amber as the one voice, with a slow caustic light moving behind the hero.
3. **Archive** (borrowed in part): a monospace "system voice" for metadata, timestamps and status.

## Design system
- Colour: Void #090B0F, Graphite #151A21, Steel #252E38, Amber #F28C45 (primary), Cyan #36C7C9 (rare), Silver #C7CDD4 (text).
- Type: Space Grotesk (headings), Inter (UI), JetBrains Mono (technical data). Bundled locally, offline-first.
- Shape: 2px radius, 1px hairlines, no glassmorphism, almost no glow.
- Signature details: caustic light on the hero, and artwork that "resolves" from blur to sharp once on load.
- Tokens are remapped onto the existing `--rh-*` names in `wwwroot/css/theme-2049.css`, so the old stylesheet keeps working.

## Layouts
- Home: full-bleed hero (Play/Resume), Continue Watching, Recently added as one large feature plus a grid, TV shows as a wide strip, status line.
- Details: big backdrop, metadata in mono, Play/Resume, technical info, related titles.
- TV: show hero, season tabs, episode rows with progress.
- Player: edge-to-edge, controls auto-hide, mono timecodes.

## Decisions (approved 2026-12-28)
1. Generated fallback artwork for titles with no backdrop: yes. A deterministic SVG skyline (no lettering, never a fake poster), drawn once and cached in the artwork folder. Served by `/artwork/match/{id}/backdrop?fallback=true`.
2. All four derived colours are part of the design system.
3. Space Grotesk, Inter and JetBrains Mono are bundled locally.
4. Retro Cinema is retired, including Fraunces, Barlow Condensed and Shrikhand.
5. Navigation shows only what exists today. My List comes later.
6. Server status is shown to administrators only.
7. Hero rotates every 8 seconds, with previous/next, pagination bars and a pause button. It pauses on hover, keyboard focus and a hidden tab, and does not rotate under reduced motion.
8. Player timeline previews are deferred until the player and playback are right.
