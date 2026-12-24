using System.Text.RegularExpressions;

namespace Reelhouse.Domain.Metadata;

public enum ArtworkKind
{
    Poster = 1,
    Backdrop = 2,
}

/// <summary>
/// A stored thumbnail for a confirmed match. The file name is generated here, never taken from the provider,
/// so it cannot point outside the artwork folder.
/// </summary>
public sealed class ArtworkRecord
{
    public const int SourceHashLength = 64;

    private static readonly Regex FileNamePattern = new("^[a-f0-9]{32}\\.jpg$", RegexOptions.CultureInvariant);

    private ArtworkRecord()
    {
    }

    private ArtworkRecord(Guid id, Guid metadataMatchId, ArtworkKind kind, string fileName, string sourceHash, DateTime nowUtc)
    {
        Id = id;
        MetadataMatchId = metadataMatchId;
        Kind = kind;
        FileName = fileName;
        SourceHash = sourceHash;
        CreatedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid MetadataMatchId { get; private set; }

    public ArtworkKind Kind { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the provider path the thumbnail came from, so a changed picture is fetched again.</summary>
    public string SourceHash { get; private set; } = string.Empty;

    public DateTime CreatedUtc { get; private set; }

    public static bool IsValidFileName(string? fileName) =>
        fileName is not null && FileNamePattern.IsMatch(fileName);

    public static ArtworkRecord Create(Guid id, Guid metadataMatchId, ArtworkKind kind, string fileName, string sourceHash, DateTime nowUtc)
    {
        if (id == Guid.Empty || metadataMatchId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        ValidateFields(fileName, sourceHash, nowUtc);
        return new ArtworkRecord(id, metadataMatchId, kind, fileName, sourceHash, nowUtc);
    }

    /// <summary>Points the record at a new thumbnail file after the picture changed.</summary>
    public void Replace(string fileName, string sourceHash, DateTime nowUtc)
    {
        ValidateFields(fileName, sourceHash, nowUtc);
        FileName = fileName;
        SourceHash = sourceHash;
        CreatedUtc = nowUtc;
    }

    private static void ValidateFields(string fileName, string sourceHash, DateTime nowUtc)
    {
        if (!IsValidFileName(fileName))
        {
            throw new ArgumentException("Artwork file names are generated and must match the pattern.", nameof(fileName));
        }

        if (sourceHash.Length != SourceHashLength || !sourceHash.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("The source hash must be a lower-case SHA-256 hex string.", nameof(sourceHash));
        }

        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be UTC.", nameof(nowUtc));
        }
    }
}
