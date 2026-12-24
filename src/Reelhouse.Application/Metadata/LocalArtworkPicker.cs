namespace Reelhouse.Application.Metadata;

/// <summary>Picks poster and fanart file names from a folder listing. Pure; the caller does the file access.</summary>
public static class LocalArtworkPicker
{
    private static readonly string[] PosterStems = { "poster", "folder", "cover" };
    private static readonly string[] FanartStems = { "fanart", "backdrop" };
    private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png" };

    public static string? PickPoster(IEnumerable<string> fileNames) => Pick(fileNames, PosterStems);

    public static string? PickFanart(IEnumerable<string> fileNames) => Pick(fileNames, FanartStems);

    private static string? Pick(IEnumerable<string> fileNames, string[] stems)
    {
        var names = fileNames.ToList();
        foreach (var stem in stems)
        {
            foreach (var extension in ImageExtensions)
            {
                var match = names.FirstOrDefault(name => string.Equals(name, stem + extension, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    return match;
                }
            }
        }

        return null;
    }
}
