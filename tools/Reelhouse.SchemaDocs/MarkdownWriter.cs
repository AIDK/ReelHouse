using System.Globalization;
using System.Text;

namespace Reelhouse.SchemaDocs;

/// <summary>Writes the technical reference.</summary>
public static class MarkdownWriter
{
    public static string Write(DatabaseSchema schema)
    {
        var md = new StringBuilder();
        md.AppendLine("# Reelhouse database schema").AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"Generated {schema.GeneratedUtc:yyyy-MM-dd HH:mm} UTC from `{schema.Source}`. SQLite.");
        md.AppendLine("Passwords, security stamps, tokens and API keys are hidden in the sample rows.").AppendLine();

        md.AppendLine("## Summary").AppendLine();
        Table(md, ["Table", "Columns", "Rows", "Foreign keys", "Indexes", "Triggers"], schema.Tables.Select(t => new string?[]
        {
            t.Name,
            Number(t.Columns.Count),
            Number(t.RowCount),
            Number(t.ForeignKeys.Count),
            Number(t.Indexes.Count),
            Number(schema.Triggers.Count(x => x.Table == t.Name)),
        }));

        md.AppendLine("## Relationships").AppendLine();
        if (schema.Relationships.Count == 0)
        {
            md.AppendLine("None.").AppendLine();
        }
        else
        {
            md.AppendLine("\"Application only\" means the code keeps the link and the database does not enforce it.").AppendLine();
            Table(md, ["From", "To", "Enforced by"], schema.Relationships.Select(r => new string?[]
            {
                $"{r.FromTable}.{r.FromColumn}",
                $"{r.ToTable}.{r.ToColumn}",
                r.Enforced ? "Foreign key" : "Application only",
            }));
        }

        foreach (var table in schema.Tables)
        {
            WriteTable(md, schema, table);
        }

        md.AppendLine("## Views").AppendLine();
        if (schema.Views.Count == 0)
        {
            md.AppendLine("None.").AppendLine();
        }

        foreach (var view in schema.Views)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"### {view.Name}").AppendLine();
            Sql(md, view.Sql);
        }

        return md.ToString();
    }

    private static void WriteTable(StringBuilder md, DatabaseSchema schema, TableSchema table)
    {
        md.AppendLine(CultureInfo.InvariantCulture, $"## {table.Name}").AppendLine();

        md.AppendLine("### Columns").AppendLine();
        Table(md, ["Column", "Type", "Nullable", "Default", "Constraints"], table.Columns.Select(c => new string?[]
        {
            c.Name,
            c.Type,
            c.Nullable ? "yes" : "no",
            c.Default ?? "—",
            Constraints(table, c),
        }));

        md.AppendLine("### Foreign keys").AppendLine();
        if (table.ForeignKeys.Count == 0)
        {
            md.AppendLine("None.").AppendLine();
        }
        else
        {
            Table(md, ["Columns", "References", "On delete", "On update"], table.ForeignKeys.Select(k => new string?[]
            {
                string.Join(", ", k.Columns),
                $"{k.ReferencedTable} ({string.Join(", ", k.ReferencedColumns)})",
                k.OnDelete,
                k.OnUpdate,
            }));
        }

        md.AppendLine("### Keys and indexes").AppendLine();
        if (table.Indexes.Count == 0)
        {
            md.AppendLine("None.").AppendLine();
        }
        else
        {
            Table(md, ["Name", "Kind", "Unique", "Columns"], table.Indexes.Select(i => new string?[]
            {
                i.Name,
                i.Origin,
                i.Unique ? "yes" : "no",
                string.Join(", ", i.Columns),
            }));
        }

        md.AppendLine("### Triggers").AppendLine();
        var triggers = schema.Triggers.Where(t => t.Table == table.Name).ToList();
        if (triggers.Count == 0)
        {
            md.AppendLine("None.").AppendLine();
        }

        foreach (var trigger in triggers)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"**{trigger.Name}**").AppendLine();
            Sql(md, trigger.Sql);
        }

        md.AppendLine("### Definition").AppendLine();
        Sql(md, string.Join(";\n", new[] { table.Sql }.Concat(table.Indexes.Select(i => i.Sql).OfType<string>())) + ";");

        md.AppendLine("### Sample rows").AppendLine();
        if (table.Samples.Count == 0)
        {
            md.AppendLine("The table is empty.").AppendLine();
        }
        else
        {
            Table(md, table.Columns.Select(c => c.Name).ToArray(), table.Samples.Select(row => row.Select(v => v ?? "NULL").ToArray()));
        }
    }

    private static string Constraints(TableSchema table, ColumnSchema column)
    {
        var parts = new List<string>();
        if (column.PrimaryKeyOrder > 0)
        {
            parts.Add(table.Columns.Count(c => c.PrimaryKeyOrder > 0) > 1 ? $"PK (part {Number(column.PrimaryKeyOrder)})" : "PK");
        }

        foreach (var key in table.ForeignKeys.Where(k => k.Columns.Contains(column.Name)))
        {
            parts.Add($"FK → {key.ReferencedTable}");
        }

        if (column.Unique && column.PrimaryKeyOrder == 0)
        {
            parts.Add("UNIQUE");
        }

        if (!column.Nullable)
        {
            parts.Add("NOT NULL");
        }

        return parts.Count == 0 ? "—" : string.Join(", ", parts);
    }

    private static void Table(StringBuilder md, string[] headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        md.Append("| ").AppendJoin(" | ", headers.Select(Cell)).AppendLine(" |");
        md.Append('|').Append(string.Concat(Enumerable.Repeat(" --- |", headers.Length))).AppendLine();
        foreach (var row in rows)
        {
            md.Append("| ").AppendJoin(" | ", row.Select(Cell)).AppendLine(" |");
        }

        md.AppendLine();
    }

    // Sample data must not break out of its cell or be read as HTML.
    private static string Cell(string? value) => (value ?? string.Empty)
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace("\r", " ", StringComparison.Ordinal)
        .Replace("\n", " ", StringComparison.Ordinal);

    private static void Sql(StringBuilder md, string sql) =>
        md.AppendLine("```sql").AppendLine(sql).AppendLine("```").AppendLine();

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
