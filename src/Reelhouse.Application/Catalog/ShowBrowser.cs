using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback.Progress;

namespace Reelhouse.Application.Catalog;

public enum NextKind
{
    /// <summary>Nothing of the show has been watched yet.</summary>
    Start,

    /// <summary>An episode is part watched.</summary>
    Resume,

    /// <summary>The first episode not watched yet, after others that were.</summary>
    Next,

    /// <summary>Everything is watched; this is the first episode again.</summary>
    Rewatch,
}

public sealed record NextUp(EpisodeEntry Episode, NextKind Kind);

/// <summary>How much of one season this account has watched. Number is null for files with no readable season.</summary>
public sealed record SeasonProgress(int? Number, int Total, int Watched);

/// <summary>One show as one account sees it.</summary>
public sealed record ShowStanding(
    ShowEntry Entry,
    int Watched,
    bool Started,
    NextUp? Next,
    DateTime LastPlayedUtc,
    int NewEpisodes)
{
    public ShowTitle Show => Entry.Show;

    public int Total => Entry.Episodes.Count;

    public bool Finished => Total > 0 && Watched == Total;

    public bool InProgress => Started && !Finished;

    public double Fraction => Total == 0 ? 0 : (double)Watched / Total;
}

/// <summary>Filtering, sorting and progress for the Shows page, over the list of every show.</summary>
public static class ShowBrowser
{
    /// <summary>An episode counts as new for this long after its file first appears.</summary>
    public static readonly TimeSpan NewFor = TimeSpan.FromDays(14);

    /// <summary>How far back the Recently added shelf looks.</summary>
    public static readonly TimeSpan RecentFor = TimeSpan.FromDays(30);

    /// <summary>
    /// The episode to play: the one part watched, else the first not watched, else the first again.
    /// Specials (season 0) come after the numbered seasons. Null when there is nothing to play.
    /// </summary>
    public static NextUp? FindNext(IEnumerable<EpisodeEntry> episodes, IReadOnlyDictionary<Guid, ProgressMark> marks)
    {
        ArgumentNullException.ThrowIfNull(episodes);
        ArgumentNullException.ThrowIfNull(marks);

        var playable = episodes.Where(e => e.FileId != Guid.Empty).OrderBy(e => e.Season == 0).ToList();
        if (playable.Count == 0)
        {
            return null;
        }

        var part = playable.FirstOrDefault(e => marks.GetValueOrDefault(e.FileId) is { Watched: false, Fraction: > 0 });
        if (part is not null)
        {
            return new NextUp(part, NextKind.Resume);
        }

        var unwatched = playable.FirstOrDefault(e => marks.GetValueOrDefault(e.FileId) is not { Watched: true });
        if (unwatched is null)
        {
            return new NextUp(playable[0], NextKind.Rewatch);
        }

        var anyWatched = playable.Any(e => marks.GetValueOrDefault(e.FileId) is { Watched: true });
        return new NextUp(unwatched, anyWatched ? NextKind.Next : NextKind.Start);
    }

    /// <summary>" S2 · E4", or an empty string when the numbers are not known.</summary>
    public static string Code(EpisodeEntry episode)
    {
        ArgumentNullException.ThrowIfNull(episode);
        return episode.Season is int season && episode.Episode is int number ? $"S{season} · E{number}" : string.Empty;
    }

    /// <summary>The text of a play button, such as "Resume S2 · E4".</summary>
    public static string PlayLabel(NextUp next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var verb = next.Kind switch
        {
            NextKind.Resume => "Resume",
            NextKind.Next => "Play next",
            NextKind.Rewatch => "Watch again",
            _ => "Play",
        };
        var code = Code(next.Episode);
        return next.Kind == NextKind.Rewatch || code.Length == 0 ? verb : $"{verb} {code}";
    }

    public static ShowStanding Standing(ShowEntry entry, IReadOnlyDictionary<Guid, ProgressMark> marks, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(marks);

        var own = entry.Episodes.Select(e => marks.GetValueOrDefault(e.FileId)).OfType<ProgressMark>().ToList();
        return new ShowStanding(
            entry,
            own.Count(m => m.Watched),
            own.Count > 0,
            FindNext(entry.Episodes, marks),
            own.Count == 0 ? default : own.Max(m => m.UpdatedUtc),
            entry.Episodes.Count(e => nowUtc - e.FirstSeenUtc < NewFor));
    }

    public static IReadOnlyList<SeasonProgress> Seasons(ShowEntry entry, IReadOnlyDictionary<Guid, ProgressMark> marks)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(marks);

        return entry.Episodes
            .GroupBy(e => e.Season)
            .OrderBy(g => g.Key ?? int.MaxValue)
            .Select(g => new SeasonProgress(g.Key, g.Count(), g.Count(e => marks.GetValueOrDefault(e.FileId) is { Watched: true })))
            .ToList();
    }

    /// <summary>The shows a query asks for. <paramref name="shows"/> arrives most recently added first.</summary>
    public static IReadOnlyList<ShowStanding> Apply(IReadOnlyList<ShowStanding> shows, BrowseQuery query)
    {
        ArgumentNullException.ThrowIfNull(shows);
        ArgumentNullException.ThrowIfNull(query);

        var matching = shows.Where(s =>
            (string.IsNullOrEmpty(query.Search) || s.Show.Title.Contains(query.Search, StringComparison.OrdinalIgnoreCase))
            && (query.Year is null || s.Show.Year == query.Year)
            && (query.Decade is null || MovieBrowser.DecadeOf(s.Show.Year) == query.Decade)
            && (string.IsNullOrEmpty(query.Genre) || (s.Show.Genres?.Contains(query.Genre, StringComparer.OrdinalIgnoreCase) ?? false)));

        return query.Sort switch
        {
            BrowseSort.Title => matching.OrderBy(s => s.Show.Title, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Show.Year).ToList(),
            BrowseSort.Year => matching.OrderByDescending(s => s.Show.Year).ThenBy(s => s.Show.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            BrowseSort.Rating => matching.OrderByDescending(s => s.Show.Rating ?? -1).ThenBy(s => s.Show.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => matching.ToList(),
        };
    }

    public static IReadOnlyList<string> Genres(IReadOnlyList<ShowStanding> shows) =>
        shows.SelectMany(s => s.Show.Genres ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The decades that have a show, newest first.</summary>
    public static IReadOnlyList<int> Decades(IReadOnlyList<ShowStanding> shows) =>
        shows.Select(s => MovieBrowser.DecadeOf(s.Show.Year)).OfType<int>().Distinct().OrderByDescending(d => d).ToList();
}
