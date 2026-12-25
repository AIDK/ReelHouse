using Reelhouse.Application.Configuration;
using Reelhouse.Infrastructure.Backup;

namespace Reelhouse.Web.Commands;

/// <summary>
/// "backup" and "restore" run in the console and exit without starting the web server. Backup also works while the
/// server runs; restore needs the server stopped.
/// </summary>
public static class BackupCommands
{
    public static bool IsBackupCommand(string[] args) =>
        args.Length > 0 && (Is(args[0], "backup") || Is(args[0], "restore"));

    public static async Task<int> RunAsync(string[] args, ReelhouseOptions options, TextReader input, TextWriter output, TimeProvider time)
    {
        var service = new BackupService(time);
        var dataFolder = options.ResolveDataFolder();
        try
        {
            if (Is(args[0], "backup"))
            {
                return await BackupAsync(args, dataFolder, service, output);
            }

            return await RestoreAsync(args, dataFolder, service, input, output);
        }
        catch (BackupException ex)
        {
            await output.WriteLineAsync(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await output.WriteLineAsync("A file or folder could not be read or written: " + ex.Message);
            return 1;
        }
    }

    private static async Task<int> BackupAsync(string[] args, string dataFolder, BackupService service, TextWriter output)
    {
        var target = Path.Combine(dataFolder, "backups");
        var keep = BackupService.DefaultKeep;
        for (var i = 1; i < args.Length; i++)
        {
            if (Is(args[i], "--keep") && i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed) && parsed >= 0)
            {
                keep = parsed;
                i++;
            }
            else if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                target = args[i];
            }
            else
            {
                await output.WriteLineAsync("Usage: backup [target folder] [--keep N]");
                return 2;
            }
        }

        var summary = await service.CreateAsync(dataFolder, target, keep, CancellationToken.None);
        await output.WriteLineAsync($"Backup written to {summary.FilePath} ({summary.Bytes / 1024} KB, {summary.ArtworkFiles} pictures).");
        await output.WriteLineAsync("Keep a copy on another drive. It does not contain your media files.");
        return 0;
    }

    private static async Task<int> RestoreAsync(string[] args, string dataFolder, BackupService service, TextReader input, TextWriter output)
    {
        var path = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        var confirmed = args.Any(a => Is(a, "--yes"));
        if (path is null)
        {
            await output.WriteLineAsync("Usage: restore <backup file.zip> [--yes]");
            return 2;
        }

        if (!confirmed)
        {
            await output.WriteLineAsync("This replaces the Reelhouse database and pictures with the ones in the backup.");
            await output.WriteLineAsync("The current ones are kept next to them with a 'before-restore' name. Stop Reelhouse first.");
            await output.WriteAsync("Type RESTORE to continue: ");
            var answer = await input.ReadLineAsync();
            if (!string.Equals(answer?.Trim(), "RESTORE", StringComparison.Ordinal))
            {
                await output.WriteLineAsync("Nothing was changed.");
                return 2;
            }
        }

        var summary = await service.RestoreAsync(path, dataFolder, CancellationToken.None);
        await output.WriteLineAsync($"Restored the database and {summary.ArtworkFiles} pictures. Start Reelhouse again.");
        if (summary.PreviousDatabaseName is not null)
        {
            await output.WriteLineAsync($"The previous database was kept as {summary.PreviousDatabaseName} in the data folder; delete it when you are happy.");
        }

        await output.WriteLineAsync("The TMDB key only works for the Windows account that saved it. If you restored on another account, enter it again in Settings.");
        return 0;
    }

    private static bool Is(string value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
}
