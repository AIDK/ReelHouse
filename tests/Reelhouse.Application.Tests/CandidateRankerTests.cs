using Reelhouse.Application.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class CandidateRankerTests
{
    [Fact]
    public void ExactTitleAndYear_IsFirstAndMarkedBestMatch()
    {
        var candidates = new[]
        {
            new MetadataCandidate("1", "Harbor Lights Returns", 2021),
            new MetadataCandidate("2", "Harbor Lights", 2019),
        };

        var ranked = CandidateRanker.Rank(candidates, "Harbor Lights", 2019);

        Assert.Equal("2", ranked[0].Candidate.ProviderId);
        Assert.True(ranked[0].IsBestMatch);
        Assert.False(ranked[1].IsBestMatch);
    }

    [Fact]
    public void SameTitle_CloserYearWinsOverProviderOrder()
    {
        var candidates = new[]
        {
            new MetadataCandidate("far", "Glass Lantern", 1990),
            new MetadataCandidate("near", "Glass Lantern", 2018),
        };

        var ranked = CandidateRanker.Rank(candidates, "Glass Lantern", 2019);

        Assert.Equal("near", ranked[0].Candidate.ProviderId);
    }

    [Fact]
    public void OriginalTitle_CountsAsAMatch()
    {
        var candidates = new[]
        {
            new MetadataCandidate("1", "Translated Name", 2010, OriginalTitle: "Blue Tide"),
            new MetadataCandidate("2", "Other", 2010),
        };

        var ranked = CandidateRanker.Rank(candidates, "Blue Tide", 2010);

        Assert.Equal("1", ranked[0].Candidate.ProviderId);
        Assert.True(ranked[0].IsBestMatch);
    }

    [Fact]
    public void NothingScores_NoBestMatchIsMarked_AndOrderIsKept()
    {
        var candidates = new[]
        {
            new MetadataCandidate("1", "Alpha", null),
            new MetadataCandidate("2", "Beta", null),
        };

        var ranked = CandidateRanker.Rank(candidates, "Quiet Stone", null);

        Assert.Equal(new[] { "1", "2" }, ranked.Select(r => r.Candidate.ProviderId));
        Assert.All(ranked, r => Assert.False(r.IsBestMatch));
    }

    [Fact]
    public void Punctuation_IsIgnoredWhenComparingTitles()
    {
        var candidates = new[] { new MetadataCandidate("1", "Night-Market: Part One", 2020) };

        var ranked = CandidateRanker.Rank(candidates, "Night Market Part One", 2020);

        Assert.True(ranked[0].IsBestMatch);
    }
}
