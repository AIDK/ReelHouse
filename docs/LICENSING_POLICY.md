# Reelhouse — Free and Open-Source Policy

## Non-negotiable product requirements
- No mandatory paid APIs, subscriptions, cloud services or hosted infrastructure.
- No paid metadata extraction or artwork services.
- No mandatory cloud storage.
- Core library browsing and playback must work offline after setup.
- External providers must be optional and replaceable.
- The user must be able to manually match media and use local metadata/artwork.

## Important distinction
"Free to access" does not mean "open-source", "public domain", or unrestricted. Every library, API, metadata source, image source, binary and package must be evaluated on its own terms.

## Metadata
TMDB's developer API is free for non-commercial use subject to its terms and attribution requirements. It is not an open-source database, and its artwork/data should not be described as public domain. The application must show TMDB attribution and the required non-endorsement notice if used. Re-check current terms before implementation and before any distribution or commercial use.

Official FAQ: https://developer.themoviedb.org/docs/faq

Never use a shared API key embedded in source. The user configures their own credentials locally.

## FFmpeg
FFmpeg is free software, but licensing depends on the exact build configuration. Default FFmpeg is generally LGPL; optional GPL components can change the licence obligations. Avoid `--enable-nonfree` builds and do not redistribute an unknown third-party binary without auditing its build configuration, components and notices.

Official legal page: https://ffmpeg.org/legal.html

## Dependency review
Before adding a dependency, record:
- Name and version.
- Licence identifier and source URL.
- Whether it is runtime, build-time or development-only.
- Whether it is redistributed with Reelhouse.
- Any attribution, notice, source-offer or patent considerations.
- Why it is needed and whether a framework-native alternative exists.

Maintain `THIRD_PARTY_NOTICES.md` and a dependency inventory. Flag any unclear licence for user approval; do not guess.

## Media and copyright
Reelhouse is a personal media library and player. Do not implement DRM circumvention, access-control bypasses, or features intended to obtain unauthorised media. Users are responsible for ensuring they have rights to the media they add.
