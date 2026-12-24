using System.IO;
using System.Runtime.CompilerServices;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>
/// Walks a library folder without following reparse points (symlinks, junctions) and skips excluded
/// folder names. Enumerates lazily so a cancelled scan stops promptly.
/// </summary>
public sealed class FileSystemScanner : IScanFileSystem
{
    private static readonly EnumerationOptions FolderOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
    };

    public async IAsyncEnumerable<DiscoveredFile> EnumerateVideoFilesAsync(
        string rootPath,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        var root = Path.GetFullPath(rootPath);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("The library folder could not be found.");
        }

        var folders = new Stack<string>();
        folders.Push(root);

        while (folders.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = folders.Pop();

            foreach (var entry in new DirectoryInfo(current).EnumerateFileSystemInfos("*", FolderOptions))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (entry is DirectoryInfo folder)
                {
                    if (!ExclusionRules.IsExcludedName(folder.Name))
                    {
                        folders.Push(folder.FullName);
                    }

                    continue;
                }

                if (entry is FileInfo file
                    && ExclusionRules.IsVideoCandidate(file.Name)
                    && !ExclusionRules.IsExcludedName(file.Name))
                {
                    yield return new DiscoveredFile(file.FullName, file.Length, file.LastWriteTimeUtc);
                }
            }

            await Task.Yield();
        }
    }
}
