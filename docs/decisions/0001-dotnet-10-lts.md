# 0001: Target .NET 10 LTS

- Date: 2026-12-24
- Status: Accepted

## Context
Reelhouse is a long-lived home server. The project brief asks for the latest supported patch of a long-term-support runtime.

## Options
1. .NET 10 LTS. Supported to 14 November 2028 (Microsoft support page, checked 2026-12-24).
2. .NET 11 STS. The same end-of-support date is listed on Microsoft's page, so the support window does not separate the two. Newer features are the only benefit.

## Decision
Use .NET 10 LTS, pinned to the latest servicing patch at implementation time (10.0.16 when checked). Record the SDK in `global.json`.

## Consequences
- Stable, long-lived target.
- Revisit only if a required feature needs .NET 11, with explicit user approval and a new ADR.
