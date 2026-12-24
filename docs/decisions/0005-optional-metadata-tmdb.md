# 0005: Optional metadata providers and TMDB terms

- Date: 2026-12-24
- Status: Accepted

## Context
Metadata and artwork enrich the library, but Reelhouse must work fully without them. TMDB is the candidate provider. TMDB's API is free for non-commercial use with attribution. "Commercial" means the primary purpose is revenue.

## Decision
- An internal `IMetadataProvider` boundary keeps provider models out of domain entities and UI (Milestone 4).
- No provider is required for playback or browsing.
- TMDB is optional. Each user supplies their own API key. No shared key is embedded.
- Attribution: the approved TMDB logo (not in the brand kit; obtain from TMDB before Milestone 4) and the notice "This product uses the TMDB API but is not endorsed or certified by TMDB", shown in About or Credits.
- Re-read TMDB's full API Terms of Use (only the FAQ was checked) before Milestone 4 and before any distribution.

## Consequences
- Personal, non-commercial use fits the free tier. Distribution, or any revenue, needs a TMDB commercial licence first.
