namespace Reelhouse.Domain.Metadata;

/// <summary>
/// Genre names are stored in one column as "|Drama|Comedy|", so a filter can match a whole name with LIKE.
/// This type builds and reads that form; nothing else writes it.
/// </summary>
public static class GenreList
{
    /// <summary>Stored when the provider knows the title and lists no genres, so it is not looked up again.</summary>
    public const string NoneStored = "|";

    public const int MaxGenres = 12;
    public const int MaxNameLength = 40;
    public const int MaxStoredLength = 520;

    /// <summary>Cleans names (trimmed, no separators, no duplicates, capped) and returns the stored form, or null for none.</summary>
    public static string? ToStored(IEnumerable<string>? names)
    {
        if (names is null)
        {
            return null;
        }

        var clean = new List<string>();
        foreach (var raw in names)
        {
            var name = CleanName(raw);
            if (name is not null && !clean.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                clean.Add(name);
            }

            if (clean.Count >= MaxGenres)
            {
                break;
            }
        }

        return clean.Count == 0 ? null : "|" + string.Join('|', clean) + "|";
    }

    public static IReadOnlyList<string> Split(string? stored) =>
        string.IsNullOrEmpty(stored)
            ? Array.Empty<string>()
            : stored.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>One genre name from the address bar or a provider, or null when it is empty or unusable.</summary>
    public static string? CleanName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var name = new string(raw.Where(c => c != '|' && !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
        {
            return null;
        }

        return name.Length <= MaxNameLength ? name : name[..MaxNameLength].TrimEnd();
    }
}
