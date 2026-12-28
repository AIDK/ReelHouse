using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Reelhouse.Application.Artwork;

/// <summary>Checks provider picture paths and builds the file names used in the artwork folder.</summary>
public static partial class ArtworkPaths
{
    public const string PosterSize = "w500";
    public const string BackdropSize = "w1280";
    public const string StillSize = "w300";

    /// <summary>A TMDB picture path such as "/abc123.jpg". Anything else is refused before any request is made.</summary>
    [GeneratedRegex("^/[A-Za-z0-9]{1,64}\\.(jpg|png)$", RegexOptions.CultureInvariant)]
    private static partial Regex PathPattern();

    public static bool IsValidProviderPath(string? path) =>
        path is not null && PathPattern().IsMatch(path);

    public static string Sha256Hex(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>The cache file name for a candidate's picture: the first 32 hex digits of its path hash.</summary>
    public static string CandidateFileName(string providerPath) =>
        Sha256Hex(providerPath)[..32] + ".jpg";
}
