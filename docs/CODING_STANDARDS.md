# Reelhouse — Coding Standards and Claude Code Rules

## Working method
1. Read all project docs before changing code.
2. At the start of each task, state the milestone, goal, files likely to change and acceptance criteria.
3. Implement only the approved task. Do not opportunistically build future milestones.
4. Before significant architectural changes, explain the options and request approval.
5. After changes, run relevant tests, report exact commands/results and update documentation.
6. Keep commits/task-sized changes conceptually small; do not overwrite user work.
7. Never claim tests passed unless they were actually run.

## Code quality
- Follow current .NET conventions and nullable reference types.
- Prefer dependency injection and explicit interfaces at meaningful boundaries.
- Keep controllers/endpoints thin; use application services for use cases.
- Keep domain logic out of UI components and persistence classes.
- Use async APIs for I/O and propagate CancellationToken.
- Avoid `.Result`, `.Wait()` and blocking I/O.
- Avoid premature abstractions and speculative generic frameworks.
- Use clear naming and small cohesive classes.
- Validate external input at boundaries.
- Handle errors explicitly; do not swallow exceptions.
- Use structured logging; never log passwords, tokens or sensitive configuration.
- Use UTC timestamps in storage and convert for display.
- Add indexes based on actual queries and verify query plans for important library queries.

## Security
- Never use shell command concatenation with user-controlled values.
- Use ProcessStartInfo.ArgumentList for FFmpeg/FFprobe arguments.
- Restrict all filesystem operations to configured roots.
- Prevent path traversal and symlink/reparse-point escapes where applicable.
- Never expose arbitrary file paths through API responses.
- Never commit API keys, passwords, connection secrets or personal media paths.
- Authorise all protected endpoints, including artwork and stream URLs.
- Do not add remote access, port forwarding, UPnP or tunnelling without explicit approval.

## Performance
- Never read an entire video file into memory.
- Avoid unbounded `Task.WhenAll` for large library scans.
- Bound scan, metadata and transcode concurrency.
- Use pagination and cancellation.
- Avoid N+1 queries and repeated metadata requests.
- Cache only with explicit invalidation and provider-compliant retention.
- Add measurements before optimisation; include baseline numbers where practical.

## Testing
- Unit-test domain rules and application use cases.
- Integration-test SQLite migrations, filesystem boundaries and stream range handling.
- Test failure, cancellation and restart scenarios.
- Use temporary test directories and synthetic/sample media; never modify the user's actual media during tests.
- Include security tests for unauthorised stream access and path traversal.

## Documentation
- Update README setup instructions when configuration changes.
- Update architecture docs and ADRs when decisions change.
- Maintain dependency and licence inventory.
- Document configuration keys and safe defaults.
