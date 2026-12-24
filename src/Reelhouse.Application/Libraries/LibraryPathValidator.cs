namespace Reelhouse.Application.Libraries;

/// <summary>
/// Decides whether a folder may become a library root. Messages are written for the admin
/// and never echo the paths of other libraries.
/// </summary>
public sealed class LibraryPathValidator(IPathInspector inspector)
{
    public PathValidationResult ValidateNewRoot(string? rawPath, IEnumerable<string> existingRoots, string dataFolder)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return PathValidationResult.Fail("Enter the full path to the folder.");
        }

        var trimmed = rawPath.Trim();

        if (!Path.IsPathFullyQualified(trimmed))
        {
            return PathValidationResult.Fail("Enter a full path, such as D:\\Movies.");
        }

        if (PathRules.IsUncPath(trimmed))
        {
            return PathValidationResult.Fail("Network paths (\\\\server\\share) are not supported yet. Map the share to a drive letter first.");
        }

        string normalized;
        try
        {
            normalized = PathRules.Normalize(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return PathValidationResult.Fail("That path is not valid.");
        }

        if (PathRules.IsDriveRoot(normalized))
        {
            return PathValidationResult.Fail("Choose a folder, not a whole drive.");
        }

        if (!inspector.DirectoryExists(normalized))
        {
            return PathValidationResult.Fail("That folder does not exist.");
        }

        if (inspector.IsReparsePoint(normalized))
        {
            return PathValidationResult.Fail("Links and junctions cannot be libraries. Choose the real folder.");
        }

        if (!inspector.IsReadable(normalized))
        {
            return PathValidationResult.Fail("Reelhouse cannot read that folder. Check its permissions.");
        }

        var normalizedDataFolder = PathRules.Normalize(dataFolder);
        if (PathRules.IsSameOrInside(normalized, normalizedDataFolder) || PathRules.IsSameOrInside(normalizedDataFolder, normalized))
        {
            return PathValidationResult.Fail("A library cannot overlap Reelhouse's data folder.");
        }

        foreach (var existing in existingRoots)
        {
            if (PathRules.IsSameOrInside(normalized, existing) || PathRules.IsSameOrInside(existing, normalized))
            {
                return PathValidationResult.Fail("This folder overlaps an existing library.");
            }
        }

        return PathValidationResult.Ok(normalized);
    }
}
