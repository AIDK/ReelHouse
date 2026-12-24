# 0003: Local accounts, LAN HTTP with strict cookies

- Date: 2026-12-24
- Status: Accepted (HTTPS deferred to a later option)

## Context
The server is for a home network only. Logins and session cookies still cross the LAN, so an HTTP-only deployment has a risk on shared networks.

## Options
1. Plain HTTP on the LAN, with strict cookies and short session expiry. No certificate management or browser warnings.
2. HTTPS with a self-signed or local certificate from the start. Protects logins, but each browser needs the certificate trusted.
3. HTTP by default, with HTTPS as a documented option. Chosen.

## Decision
- Authentication: ASP.NET Core Identity with local accounts and a one-time admin setup (Milestone 2).
- Password hashing: the framework's current hasher (Identity default).
- Transport: plain HTTP, bound to the configured LAN address. Cookies are `HttpOnly`, `SameSite=Strict`, with a sliding short expiry. The `Secure` flag cannot be used over HTTP, so it is off until HTTPS is enabled.
- HTTPS is a later, documented option. It is not in Milestones 1 to 6.
- No port forwarding, UPnP, tunnels or public binding.

## Consequences
- Anyone on the home network who can capture traffic could read login traffic. Document this in the setup guide.
- Enabling HTTPS later needs `Secure` cookies and a certificate guide. Track it under Milestone 8.
