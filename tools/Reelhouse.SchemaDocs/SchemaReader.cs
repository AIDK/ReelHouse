using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Reelhouse.SchemaDocs;

/// <summary>Reads the structure and a few rows of every table. Opens the database read-only.</summary>
public static class SchemaReader
{
    private const int MaxValueLength = 120;

    // Links the application keeps itself, with no foreign key in the database.
    private static readonly Relationship[] ImpliedRelationships =
    [
        new("MediaFiles", "LibraryId", "MediaLibraries", "Id", false),
        new("ScanJobs", "LibraryId", "MediaLibraries", "Id", false),
        new("ShowMatches", "LibraryId", "MediaLibraries", "Id", false),
        new("MetadataMatches", "MediaFileId", "MediaFiles", "Id", false),
        new("MetadataOverrides", "MediaFileId", "MediaFiles", "Id", false),
        new("WatchProgress", "MediaFileId", "MediaFiles", "Id", false),
        new("ArtworkRecords", "MetadataMatchId", "MetadataMatches", "Id", false),
        new("ArtworkRecords", "MetadataMatchId", "ShowMatches", "Id", false),
    ];

    public static DatabaseSchema Read(string databasePath, int sampleRows, DateTime generatedUtc)
    {
        if (!File.Exists(databasePath))
        {
            throw new FileNotFoundException($"No database at {databasePath}.", databasePath);
        }

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        // One transaction, so a running server cannot change the data half way through.
        using var transaction = connection.BeginTransaction(deferred: true);

        var objects = Query(
            connection,
            "SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite!_%' ESCAPE '!' ORDER BY name",
            r => (Type: r.GetString(0), Name: r.GetString(1), Table: r.GetString(2), Sql: r.IsDBNull(3) ? string.Empty : r.GetString(3)));

        var tables = objects
            .Where(o => o.Type == "table")
            .Select(o => ReadTable(connection, o.Name, o.Sql, sampleRows))
            .ToList();

        var views = objects.Where(o => o.Type == "view").Select(o => new ViewSchema(o.Name, o.Sql)).ToList();
        var triggers = objects.Where(o => o.Type == "trigger").Select(o => new TriggerSchema(o.Name, o.Table, o.Sql)).ToList();

        return new DatabaseSchema(databasePath, generatedUtc, tables, views, triggers, Relationships(tables));
    }

    private static TableSchema ReadTable(SqliteConnection connection, string table, string sql, int sampleRows)
    {
        var indexes = Query(
            connection,
            "SELECT i.name, i.\"unique\", i.origin, m.sql FROM pragma_index_list($name) i "
                + "LEFT JOIN sqlite_master m ON m.type = 'index' AND m.name = i.name ORDER BY i.name",
            r => (Name: r.GetString(0), Unique: r.GetInt64(1) != 0, Origin: r.GetString(2), Sql: r.IsDBNull(3) ? null : r.GetString(3)),
            table)
            .Select(i => new IndexSchema(
                i.Name,
                i.Unique,
                i.Origin switch { "pk" => "primary key", "u" => "unique constraint", _ => "index" },
                Query(
                    connection,
                    "SELECT name FROM pragma_index_info($name) ORDER BY seqno",
                    r => r.IsDBNull(0) ? "(expression)" : r.GetString(0),
                    i.Name),
                i.Sql))
            .ToList();

        var singleUnique = indexes
            .Where(i => i.Unique && i.Columns.Count == 1 && i.Sql?.Contains(" WHERE ", StringComparison.OrdinalIgnoreCase) != true)
            .Select(i => i.Columns[0])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var columns = Query(
            connection,
            "SELECT name, type, \"notnull\", dflt_value, pk FROM pragma_table_info($name) ORDER BY cid",
            r =>
            {
                var name = r.GetString(0);
                return new ColumnSchema(
                    name,
                    r.GetString(1),
                    r.GetInt64(2) == 0,
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.GetInt32(4),
                    singleUnique.Contains(name),
                    SensitiveData.IsSecretColumn(table, name));
            },
            table);

        var foreignKeys = Query(
            connection,
            "SELECT id, \"table\", \"from\", \"to\", on_delete, on_update FROM pragma_foreign_key_list($name) ORDER BY id, seq",
            r => (Id: r.GetInt64(0), Table: r.GetString(1), From: r.GetString(2), To: r.IsDBNull(3) ? "(primary key)" : r.GetString(3), OnDelete: r.GetString(4), OnUpdate: r.GetString(5)),
            table)
            .GroupBy(k => k.Id)
            .Select(g => new ForeignKeySchema(
                g.Select(k => k.From).ToList(), g.First().Table, g.Select(k => k.To).ToList(), g.First().OnDelete, g.First().OnUpdate))
            .ToList();

        var rowCount = Query(connection, $"SELECT COUNT(*) FROM {Quote(table)}", r => r.GetInt64(0))[0];

        return new TableSchema(table, rowCount, columns, foreignKeys, indexes, sql, ReadSamples(connection, table, columns, sampleRows));
    }

    private static List<IReadOnlyList<string?>> ReadSamples(
        SqliteConnection connection, string table, IReadOnlyList<ColumnSchema> columns, int sampleRows)
    {
        var keyColumn = columns.ToList().FindIndex(c => c.Name.Equals("Key", StringComparison.OrdinalIgnoreCase));
        var selected = string.Join(", ", columns.Select(c => Quote(c.Name)));

        return Query(
            connection,
            $"SELECT {selected} FROM {Quote(table)} LIMIT {sampleRows.ToString(CultureInfo.InvariantCulture)}",
            r =>
            {
                var settingKey = keyColumn < 0 || r.IsDBNull(keyColumn) ? null : r.GetValue(keyColumn).ToString();
                return (IReadOnlyList<string?>)columns
                    .Select((column, i) =>
                        r.IsDBNull(i) ? null
                        : column.Masked || SensitiveData.IsSecretSetting(table, column.Name, settingKey) ? SensitiveData.Mask
                        : Format(r.GetValue(i)))
                    .ToList();
            });
    }

    private static string Format(object value)
    {
        if (value is byte[] bytes)
        {
            return $"<{bytes.Length} bytes>";
        }

        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        if (text.Length <= MaxValueLength)
        {
            return text;
        }

        var end = char.IsHighSurrogate(text[MaxValueLength - 1]) ? MaxValueLength - 1 : MaxValueLength;
        return text[..end] + "…";
    }

    private static List<Relationship> Relationships(List<TableSchema> tables)
    {
        var enforced = tables
            .SelectMany(t => t.ForeignKeys.SelectMany(k =>
                k.Columns.Select((column, i) => new Relationship(t.Name, column, k.ReferencedTable, k.ReferencedColumns[i], true))))
            .ToList();

        bool Has(string table, string column) =>
            tables.Any(t => t.Name == table && t.Columns.Any(c => c.Name == column));

        var implied = ImpliedRelationships.Where(r =>
            Has(r.FromTable, r.FromColumn)
            && Has(r.ToTable, r.ToColumn)
            && !enforced.Any(e => e.FromTable == r.FromTable && e.FromColumn == r.FromColumn && e.ToTable == r.ToTable));

        return [.. enforced, .. implied];
    }

    private static List<T> Query<T>(SqliteConnection connection, string sql, Func<SqliteDataReader, T> map, string? name = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (name is not null)
        {
            command.Parameters.AddWithValue("$name", name);
        }

        using var reader = command.ExecuteReader();
        var results = new List<T>();
        while (reader.Read())
        {
            results.Add(map(reader));
        }

        return results;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
