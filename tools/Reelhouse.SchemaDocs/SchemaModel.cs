namespace Reelhouse.SchemaDocs;

public sealed record DatabaseSchema(
    string Source,
    DateTime GeneratedUtc,
    IReadOnlyList<TableSchema> Tables,
    IReadOnlyList<ViewSchema> Views,
    IReadOnlyList<TriggerSchema> Triggers,
    IReadOnlyList<Relationship> Relationships);

public sealed record TableSchema(
    string Name,
    long RowCount,
    IReadOnlyList<ColumnSchema> Columns,
    IReadOnlyList<ForeignKeySchema> ForeignKeys,
    IReadOnlyList<IndexSchema> Indexes,
    string Sql,
    IReadOnlyList<IReadOnlyList<string?>> Samples);

/// <summary><paramref name="PrimaryKeyOrder"/> is 0 for a column outside the primary key.</summary>
public sealed record ColumnSchema(
    string Name,
    string Type,
    bool Nullable,
    string? Default,
    int PrimaryKeyOrder,
    bool Unique,
    bool Masked);

public sealed record ForeignKeySchema(
    IReadOnlyList<string> Columns,
    string ReferencedTable,
    IReadOnlyList<string> ReferencedColumns,
    string OnDelete,
    string OnUpdate);

/// <summary><paramref name="Origin"/> is "primary key", "unique constraint" or "index".</summary>
public sealed record IndexSchema(string Name, bool Unique, string Origin, IReadOnlyList<string> Columns, string? Sql);

public sealed record ViewSchema(string Name, string Sql);

public sealed record TriggerSchema(string Name, string Table, string Sql);

/// <summary>A line in the diagram. <paramref name="Enforced"/> is false when the database has no foreign key for it.</summary>
public sealed record Relationship(string FromTable, string FromColumn, string ToTable, string ToColumn, bool Enforced);
