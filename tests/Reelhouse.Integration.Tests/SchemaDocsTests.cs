using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.SchemaDocs;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Generates the schema documents from a migrated database, as the /db-schema command does.</summary>
public sealed class SchemaDocsTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 29, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rh-schema-" + Guid.NewGuid().ToString("N"));

    private string DatabasePath => Path.Combine(_folder, "reelhouse.db");

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_folder);
        var options = new DbContextOptionsBuilder<ReelhouseDbContext>()
            .UseSqlite($"DataSource={DatabasePath};Pooling=False").Options;
        await using var db = new ReelhouseDbContext(options);
        await db.Database.MigrateAsync();

        db.Users.Add(new IdentityUser("ann") { PasswordHash = "hash-value-1", SecurityStamp = "stamp-value-1", ConcurrencyStamp = "stamp-value-2" });
        db.AppSettings.Add(AppSetting.Create("metadata.tmdb.apiKey", "key-value-1", Now));
        db.AppSettings.Add(AppSetting.Create("video.encoder", "</script><b>a|b", Now));
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        Directory.Delete(_folder, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public void Read_ReportsColumnsKeysAndRelationships()
    {
        var schema = SchemaReader.Read(DatabasePath, 3, Now);

        var progress = schema.Tables.Single(t => t.Name == "WatchProgress");
        Assert.Equal(1, progress.Columns.Single(c => c.Name == "Id").PrimaryKeyOrder);
        Assert.False(progress.Columns.Single(c => c.Name == "UserId").Nullable);
        Assert.Contains(progress.ForeignKeys, k => k.ReferencedTable == "AspNetUsers" && k.OnDelete == "CASCADE");
        Assert.Contains(progress.Indexes, i => i.Unique && i.Columns.SequenceEqual(["UserId", "MediaFileId"]));
        Assert.Contains(schema.Relationships, r => r is { FromTable: "WatchProgress", ToTable: "MediaFiles", Enforced: false });
        Assert.Contains(schema.Relationships, r => r is { FromTable: "EpisodeInfos", ToTable: "ShowMatches", Enforced: true });
        Assert.True(schema.Tables.Single(t => t.Name == "MediaLibraries").Columns.Single(c => c.Name == "RootPath").Unique);
    }

    [Fact]
    public void Documents_HideSecretsAndEscapeSampleValues()
    {
        var schema = SchemaReader.Read(DatabasePath, 3, Now);

        var markdown = MarkdownWriter.Write(schema);
        var html = HtmlWriter.Write(schema);

        foreach (var document in new[] { markdown, html })
        {
            Assert.DoesNotContain("hash-value-1", document, StringComparison.Ordinal);
            Assert.DoesNotContain("stamp-value", document, StringComparison.Ordinal);
            Assert.DoesNotContain("key-value-1", document, StringComparison.Ordinal);
        }

        Assert.Contains("&lt;/script>&lt;b>a\\|b", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("</script><b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/*SCHEMA_JSON*/", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ListsTriggersAndLimitsSampleRows()
    {
        using (var connection = new SqliteConnection($"DataSource={DatabasePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TRIGGER trg_settings AFTER INSERT ON AppSettings BEGIN SELECT 1; END";
            command.ExecuteNonQuery();
        }

        var schema = SchemaReader.Read(DatabasePath, 1, Now);

        Assert.Equal("AppSettings", Assert.Single(schema.Triggers).Table);
        var settings = schema.Tables.Single(t => t.Name == "AppSettings");
        Assert.Equal(2, settings.RowCount);
        Assert.Single(settings.Samples);
        Assert.Contains("**trg_settings**", MarkdownWriter.Write(schema), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingDatabase_Throws() =>
        Assert.Throws<FileNotFoundException>(() => SchemaReader.Read(Path.Combine(_folder, "none.db"), 3, Now));
}
