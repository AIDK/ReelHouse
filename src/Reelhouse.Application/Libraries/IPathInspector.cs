namespace Reelhouse.Application.Libraries;

/// <summary>Filesystem facts needed to validate a library root. Implemented in Infrastructure.</summary>
public interface IPathInspector
{
    bool DirectoryExists(string path);

    /// <summary>True for symbolic links, junctions and other reparse points. Unknown counts as true.</summary>
    bool IsReparsePoint(string path);

    /// <summary>True when the folder can be listed. Reads at most one entry.</summary>
    bool IsReadable(string path);
}
