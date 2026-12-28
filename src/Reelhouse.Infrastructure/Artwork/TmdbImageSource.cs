using System.Net;
using Reelhouse.Application.Artwork;

namespace Reelhouse.Infrastructure.Artwork;

/// <summary>
/// Downloads pictures from TMDB's image host only, over HTTPS, without following redirects.
/// Refuses anything that is not a JPEG or PNG, or that is larger than 12 MB.
/// </summary>
public sealed class TmdbImageSource(HttpClient http) : IImageSource
{
    public const long MaxBytes = 12 * 1024 * 1024;

    private static readonly string[] AllowedTypes = ["image/jpeg", "image/png"];

    public async Task<DownloadedImage?> DownloadAsync(string providerPath, string size, CancellationToken cancellationToken)
    {
        // The path has already been checked by ArtworkPaths; the size comes from a fixed list.
        using var response = await SendAsync($"t/p/{size}{providerPath}", cancellationToken);
        if (response is null)
        {
            return null;
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is null || !AllowedTypes.Contains(contentType))
        {
            throw new ArtworkException("TMDB sent a picture in a format Reelhouse does not read.");
        }

        if (response.Content.Headers.ContentLength is long declared && declared > MaxBytes)
        {
            throw new ArtworkException("The picture from TMDB is too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var copied = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(copied, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                throw new ArtworkException("The picture from TMDB is too large.");
            }

            buffer.Write(copied, 0, read);
        }

        return new DownloadedImage(buffer.ToArray(), contentType);
    }

    private async Task<HttpResponseMessage?> SendAsync(string relativePath, CancellationToken cancellationToken)
    {
        try
        {
            var response = await http.GetAsync(relativePath, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                response.Dispose();
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw new ArtworkException($"TMDB answered with status {(int)response.StatusCode} for a picture.");
            }

            return response;
        }
        catch (HttpRequestException)
        {
            throw new ArtworkException("TMDB pictures could not be reached. Check the connection and try again.");
        }
    }
}
