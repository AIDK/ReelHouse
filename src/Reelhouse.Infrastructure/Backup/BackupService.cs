using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Backup;

/// <summary>A backup or restore problem with a message that is safe to show.</summary>
public sealed class BackupException(string message) : Exception(message);

public sealed record BackupSummary(string FilePath, int ArtworkFiles, long Bytes);

public sealed record RestoreSummary(int ArtworkFiles, string? PreviousDatabaseName, string? PreviousArtworkName);

/// <summary>
/// Backs up the data folder to a zip (the database, taken through SQLite's own backup so it is consistent while
/// the server runs, and the stored artwork) and restores such a zip while the server is stopped. A backup never
/// contains media files, temporary streaming files, logs or the TMDB key's protection (the key is stored
/// encrypted for the Windows account and only opens for that same account). A restore checks the archive before
/// it touches anything and keeps what it replaces next to the data folder contents with a "before-restore" name.
/// </summary>
public sealed class BackupService(TimeProvider time)
{
    public const string DatabaseEntry = "reelhouse.db";
    public const string ManifestEntry = "backup.json";
    public const string ArtworkFolder = "artwork";
    public const string BackupPrefix = "reelhouse-backup-";
    public const int FormatVersion = 1;
    public const int DefaultKeep = 10;

    private sealed record Manifest(int Format, DateTime CreatedUtc, int ArtworkFiles);

    public async Task<BackupSummary> CreateAsync(string dataFolder, string targetFolder, int keep, CancellationToken cancellationToken)
    {
        var databasePath = Path.Combine(dataFolder, ServiceCollectionExtensions.DatabaseFileName);
        if (!File.Exists(databasePath))
        {
            throw new BackupException("No Reelhouse database was found in the data folder, so there is nothing to back up.");
        }

        var artworkFolder = Path.Combine(dataFolder, ArtworkFolder);
        var target = Path.GetFullPath(targetFolder);
        if (IsInside(target, artworkFolder))
        {
            throw new BackupException("The backup folder cannot be inside the artwork folder.");
        }

        Directory.CreateDirectory(target);
        var staging = Path.Combine(Path.GetTempPath(), "reelhouse-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var finalPath = Path.Combine(target, BackupPrefix + stamp + ".zip");
        var partialPath = finalPath + ".partial";
        try
        {
            var copy = Path.Combine(staging, DatabaseEntry);
            CopyDatabase(databasePath, copy);

            var artwork = Directory.Exists(artworkFolder)
                ? Directory.EnumerateFiles(artworkFolder).Where(f => ArtworkRecord.IsValidFileName(Path.GetFileName(f))).ToList()
                : new List<string>();

            await using (var stream = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                await using (var manifest = zip.CreateEntry(ManifestEntry).Open())
                {
                    await JsonSerializer.SerializeAsync(manifest, new Manifest(FormatVersion, time.GetUtcNow().UtcDateTime, artwork.Count), cancellationToken: cancellationToken);
                }

                zip.CreateEntryFromFile(copy, DatabaseEntry, CompressionLevel.Optimal);
                foreach (var file in artwork)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    zip.CreateEntryFromFile(file, ArtworkFolder + "/" + Path.GetFileName(file), CompressionLevel.NoCompression);
                }
            }

            File.Move(partialPath, finalPath, overwrite: true);
            if (keep > 0)
            {
                DeleteOldBackups(target, keep);
            }

            return new BackupSummary(finalPath, artwork.Count, new FileInfo(finalPath).Length);
        }
        catch
        {
            TryDelete(partialPath);
            throw;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteFolder(staging);
        }
    }

    public async Task<RestoreSummary> RestoreAsync(string zipPath, string dataFolder, CancellationToken cancellationToken)
    {
        if (!File.Exists(zipPath))
        {
            throw new BackupException("The backup file was not found.");
        }

        Directory.CreateDirectory(dataFolder);
        var staging = Path.Combine(dataFolder, "restore-staging-" + Guid.NewGuid().ToString("N"));
        try
        {
            var artworkCount = await ExtractAndCheckAsync(zipPath, staging, cancellationToken);

            var databasePath = Path.Combine(dataFolder, ServiceCollectionExtensions.DatabaseFileName);
            EnsureNotInUse(databasePath);
            SqliteConnection.ClearAllPools();

            var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string? previousDatabase = null;
            string? previousArtwork = null;
            var moved = new List<(string From, string To)>();
            try
            {
                if (File.Exists(databasePath))
                {
                    previousDatabase = ServiceCollectionExtensions.DatabaseFileName + ".before-restore-" + stamp;
                    Move(databasePath, Path.Combine(dataFolder, previousDatabase), moved);
                }

                foreach (var extra in new[] { "-wal", "-shm" })
                {
                    if (File.Exists(databasePath + extra))
                    {
                        Move(databasePath + extra, Path.Combine(dataFolder, ServiceCollectionExtensions.DatabaseFileName + ".before-restore-" + stamp + extra), moved);
                    }
                }

                var artworkPath = Path.Combine(dataFolder, ArtworkFolder);
                if (Directory.Exists(artworkPath))
                {
                    previousArtwork = ArtworkFolder + ".before-restore-" + stamp;
                    Move(artworkPath, Path.Combine(dataFolder, previousArtwork), moved);
                }

                Move(Path.Combine(staging, DatabaseEntry), databasePath, moved);
                var stagedArtwork = Path.Combine(staging, ArtworkFolder);
                if (Directory.Exists(stagedArtwork))
                {
                    Move(stagedArtwork, artworkPath, moved);
                }
            }
            catch
            {
                // Put back whatever was moved, newest first, so a failed restore leaves the data as it was.
                foreach (var (from, to) in Enumerable.Reverse(moved))
                {
                    try
                    {
                        if (Directory.Exists(to) || File.Exists(to))
                        {
                            Directory.Move(to, from);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        try
                        {
                            File.Move(to, from, overwrite: true);
                        }
                        catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
                        {
                            // Nothing more can be done here; the "before-restore" items stay for the user.
                        }
                    }
                }

                throw;
            }

            return new RestoreSummary(artworkCount, previousDatabase, previousArtwork);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteFolder(staging);
        }
    }

    private static void Move(string from, string to, List<(string, string)> moved)
    {
        if (Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }

        moved.Add((from, to));
    }

    private static async Task<int> ExtractAndCheckAsync(string zipPath, string staging, CancellationToken cancellationToken)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(zipPath);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new BackupException("That file is not a readable Reelhouse backup.");
        }

        using (zip)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                // Only the names a backup contains are accepted; nothing is ever written to a name chosen by the archive.
                var name = entry.FullName;
                var allowed = name is ManifestEntry or DatabaseEntry
                    || (name.StartsWith(ArtworkFolder + "/", StringComparison.Ordinal) && ArtworkRecord.IsValidFileName(name[(ArtworkFolder.Length + 1)..]));
                if (!allowed || !names.Add(name))
                {
                    throw new BackupException("That file is not a Reelhouse backup (it contains unexpected entries).");
                }
            }

            if (!names.Contains(ManifestEntry) || !names.Contains(DatabaseEntry))
            {
                throw new BackupException("That file is not a Reelhouse backup (the database is missing).");
            }

            using (var manifestStream = zip.GetEntry(ManifestEntry)!.Open())
            {
                try
                {
                    var manifest = await JsonSerializer.DeserializeAsync<Manifest>(manifestStream, cancellationToken: cancellationToken);
                    if (manifest is null || manifest.Format != FormatVersion)
                    {
                        throw new BackupException("This backup was made by a different version of Reelhouse and cannot be restored here.");
                    }
                }
                catch (JsonException)
                {
                    throw new BackupException("That file is not a Reelhouse backup (its description is unreadable).");
                }
            }

            Directory.CreateDirectory(staging);
            var artworkCount = 0;
            foreach (var entry in zip.Entries.Where(e => e.FullName != ManifestEntry))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = Path.Combine(staging, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: false);
                if (entry.FullName != DatabaseEntry)
                {
                    artworkCount++;
                }
            }

            CheckDatabase(Path.Combine(staging, DatabaseEntry));
            return artworkCount;
        }
    }

    private static void CheckDatabase(string path)
    {
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var integrity = connection.CreateCommand();
            integrity.CommandText = "PRAGMA integrity_check;";
            if (!string.Equals(integrity.ExecuteScalar()?.ToString(), "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new BackupException("The database inside the backup is damaged, so nothing was restored.");
            }

            using var history = connection.CreateCommand();
            history.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = '__EFMigrationsHistory';";
            if (Convert.ToInt64(history.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 0)
            {
                throw new BackupException("The database inside the backup is not a Reelhouse database.");
            }
        }
        catch (SqliteException)
        {
            throw new BackupException("The database inside the backup could not be read, so nothing was restored.");
        }
    }

    private static void EnsureNotInUse(string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            return;
        }

        try
        {
            using var probe = new FileStream(databasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new BackupException("The Reelhouse database is in use. Stop Reelhouse first, then restore.");
        }
    }

    private static void CopyDatabase(string source, string destination)
    {
        using var from = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destination, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        from.Open();
        to.Open();
        from.BackupDatabase(to);
    }

    private static void DeleteOldBackups(string folder, int keep)
    {
        var old = Directory.EnumerateFiles(folder, BackupPrefix + "*.zip")
            .Where(f => Path.GetFileName(f).Length == (BackupPrefix + "yyyyMMdd-HHmmss.zip").Length)
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
            .Skip(keep);
        foreach (var file in old)
        {
            TryDelete(file);
        }
    }

    private static bool IsInside(string candidate, string container)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(container));
        var path = Path.TrimEndingDirectorySeparator(candidate);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(path, full, comparison) || path.StartsWith(full + Path.DirectorySeparatorChar, comparison);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leftover temporary files are harmless.
        }
    }

    private static void TryDeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leftover temporary files are harmless.
        }
    }
}
