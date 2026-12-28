# Design direction: Reelhouse 2049

Status: prototype (home page and shared chrome). Not yet applied to every page.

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

## Decisions awaiting approval
1. Generated fallback artwork when a title has no backdrop (recommended: yes).
2. Four derived colours beyond the brief's six.
3. Bundle fonts locally (recommended).
4. Retire the Retro Cinema fonts and styles once the new theme covers all pages.
5. Nav shows only what exists today.
6. Server status for everyone or admins only.
7. Hero auto-rotation (8s, pause on hover) or manual only.
8. Player timeline thumbnails deferred; the server does not generate them.
