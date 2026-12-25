using Reelhouse.Application.Libraries;
using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Metadata;

/// <summary>A movie file or a show that has no match yet.</summary>
public sealed record UnmatchedEntry(Guid LibraryId, string LibraryName, bool IsShow, string Title, int? Year, int Files);

/// <summary>The same provider title found more than once. Locations name the library and file (or show), never a full path.</summary>
public sealed record DuplicateEntry(string Title, int? Year, bool IsShow, IReadOnlyList<string> Locations);

public sealed record MaintenanceReport(
    IReadOnlyList<UnmatchedEntry> Unmatched,
    IReadOnlyList<DuplicateEntry> Duplicates,
    int HiddenCount);

/// <summary>What needs an administrator's attention across all libraries. Read only; it changes nothing.</summary>
public sealed class LibraryMaintenanceService(ILibraryRepository libraries, MatchService movies, ShowService shows)
{
    /// <summary>Each list is cut at this many entries so a huge library cannot make the page heavy.</summary>
    public const int MaxEntries = 500;

    public async Task<MaintenanceReport> BuildAsync(CancellationToken cancellationToken)
    {
        var unmatched = new List<UnmatchedEntry>();
        var movieDuplicates = new Dictionary<string, List<(string Title, int? Year, string Where)>>(StringComparer.Ordinal);
        var showDuplicates = new Dictionary<string, List<(string Title, int? Year, string Where)>>(StringComparer.Ordinal);
        var hidden = 0;

        foreach (var library in await libraries.ListAsync(cancellationToken))
        {
            if (library.Kind == LibraryKind.TvShows)
            {
                foreach (var group in await shows.ListShowsAsync(library, cancellationToken))
                {
                    if (group.Match is null)
                    {
                        unmatched.Add(new UnmatchedEntry(library.Id, library.Name, true, group.Title, group.Year, group.EpisodeCount));
                        continue;
                    }

                    hidden += group.Match.Hidden ? 1 : 0;
                    Add(showDuplicates, group.Match.ProviderId, group.Match.Title, group.Match.Year,
                        $"{library.Name}: {group.Title} ({group.EpisodeCount} episode{(group.EpisodeCount == 1 ? string.Empty : "s")})");
                }
            }
            else
            {
                foreach (var item in await movies.ListItemsAsync(library, cancellationToken))
                {
                    if (item.Match is null)
                    {
                        unmatched.Add(new UnmatchedEntry(library.Id, library.Name, false, item.Title, item.Year, 1));
                        continue;
                    }

                    hidden += item.Match.Hidden ? 1 : 0;
                    Add(movieDuplicates, item.Match.ProviderId, item.Match.Title, item.Match.Year,
                        $"{library.Name}: {Path.GetFileName(item.File.Path)}");
                }
            }
        }

        var duplicates = Duplicates(movieDuplicates, isShow: false).Concat(Duplicates(showDuplicates, isShow: true))
            .OrderBy(d => d.Title, StringComparer.OrdinalIgnoreCase)
            .Take(MaxEntries)
            .ToList();
        var orderedUnmatched = unmatched
            .OrderBy(u => u.LibraryName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Title, StringComparer.OrdinalIgnoreCase)
            .Take(MaxEntries)
            .ToList();
        return new MaintenanceReport(orderedUnmatched, duplicates, hidden);
    }

    private static void Add(Dictionary<string, List<(string, int?, string)>> map, string providerId, string title, int? year, string where)
    {
        if (!map.TryGetValue(providerId, out var list))
        {
            list = [];
            map[providerId] = list;
        }

        list.Add((title, year, where));
    }

    private static IEnumerable<DuplicateEntry> Duplicates(Dictionary<string, List<(string Title, int? Year, string Where)>> map, bool isShow) =>
        map.Values.Where(list => list.Count > 1)
            .Select(list => new DuplicateEntry(list[0].Title, list[0].Year, isShow, list.Select(x => x.Where).OrderBy(w => w, StringComparer.OrdinalIgnoreCase).ToList()));
}
