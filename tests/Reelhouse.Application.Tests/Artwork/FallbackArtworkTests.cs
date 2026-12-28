using System.Text;
using Xunit;
using Reelhouse.Application.Artwork;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Tests.Artwork;

public class FallbackArtworkTests
{
    [Fact]
    public void The_same_seed_draws_the_same_picture()
    {
        var seed = Guid.NewGuid();
        Assert.Equal(FallbackArtwork.Render(seed), FallbackArtwork.Render(seed));
    }

    [Fact]
    public void Different_seeds_draw_different_pictures()
    {
        Assert.NotEqual(FallbackArtwork.Render(Guid.NewGuid()), FallbackArtwork.Render(Guid.NewGuid()));
    }

    [Fact]
    public void The_picture_is_an_svg_with_no_lettering()
    {
        var svg = Encoding.UTF8.GetString(FallbackArtwork.Render(Guid.NewGuid()));
        Assert.StartsWith("<svg", svg);
        Assert.DoesNotContain("<text", svg);
        Assert.DoesNotContain("<script", svg);
    }

    [Fact]
    public void File_names_are_generated_and_validated()
    {
        var name = FallbackArtwork.FileName(Guid.NewGuid(), ArtworkKind.Backdrop);
        Assert.True(FallbackArtwork.IsValidFileName(name));
        Assert.False(FallbackArtwork.IsValidFileName("../" + name));
        Assert.False(FallbackArtwork.IsValidFileName("gabc.svg"));
        Assert.False(FallbackArtwork.IsValidFileName(null));
    }
}
