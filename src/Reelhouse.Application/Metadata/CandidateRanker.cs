namespace Reelhouse.Application.Metadata;

/// <summary>A candidate with its place in the list. The best guess is first and marked.</summary>
public sealed record RankedCandidate(MetadataCandidate Candidate, bool IsBestMatch);

/// <summary>
/// Orders provider candidates by how well they fit the file: the title (exact, or one containing the other)
/// and the year (same, or one year off). Ties keep the provider's order. The first candidate is marked as the
/// best match only when it scores at all.
/// </summary>
public static class CandidateRanker
{
    public static IReadOnlyList<RankedCandidate> Rank(IReadOnlyList<MetadataCandidate> candidates, string parsedTitle, int? parsedYear)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var wanted = Normalise(parsedTitle);
        var ordered = candidates
            .Select((candidate, index) => (candidate, index, score: Score(candidate, wanted, parsedYear)))
            .OrderByDescending(entry => entry.score)
            .ThenBy(entry => entry.index)
            .ToList();

        return ordered
            .Select((entry, rank) => new RankedCandidate(entry.candidate, rank == 0 && entry.score > 0))
            .ToList();
    }

    internal static int Score(MetadataCandidate candidate, string wantedTitle, int? parsedYear)
    {
        var titleScore = Math.Max(
            TitleScore(Normalise(candidate.Title), wantedTitle),
            TitleScore(Normalise(candidate.OriginalTitle), wantedTitle));

        var yearScore = 0;
        if (parsedYear is int year && candidate.Year is int candidateYear)
        {
            yearScore = candidateYear == year ? 3 : Math.Abs(candidateYear - year) == 1 ? 1 : 0;
        }

        return titleScore + yearScore;
    }

    private static int TitleScore(string candidateTitle, string wanted)
    {
        if (wanted.Length == 0 || candidateTitle.Length == 0)
        {
            return 0;
        }

        if (candidateTitle == wanted)
        {
            return 4;
        }

        return candidateTitle.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(candidateTitle, StringComparison.Ordinal)
            ? 1
            : 0;
    }

    /// <summary>Letters and digits only, upper case, so punctuation and spacing do not count.</summary>
    internal static string Normalise(string? text) =>
        text is null ? string.Empty : new string(text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
