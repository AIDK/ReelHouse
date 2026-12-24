using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Direct Play over HTTP: authorisation, Range support and safe file lookup, with an invented file.</summary>
public sealed class StreamingTests : IDisposable
{
    private const int FileLength = 10_000;

    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"));
    private readonly string _mediaFolder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"), "media");
    private readonly byte[] _bytes = Enumerable.Range(0, FileLength).Select(i => (byte)(i % 251)).ToArray();

    public void Dispose()
    {
        foreach (var folder in new[] { _dataFolder, Path.GetDirectoryName(_mediaFolder)! })
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (IOException)
            {
                // Best effort.
            }
        }
    }

    private async Task<(ReelhouseWebFactory Factory, Guid FileId)> StartAsync(bool outsideTheLibrary = false, bool markMissing = false)
    {
        var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        Directory.CreateDirectory(_mediaFolder);
        var path = Path.Combine(outsideTheLibrary ? Path.GetDirectoryName(_mediaFolder)! : _mediaFolder, "Copper Harbor (2019).mp4");
        await File.WriteAllBytesAsync(path, _bytes);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReelhouseDbContext>();
        var library = MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, _mediaFolder, Now);
        db.MediaLibraries.Add(library);
        var file = MediaFile.Discover(Guid.NewGuid(), library.Id, path, FileLength, Now, Now);
        if (markMissing)
        {
            file.MarkMissing();
        }

        db.MediaFiles.Add(file);
        await db.SaveChangesAsync();
        return (factory, file.Id);
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id, string? range = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/stream/{id}");
        if (range is not null)
        {
            request.Headers.TryAddWithoutValidation("Range", range);
        }

        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    }

    [Fact]
    public async Task Anonymous_IsNotServedTheFile()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await GetAsync(client, id);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task SignedIn_WholeFile_IsServedWithRangeSupport()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await GetAsync(client, id);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("video/mp4", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("bytes", response.Headers.AcceptRanges);
        Assert.Equal(_bytes, body);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
    }

    [Fact]
    public async Task Range_Middle_ReturnsPartialContent()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await GetAsync(client, id, "bytes=100-199");
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(new ContentRangeHeaderValue(100, 199, FileLength), response.Content.Headers.ContentRange);
        Assert.Equal(_bytes[100..200], body);
    }

    [Fact]
    public async Task Range_FromTheEnd_AndOpenEnded_Work()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var suffix = await GetAsync(client, id, "bytes=-50");
        var suffixBody = await suffix.Content.ReadAsByteArrayAsync();
        var openEnded = await GetAsync(client, id, "bytes=9990-");
        var openBody = await openEnded.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.PartialContent, suffix.StatusCode);
        Assert.Equal(_bytes[^50..], suffixBody);
        Assert.Equal(HttpStatusCode.PartialContent, openEnded.StatusCode);
        Assert.Equal(_bytes[9990..], openBody);
    }

    [Fact]
    public async Task Range_PastTheEnd_IsRefused()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await GetAsync(client, id, "bytes=20000-30000");

        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, response.StatusCode);
    }

    [Fact]
    public async Task UnknownMissingAndOutsideFiles_AreNotFound()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, id)).StatusCode);
    }

    [Fact]
    public async Task AMissingFile_IsNotFound()
    {
        var (factory, id) = await StartAsync(markMissing: true);
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, id)).StatusCode);
    }

    [Fact]
    public async Task AFileOutsideTheLibraryFolder_IsNotFound()
    {
        var (factory, id) = await StartAsync(outsideTheLibrary: true);
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, id)).StatusCode);
    }

    [Fact]
    public async Task ConvertedCopy_IsServedOnlyWhenItExists_WithRangeSupport_AndOnlyToSignedInUsers()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync($"/stream/{id}/converted")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stream/{id}/converted")).StatusCode);

        var key = Reelhouse.Application.Playback.Conversion.ConversionRules.KeyFor(id, FileLength, Now);
        var cacheFolder = Path.Combine(_dataFolder, "audio-cache");
        Directory.CreateDirectory(cacheFolder);
        var copy = Enumerable.Range(0, 2000).Select(i => (byte)(i % 199)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(cacheFolder, key + ".mp4"), copy);

        var whole = await client.GetAsync($"/stream/{id}/converted");
        var request = new HttpRequestMessage(HttpMethod.Get, $"/stream/{id}/converted");
        request.Headers.TryAddWithoutValidation("Range", "bytes=10-19");
        var part = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal("video/mp4", whole.Content.Headers.ContentType!.MediaType);
        Assert.Equal(copy, await whole.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(copy[10..20], await part.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stream/{Guid.NewGuid()}/converted")).StatusCode);
    }

    [Fact]
    public async Task LiveEndpoints_RequireSignIn_AndRefuseUnknownSessionsAndBadNames()
    {
        var (factory, _) = await StartAsync();
        await using var __ = factory;
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);
        var session = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync($"/live/{session}/index.m3u8")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync($"/live/{session}/seg-00000.ts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/live/{session}/index.m3u8")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/live/{session}/seg-00000.ts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/live/{session}/..%2Fsecret.ts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/live/{session}/seg-1.ts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/live/{session}/job-0.m3u8")).StatusCode);
    }

    [Fact]
    public async Task WatchPage_ForAFileTheBrowserMustCheck_ShowsNoPlayerUntilTheBrowserAnswers()
    {
        var (factory, id) = await StartAsync();
        await using var __ = factory;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReelhouseDbContext>();
            var file = await db.MediaFiles.FindAsync(id);
            file!.ApplyProbe(new ProbeResult("matroska,webm", 60, "hevc", 1, 0, "aac"), Now);
            await db.SaveChangesAsync();
        }

        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var html = await (await client.GetAsync($"/watch/{id}")).Content.ReadAsStringAsync();

        Assert.Contains("Checking what this browser can play", html);
        Assert.DoesNotContain($"src=\"/stream/{id}\"", html);
        Assert.DoesNotContain(_mediaFolder, html);
    }

    [Fact]
    public async Task WatchPage_ShowsThePlayer_WithoutAnyFilePath()
    {
        var (factory, id) = await StartAsync();
        await using var _ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await client.GetAsync($"/watch/{id}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"src=\"/stream/{id}\"", html);
        Assert.Contains("Copper Harbor", html);
        Assert.DoesNotContain(_mediaFolder, html);
        Assert.DoesNotContain(".mp4", html);
    }

    [Fact]
    public void WatchPage_IsRoutableByTheInteractiveRouter()
    {
        // The whole app renders through an interactive Routes component. A page marked
        // ExcludeFromInteractiveRouting is prerendered correctly but then shows "Page not found"
        // as soon as the browser's circuit connects, which destroys the video player.
        var attributes = typeof(Reelhouse.Web.Components.Pages.Watch)
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.ExcludeFromInteractiveRoutingAttribute), inherit: true);

        Assert.Empty(attributes);
    }

    [Fact]
    public async Task WatchPage_ForAnUnknownFile_IsNotFound()
    {
        var (factory, _) = await StartAsync();
        await using var __ = factory;
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await client.GetAsync($"/watch/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
