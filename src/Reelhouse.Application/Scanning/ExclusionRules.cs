namespace Reelhouse.Application.Scanning;

/// <summary>Folder and file names skipped by scans, and the video extensions that are candidates.</summary>
public static class ExclusionRules
{
    private static readonly HashSet<string> ExcludedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "sample",
        "samples",
        "extras",
        "featurettes",
        "trash",
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv",
        ".mp4",
        ".m4v",
        ".avi",
        ".mov",
        ".wmv",
        ".ts",
        ".webm",
    };

    /// <summary>True for a folder or file whose name (without extension) is an excluded word.</summary>
    public static bool IsExcludedName(string name)
    {
        var baseName = System.IO.Path.GetFileNameWithoutExtension(name);
        return ExcludedNames.Contains(name) || ExcludedNames.Contains(baseName);
    }

    /// <summary>The extension is only a filter. FFprobe decides what a file really is.</summary>
    public static bool IsVideoCandidate(string fileName) =>
        VideoExtensions.Contains(System.IO.Path.GetExtension(fileName));
}
