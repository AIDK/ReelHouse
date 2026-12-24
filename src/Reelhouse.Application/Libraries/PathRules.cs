namespace Reelhouse.Application.Libraries;

/// <summary>Pure path rules. No filesystem access, so they are unit-testable.</summary>
public static class PathRules
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool IsUncPath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);

    /// <summary>Resolves '.' and '..' and removes trailing separators. Requires a fully qualified path.</summary>
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool IsDriveRoot(string normalizedPath)
    {
        var root = Path.GetPathRoot(normalizedPath);
        return root is not null && string.Equals(Path.TrimEndingDirectorySeparator(root), normalizedPath, PathComparison);
    }

    /// <summary>True when both paths are normalised and <paramref name="candidate"/> equals or sits under <paramref name="container"/>.</summary>
    public static bool IsSameOrInside(string candidate, string container)
    {
        if (string.Equals(candidate, container, PathComparison))
        {
            return true;
        }

        var prefix = container.EndsWith(Path.DirectorySeparatorChar) ? container : container + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, PathComparison);
    }

    /// <summary>
    /// The guard for any future file access: a candidate path must resolve to the root or a path under it.
    /// Symbolic links are checked separately when files are read (Milestones 3 and 6).
    /// </summary>
    public static bool IsWithinRoot(string root, string candidate)
    {
        if (!Path.IsPathFullyQualified(root) || !Path.IsPathFullyQualified(candidate))
        {
            return false;
        }

        return IsSameOrInside(Normalize(candidate), Normalize(root));
    }
}
