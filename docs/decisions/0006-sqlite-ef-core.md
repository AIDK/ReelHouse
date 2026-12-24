# 0006: SQLite with EF Core

- Date: 2026-12-24
- Status: Accepted

## Context
The database must survive interrupted scans and playback, run on one Windows PC, and stay easy to back up.

## Decision
- SQLite with EF Core (MIT) and Microsoft.Data.Sqlite (MIT). SQLite is public domain.
- WAL mode, a single write path for scans, and throttled playback progress writes.
- Migrations from Milestone 1. Targeted SQL only where profiling justifies it.
- Database and config live outside media roots, in a configured application data folder.

## Consequences
- Simple backup (copy the file while the app is stopped, or use SQLite's backup API later).
- Concurrency must be designed and tested in Milestone 3.
