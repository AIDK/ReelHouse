using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class GenreListTests
{
    [Fact]
    public void ToStored_CleansDeduplicatesAndWrapsNames()
    {
        Assert.Equal("|Drama|Comedy|", GenreList.ToStored(new[] { " Drama ", "drama", "Com|edy", "", "  " }));
        Assert.Null(GenreList.ToStored(null));
        Assert.Null(GenreList.ToStored(Array.Empty<string>()));
    }

    [Fact]
    public void ToStored_CapsTheNumberAndLengthOfNames()
    {
        var many = Enumerable.Range(1, 30).Select(i => "Genre" + i);
        Assert.Equal(GenreList.MaxGenres, GenreList.Split(GenreList.ToStored(many)).Count);
        Assert.Equal(GenreList.MaxNameLength, GenreList.CleanName(new string('x', 200))!.Length);
    }

    [Fact]
    public void Split_ReadsTheStoredForm()
    {
        Assert.Equal(new[] { "Drama", "Comedy" }, GenreList.Split("|Drama|Comedy|"));
        Assert.Empty(GenreList.Split(null));
        Assert.Empty(GenreList.Split(GenreList.NoneStored));
    }

    [Fact]
    public void SetGenres_NullKeepsTheOldOnes_AndEmptyRecordsNone()
    {
        var match = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "a", "tmdb", "1", "A", 2020, null, DateTime.UtcNow);
        match.SetGenres(new[] { "Drama" });
        match.SetGenres(null);
        Assert.Equal("|Drama|", match.Genres);

        match.SetGenres(Array.Empty<string>());
        Assert.Equal(GenreList.NoneStored, match.Genres);
    }
}
