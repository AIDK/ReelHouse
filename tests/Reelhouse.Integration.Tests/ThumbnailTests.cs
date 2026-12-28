using System.Drawing;
using System.Drawing.Imaging;
using Reelhouse.Infrastructure.Artwork;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class ThumbnailTests
{
    [Fact]
    public void MakeJpeg_ResizesToTheRequestedWidthAndKeepsTheShape()
    {
        // A generated picture, so no real artwork is needed in the repository.
        using var source = new Bitmap(600, 900, PixelFormat.Format24bppRgb);
        using var png = new MemoryStream();
        source.Save(png, ImageFormat.Png);

        var thumbnail = new SystemDrawingThumbnailMaker().MakeJpeg(png.ToArray(), 300);

        using var result = Image.FromStream(new MemoryStream(thumbnail));
        Assert.Equal(300, result.Width);
        Assert.Equal(450, result.Height);
        Assert.Equal(ImageFormat.Jpeg.Guid, result.RawFormat.Guid);
    }

    [Fact]
    public void MakeJpeg_NeverEnlargesASmallerPicture()
    {
        using var source = new Bitmap(400, 200, PixelFormat.Format24bppRgb);
        using var png = new MemoryStream();
        source.Save(png, ImageFormat.Png);

        var thumbnail = new SystemDrawingThumbnailMaker().MakeJpeg(png.ToArray(), 2560);

        using var result = Image.FromStream(new MemoryStream(thumbnail));
        Assert.Equal(400, result.Width);
        Assert.Equal(200, result.Height);
    }

    [Fact]
    public void MakeJpeg_RefusesBytesThatAreNotAPicture()
    {
        Assert.Throws<Reelhouse.Application.Artwork.ArtworkException>(() =>
            new SystemDrawingThumbnailMaker().MakeJpeg(new byte[] { 1, 2, 3, 4 }, 300));
    }
}
