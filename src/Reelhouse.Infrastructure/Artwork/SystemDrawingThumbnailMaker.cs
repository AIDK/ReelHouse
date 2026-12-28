using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Reelhouse.Application.Artwork;

namespace Reelhouse.Infrastructure.Artwork;

/// <summary>Resizes pictures to JPEG with System.Drawing. Windows only, which is the only platform Reelhouse targets.</summary>
[SupportedOSPlatform("windows")]
public sealed class SystemDrawingThumbnailMaker : IThumbnailMaker
{
    private const int MaxSide = 8000;
    private const long JpegQuality = 85L;

    public byte[] MakeJpeg(byte[] image, int width)
    {
        if (width <= 0 || width > 3000)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        try
        {
            using var input = new MemoryStream(image);
            using var source = Image.FromStream(input, useEmbeddedColorManagement: false, validateImageData: true);
            if (source.Width <= 0 || source.Height <= 0 || source.Width > MaxSide || source.Height > MaxSide)
            {
                throw new ArtworkException("The picture is too large to make a thumbnail from.");
            }

            // Never enlarge: a picture smaller than the requested width keeps its own size.
            width = Math.Min(width, source.Width);
            var height = Math.Max(1, (int)Math.Round(source.Height * (double)width / source.Width));
            using var target = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(target))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, width, height);
            }

            using var output = new MemoryStream();
            var encoder = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);
            target.Save(output, encoder, parameters);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException or InvalidOperationException)
        {
            throw new ArtworkException("The picture could not be read, so no thumbnail was made.");
        }
    }
}
