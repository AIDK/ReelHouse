using Reelhouse.Application.Libraries;
using Reelhouse.Application.Removal;

namespace Reelhouse.Infrastructure.Libraries;

/// <summary>
/// Deletes a video file from disk with its sidecar files. Safety rules, all checked before anything is deleted:
/// the path must be inside the library folder (never the folder itself or a drive root), and neither the file nor
/// any folder between it and the library folder may be a link or junction, so a link can never lead a delete
/// somewhere else. Only files are deleted; folders are removed only when they are empty, one by one, and never
/// recursively.
/// </summary>
public sealed class DiskMediaFileRemover : IMediaFileRemover
{
    /// <summary>The kinds of files stored beside a video with the video's name: subtitles, pictures and info files.</summary>
    internal static readonly HashSet<string> SidecarExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".vtt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".nfo", ".jpg", ".jpeg", ".png", ".tbn",
    };

    public FileRemoval Delete(string libraryRoot, string videoPath)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(videoPath)
            || !Path.IsPathFullyQualified(libraryRoot) || !Path.IsPathFullyQualified(videoPath))
        {
            return FileRemoval.Failed("The file location is not valid.");
        }

        var root = PathRules.Normalize(libraryRoot);
        var file = PathRules.Normalize(videoPath);
        if (PathRules.IsDriveRoot(root) || !PathRules.IsSameOrInside(file, root) || string.Equals(file, root, PathComparison))
        {
            return FileRemoval.Failed("The file is not inside its library folder, so it was not deleted.");
        }

        try
        {
            if (HasLinkBetween(root, file))
            {
                return FileRemoval.Failed("The file is reached through a link, so it was not deleted.");
            }

            var directory = Path.GetDirectoryName(file)!;
            var alreadyGone = !File.Exists(file);
            if (!alreadyGone)
            {
                File.Delete(file);
            }

            var sidecars = DeleteSidecars(directory, file);
            PruneEmptyFolders(root, directory);
            return new FileRemoval(true, alreadyGone, sidecars, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileRemoval.Failed("A file could not be deleted. It may be playing or locked, or read-only. Try again later.");
        }
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>True when the file, or a folder between the library folder (exclusive) and the file, is a link.</summary>
    private static bool HasLinkBetween(string root, string file)
    {
        for (var current = file; !string.Equals(current, root, PathComparison); current = Path.GetDirectoryName(current)!)
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (Path.GetDirectoryName(current) is null)
            {
                return true;
            }
        }

        return false;
    }

    private static int DeleteSidecars(string directory, string videoFile)
    {
        var stem = Path.GetFileNameWithoutExtension(videoFile);
        var deleted = 0;
        foreach (var candidate in Directory.EnumerateFiles(directory).ToList())
        {
            var name = Path.GetFileName(candidate);
            if (!IsSidecarName(stem, name) || (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            File.Delete(candidate);
            deleted++;
        }

        return deleted;
    }

    /// <summary>"Name.srt", "Name.en.srt" and "Name-poster.jpg" style files belong to the video "Name.mkv"; "Name 2.srt" does not.</summary>
    internal static bool IsSidecarName(string videoStem, string fileName)
    {
        if (!SidecarExtensions.Contains(Path.GetExtension(fileName)))
        {
            return false;
        }

        var withoutExtension = Path.GetFileNameWithoutExtension(fileName);
        if (!withoutExtension.StartsWith(videoStem, PathComparison))
        {
            return false;
        }

        // Exactly the video's name, or the name followed by a dot (language, forced) or a dash (poster, thumb).
        return withoutExtension.Length == videoStem.Length
            || withoutExtension[videoStem.Length] is '.' or '-';
    }

    private static void PruneEmptyFolders(string root, string directory)
    {
        var current = directory;
        while (!string.Equals(current, root, PathComparison) && PathRules.IsSameOrInside(current, root))
        {
            if (!Directory.Exists(current) || Directory.EnumerateFileSystemEntries(current).Any())
            {
                return;
            }

            try
            {
                Directory.Delete(current, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return;
            }

            current = Path.GetDirectoryName(current)!;
        }
    }
}
