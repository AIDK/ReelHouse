# Reelhouse — Open Decisions

These are intentionally left configurable rather than guessed.

1. **Client device priority:** first release is browser-first. Confirm whether Smart TV / Android TV support is a near-term requirement.
2. **Network access:** home LAN only initially. Remote access is explicitly out of scope until separately designed and approved.
3. **Media organisation:** determine whether the existing folders follow a standard movie/TV directory convention or need flexible matching.
4. **Metadata:** TMDB optional; user must provide their own API credentials. Confirm eligibility and terms before enabling.
5. **Transcoding formats:** decide only after measuring actual media codecs and testing target browsers.
6. **Authentication:** local accounts are the baseline; decide whether single-user mode is needed during Milestone 2.
7. **Windows deployment:** decide between a normal startup app and Windows Service after first functional release; do not require admin privileges unnecessarily.
