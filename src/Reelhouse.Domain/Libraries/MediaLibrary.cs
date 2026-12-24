namespace Reelhouse.Domain.Libraries;

/// <summary>
/// A folder Reelhouse may read for one kind of media. Removing a library removes this
/// record only; it never changes files on disk.
/// </summary>
public sealed class MediaLibrary
{
    public const int MaxNameLength = 100;

    // Parameterless constructor for EF Core materialisation.
    private MediaLibrary()
    {
        Name = string.Empty;
        RootPath = string.Empty;
    }

    private MediaLibrary(Guid id, string name, LibraryKind kind, string rootPath, DateTime createdUtc)
    {
        Id = id;
        Name = name;
        Kind = kind;
        RootPath = rootPath;
        CreatedUtc = createdUtc;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public LibraryKind Kind { get; private set; }

    /// <summary>Full, normalised path. Path checks happen in the application layer before this is set.</summary>
    public string RootPath { get; private set; }

    public DateTime CreatedUtc { get; private set; }

    public static MediaLibrary Create(Guid id, string name, LibraryKind kind, string rootPath, DateTime utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A library id is required.", nameof(id));
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0 || trimmedName.Length > MaxNameLength)
        {
            throw new ArgumentException($"A library name must be 1 to {MaxNameLength} characters.", nameof(name));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (string.IsNullOrWhiteSpace(rootPath) || !Path.IsPathFullyQualified(rootPath))
        {
            throw new ArgumentException("A library root must be a full path.", nameof(rootPath));
        }

        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be UTC.", nameof(utcNow));
        }

        return new MediaLibrary(id, trimmedName, kind, rootPath, utcNow);
    }
}
