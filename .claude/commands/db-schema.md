---
description: Generate the Reelhouse database schema (technical reference and interactive diagram) with sample rows
argument-hint: "[path to reelhouse.db]"
allowed-tools: Bash(dotnet run --project tools/Reelhouse.SchemaDocs:*)
---

Generate the database schema documents from the repository root.

1. If a database path was given (`$ARGUMENTS`), run
   `dotnet run --project tools/Reelhouse.SchemaDocs -- --db "$ARGUMENTS"`.
   Otherwise run `dotnet run --project tools/Reelhouse.SchemaDocs`, which reads
   `reelhouse.db` from the Reelhouse data folder (`%LOCALAPPDATA%\Reelhouse`, or `Reelhouse__DataFolder`).
2. If the tool says there is no database, tell the user the path it tried and ask where the database is.
3. Report the table count and the two files written, `docs/schema/schema.md` and `docs/schema/schema.html`.
   Tell the user to open the HTML file in a browser.

The output holds real data from the library, so `docs/schema/` is git-ignored. Never commit it.
