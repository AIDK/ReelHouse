using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Artwork;

/// <summary>
/// Draws an atmospheric stand-in background for a title with no artwork of its own: a hazy dusk sky, a dark skyline
/// and a few lit windows. It carries no title or lettering, so it can never be mistaken for a real poster. The same
/// seed always gives the same picture, which is what lets the result be cached on disk.
/// </summary>
public static class FallbackArtwork
{
    private const int Width = 1280;
    private const int Height = 720;

    /// <summary>The cache file name for a seed: "g", 32 hex digits of its hash, and ".svg".</summary>
    public static string FileName(Guid seed, ArtworkKind kind) =>
        "g" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed:N}:{kind}")))[..32].ToLowerInvariant() + ".svg";

    public static bool IsValidFileName(string? fileName) =>
        fileName is { Length: 37 } && fileName[0] == 'g' && fileName.EndsWith(".svg", StringComparison.Ordinal)
        && fileName.AsSpan(1, 32).ToString().All(char.IsAsciiHexDigitLower);

    public static byte[] Render(Guid seed)
    {
        var hash = SHA256.HashData(seed.ToByteArray());
        var rng = new Random(BitConverter.ToInt32(hash, 0));

        // One of three moods, all from the 2049 palette: amber dusk, cold cyan haze, or a mix.
        var hazes = new[] { ("#F28C45", "#36C7C9"), ("#36C7C9", "#F28C45"), ("#F28C45", "#252E38") };
        var (primary, secondary) = hazes[rng.Next(hazes.Length)];
        var horizon = 330 + rng.Next(-30, 60);
        var glowX = rng.Next(250, Width - 250);

        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {Width} {Height}\" preserveAspectRatio=\"xMidYMid slice\">");
        svg.Append("<defs>");
        svg.Append(CultureInfo.InvariantCulture, $"<linearGradient id=\"sky\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#090B0F\"/><stop offset=\"0.62\" stop-color=\"#151A21\"/><stop offset=\"1\" stop-color=\"{primary}\" stop-opacity=\"0.55\"/></linearGradient>");
        svg.Append(CultureInfo.InvariantCulture, $"<radialGradient id=\"glow\" cx=\"{glowX}\" cy=\"{horizon}\" r=\"{Width * 0.55:0}\" gradientUnits=\"userSpaceOnUse\"><stop offset=\"0\" stop-color=\"{primary}\" stop-opacity=\"0.55\"/><stop offset=\"0.5\" stop-color=\"{secondary}\" stop-opacity=\"0.14\"/><stop offset=\"1\" stop-color=\"#090B0F\" stop-opacity=\"0\"/></radialGradient>");
        svg.Append("<linearGradient id=\"fog\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#090B0F\" stop-opacity=\"0\"/><stop offset=\"1\" stop-color=\"#090B0F\" stop-opacity=\"0.9\"/></linearGradient>");
        svg.Append("</defs>");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{Width}\" height=\"{Height}\" fill=\"url(#sky)\"/>");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{Width}\" height=\"{Height}\" fill=\"url(#glow)\"/>");

        // Two skyline layers: a pale far one and a near one, with a few lit windows on the near layer.
        AppendSkyline(svg, rng, horizon + 40, 70, 150, "#1B222B", 0.9, litWindows: false, secondary);
        AppendSkyline(svg, rng, horizon + 130, 90, 260, "#0C0F14", 1.0, litWindows: true, primary);

        svg.Append(CultureInfo.InvariantCulture, $"<rect y=\"{horizon}\" width=\"{Width}\" height=\"{Height - horizon}\" fill=\"url(#fog)\"/>");
        svg.Append("</svg>");
        return Encoding.UTF8.GetBytes(svg.ToString());
    }

    private static void AppendSkyline(StringBuilder svg, Random rng, int baseline, int minHeight, int maxHeight, string fill, double opacity, bool litWindows, string windowColor)
    {
        var x = -20;
        while (x < Width)
        {
            var w = rng.Next(40, 130);
            var h = rng.Next(minHeight, maxHeight);
            var y = baseline - h;
            svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{x}\" y=\"{y}\" width=\"{w}\" height=\"{Height - y}\" fill=\"{fill}\" opacity=\"{opacity:0.0}\"/>");
            if (rng.Next(5) == 0)
            {
                svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{x + w / 2 - 1}\" y=\"{y - 40}\" width=\"2\" height=\"40\" fill=\"{fill}\"/>");
            }

            if (litWindows)
            {
                var count = rng.Next(0, 6);
                for (var i = 0; i < count; i++)
                {
                    var wx = x + 8 + rng.Next(Math.Max(1, w - 24));
                    var wy = y + 10 + rng.Next(Math.Max(1, h - 20));
                    svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{wx}\" y=\"{wy}\" width=\"6\" height=\"3\" fill=\"{windowColor}\" opacity=\"{0.35 + rng.NextDouble() * 0.5:0.00}\"/>");
                }
            }

            x += w + rng.Next(0, 6);
        }
    }
}
