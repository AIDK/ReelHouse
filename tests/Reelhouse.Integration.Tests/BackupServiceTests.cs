using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Configuration;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure;
using Reelhouse.Infrastructure.Backup;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.Web.Commands;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Backs up and restores real SQLite files, but only inside throwaway folders. Never the user's own data.</summary>
public sealed class BackupServiceTests : IDisposable
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTime Moment = new(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"));
    private readonly string _data;
    private readonly string _backups;
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));

    public BackupServiceTests()
    {
        _data = Path.Combine(_root, "data");
        _backups = Path.Combine(_root, "backups");
        Directory.CreateDirectory(Path.Combine(_data, "artwork"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string ArtName() => Guid.NewGuid().ToString("N") + ".jpg";

    private ReelhouseDbContext OpenDb()
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(_data, ServiceCollectionExtensions.DatabaseFileName), Pooling = false }.ToString();
        return new ReelhouseDbContext(new DbContextOptionsBuilder<ReelhouseDbContext>().UseSqlite(connection).Options);
    }

    private (string Title, string Art) SeedData()
    {
        using var db = OpenDb();
        db.Database.Migrate();
        db.ShowMatches.Add(ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "harbor show", "tmdb", "1", "Harbor Show", 2018, null, Moment));
        db.SaveChanges();
        var art = ArtName();
        File.WriteAllBytes(Path.Combine(_data, "artwork", art), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(_data, "artwork", "not-artwork.txt"), "ignored");
        Directory.CreateDirectory(Path.Combine(_data, "live-temp"));
        File.WriteAllText(Path.Combine(_data, "live-temp", "segment.ts"), "ignored");
        return ("Harbor Show", art);
    }

    [Fact]
    public async Task Backup_ContainsTheDatabaseAndArtworkOnly_AndKeepsTheNewestFiles()
    {
        var (_, art) = SeedData();
        var service = new BackupService(_time);

        var first = await service.CreateAsync(_data, _backups, keep: 2, CancellationToken.None);
        _time.Now = _time.Now.AddMinutes(1);
        await service.CreateAsync(_data, _backups, keep: 2, CancellationToken.None);
        _time.Now = _time.Now.AddMinutes(1);
        var third = await service.CreateAsync(_data, _backups, keep: 2, CancellationToken.None);

        Assert.Equal(1, third.ArtworkFiles);
        using (var zip = ZipFile.OpenRead(third.FilePath))
        {
            var names = zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToList();
            Assert.Equal(new[] { "artwork/" + art, "backup.json", "reelhouse.db" }.OrderBy(n => n, StringComparer.Ordinal), names);
        }

        Assert.Equal(2, Directory.GetFiles(_backups, "*.zip").Length);
        Assert.False(File.Exists(first.FilePath));
        Assert.Empty(Directory.GetFiles(_backups, "*.partial"));
    }

    [Fact]
    public async Task Restore_BringsBackTheBackedUpData_AndKeepsWhatItReplaced()
    {
        var (title, art) = SeedData();
        var service = new BackupService(_time);
        var backup = await service.CreateAsync(_data, _backups, keep: 5, CancellationToken.None);

        using (var db = OpenDb())
        {
            db.ShowMatches.RemoveRange(db.ShowMatches);
            db.SaveChanges();
        }

        SqliteConnection.ClearAllPools();
        File.Delete(Path.Combine(_data, "artwork", art));
        File.WriteAllBytes(Path.Combine(_data, "artwork", ArtName()), new byte[] { 9 });

        _time.Now = _time.Now.AddHours(1);
        var summary = await service.RestoreAsync(backup.FilePath, _data, CancellationToken.None);

        Assert.Equal(1, summary.ArtworkFiles);
        using (var db = OpenDb())
        {
            Assert.Equal(title, Assert.Single(db.ShowMatches.AsNoTracking().ToList()).Title);
        }

        Assert.True(File.Exists(Path.Combine(_data, "artwork", art)));
        Assert.Single(Directory.GetFiles(Path.Combine(_data, "artwork"), "*.jpg"));
        Assert.True(File.Exists(Path.Combine(_data, summary.PreviousDatabaseName!)));
        Assert.True(Directory.Exists(Path.Combine(_data, summary.PreviousArtworkName!)));
        Assert.Empty(Directory.GetDirectories(_data, "restore-staging-*"));
    }

    [Fact]
    public async Task Restore_RefusesArchivesThatAreNotBackups_AndChangesNothing()
    {
        SeedData();
        var before = File.ReadAllBytes(Path.Combine(_data, "reelhouse.db"));
        var service = new BackupService(_time);
        Directory.CreateDirectory(_backups);

        var traversal = Path.Combine(_backups, "traversal.zip");
        using (var zip = ZipFile.Open(traversal, ZipArchiveMode.Create))
        {
            zip.CreateEntry("backup.json").Open().Dispose();
            zip.CreateEntry("reelhouse.db").Open().Dispose();
            zip.CreateEntry("../evil.txt").Open().Dispose();
        }

        var noDatabase = Path.Combine(_backups, "nodb.zip");
        using (var zip = ZipFile.Open(noDatabase, ZipArchiveMode.Create))
        {
            zip.CreateEntry("backup.json").Open().Dispose();
        }

        var notSqlite = Path.Combine(_backups, "notsqlite.zip");
        using (var zip = ZipFile.Open(notSqlite, ZipArchiveMode.Create))
        {
            await using (var manifest = zip.CreateEntry("backup.json").Open())
            {
                await manifest.WriteAsync("{\"Format\":1,\"CreatedUtc\":\"2026-12-25T10:00:00Z\",\"ArtworkFiles\":0}"u8.ToArray());
            }

            await using var db = zip.CreateEntry("reelhouse.db").Open();
            await db.WriteAsync("this is not a database"u8.ToArray());
        }

        var plainText = Path.Combine(_backups, "plain.zip");
        File.WriteAllText(plainText, "not a zip");

        foreach (var path in new[] { traversal, noDatabase, notSqlite, plainText, Path.Combine(_backups, "missing.zip") })
        {
            await Assert.ThrowsAsync<BackupException>(() => service.RestoreAsync(path, _data, CancellationToken.None));
        }

        Assert.Equal(before, File.ReadAllBytes(Path.Combine(_data, "reelhouse.db")));
        Assert.False(File.Exists(Path.Combine(_root, "evil.txt")));
        Assert.Empty(Directory.GetDirectories(_data, "restore-staging-*"));
    }

    [Fact]
    public async Task Backup_WithoutADatabase_ExplainsWhy()
    {
        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);

        await Assert.ThrowsAsync<BackupException>(() => new BackupService(_time).CreateAsync(empty, _backups, 5, CancellationToken.None));
    }

    [Fact]
    public async Task Commands_BackupThenRestoreWithConfirmation()
    {
        SeedData();
        var options = new ReelhouseOptions { DataFolder = _data };
        var output = new StringWriter();

        var backupCode = await BackupCommands.RunAsync(new[] { "backup", _backups }, options, new StringReader(string.Empty), output, _time);
        var zip = Directory.GetFiles(_backups, "*.zip").Single();
        var declined = await BackupCommands.RunAsync(new[] { "restore", zip }, options, new StringReader("no"), output, _time);
        var accepted = await BackupCommands.RunAsync(new[] { "restore", zip }, options, new StringReader("RESTORE"), output, _time);
        var missing = await BackupCommands.RunAsync(new[] { "restore" }, options, new StringReader(string.Empty), output, _time);

        Assert.Equal(0, backupCode);
        Assert.Equal(2, declined);
        Assert.Equal(0, accepted);
        Assert.Equal(2, missing);
        Assert.Contains("Nothing was changed.", output.ToString());
        Assert.DoesNotContain("Exception", output.ToString());
    }
}
