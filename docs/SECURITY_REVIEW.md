# Security review (home setup hardening)

Scope: the running server as of the hardening milestone. Reelhouse is a LAN-first, plain-HTTP, single-household server (ADR 0003). The aim is that a device on the home network, or a malicious web page opened on one, cannot do more than a signed-in household member could.

## What was checked, and the result

| Area | Result |
|---|---|
| Authentication on every endpoint | Default-deny: a fallback policy requires a signed-in user unless an endpoint is marked anonymous. A test now fixes the full list of anonymous endpoints (`/login`, `/setup`, `/health`, password reset pages, error/not-found pages, sign-out), so adding one by accident fails the build. Admin pages and `/admin/artwork/candidate` need the administrator role. |
| Streaming, subtitles, artwork endpoints | All require sign-in. They take an id and look the path up on the server; no browser-supplied path is ever opened. Responses never include file paths. |
| Passwords and sessions | Identity password rule (4 characters minimum by the household's choice, so passwords are guessable; five wrong tries lock the account for five minutes), lockout after five failures, cookies `HttpOnly` and `SameSite=Strict`, eight hour sliding session. `Secure` is off by design (plain HTTP on the LAN). |
| Cross-site request protection | Forms use antiforgery tokens. Sign-out is a GET but the cookie is `SameSite=Strict`, so another site cannot trigger it. |
| Browser hardening | **New:** a Content-Security-Policy (scripts, styles, images, media, fonts and connections only from Reelhouse itself; no framing; no plugins), `Permissions-Policy`, `Cross-Origin-Opener-Policy` (sent only over HTTPS, because browsers ignore it on plain HTTP). Existing `nosniff` and `X-Frame-Options: DENY` kept. `Referrer-Policy` is `same-origin` (nothing is sent to other sites; the browser still sends its own origin to this site, which the form check needs on iPhones). `Reelhouse:SendContentSecurityPolicy=false` turns the policy off if a browser breaks. |
| Request size | **New:** request bodies are limited to 1 MB (the forms are tiny). |
| Host header | `AllowedHosts` limits which names the server answers to (this PC only by default). With home network access on, a check answers only `localhost`, private IP addresses, `.local` names and single-word machine names, which blocks DNS rebinding through public names. |
| Client address | With home network access on, requests from any non-private address get 403, so a port forwarded by mistake does not expose Reelhouse. Windows Firewall is opened for the Private profile only (`Enable-ReelhouseLanAccess.ps1`). |
| External processes | FFmpeg and FFprobe are started with argument lists, never a shell string; paths come from the database. |
| Files on disk | Media files are only read. The only deletion is the administrator's Remove, which refuses paths outside the library folder and anything reached through a link, and deletes folders only when empty. |
| Secrets | The TMDB key is protected with Windows DPAPI for the current account and never sent to the browser or logged. Logs hold no passwords. |
| Network exposure | Listens on `127.0.0.1` by default; no tunnel, UPnP or port forwarding code exists. |
| Dependencies | `dotnet list package --vulnerable --include-transitive` is run as part of this milestone's checks; licences are in `THIRD_PARTY_NOTICES.md`. No new packages were added. |
| Backups | Backup zips hold the database and pictures. The database contains password hashes, so keep backups as private as the PC. Restore validates the archive (allowed names only, no path tricks, database integrity) before replacing anything. |

## Accepted risks
- Plain HTTP on the LAN: anyone on the same network can see traffic and could capture a login. Mitigation is the network itself (trusted Wi-Fi, no guest devices). A trusted-HTTPS option is a possible later item.
- No per-IP rate limit on sign-in beyond the per-account lockout.
- `style-src 'unsafe-inline'` is allowed because Blazor and the layout use style attributes; scripts cannot be inline.
- The administrator can delete media from disk through the web UI (a deliberate feature, behind a confirmation).

## Not covered
Penetration testing, browsers other than Chrome, and Windows hardening of the host itself.
