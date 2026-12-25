namespace Reelhouse.Application.Metadata;

/// <summary>
/// Decides whether the provider's best answer is clear enough to accept without asking. Deliberately strict:
/// the title must be identical (ignoring case and punctuation), a year in the file name must be the same
/// year, and no other answer may fit as well. Everything else is left for a person.
/// </summary>
public static class AutoMatchRules
{
    public static bool IsClear(IReadOnlyList<RankedCandidate> ranked, string title, int? year)
    {
        ArgumentNullException.ThrowIfNull(ranked);

        var wanted = CandidateRanker.Normalise(title);
        if (ranked.Count == 0 || wanted.Length < 2 || !ranked[0].IsBestMatch)
        {
            return false;
        }

        var top = ranked[0].Candidate;
        var exactTitle = CandidateRanker.Normalise(top.Title) == wanted || CandidateRanker.Normalise(top.OriginalTitle) == wanted;
        if (!exactTitle)
        {
            return false;
        }

        if (year is int wantedYear && top.Year != wantedYear)
        {
            return false;
        }

        if (ranked.Count > 1)
        {
            var topScore = CandidateRanker.Score(top, wanted, year);
            var secondScore = CandidateRanker.Score(ranked[1].Candidate, wanted, year);
            if (secondScore >= topScore)
            {
                return false;
            }
        }

        return true;
    }
}
