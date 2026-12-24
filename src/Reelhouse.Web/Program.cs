using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Artwork;
using Reelhouse.Application.Configuration;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.Web.Commands;
using Reelhouse.Web.Components;
using Reelhouse.Web.Security;

var builder = WebApplication.CreateBuilder(args);

// Serve the Blazor framework script and package assets outside Development, from their real location.
builder.WebHost.UseStaticWebAssets();

// Options are validated at startup. A bad value stops the host with a clear message.
builder.Services
    .AddOptions<ReelhouseOptions>()
    .Bind(builder.Configuration.GetSection(ReelhouseOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<ReelhouseOptions>, ReelhouseOptionsValidator>();

// Listen only on the configured address and dedicated port.
var reelhouse = builder.Configuration.GetSection(ReelhouseOptions.SectionName).Get<ReelhouseOptions>() ?? new ReelhouseOptions();
builder.WebHost.ConfigureKestrel(kestrel =>
{
    if (!IPAddress.TryParse(reelhouse.BindAddress, out var address))
    {
        throw new InvalidOperationException($"{ReelhouseOptions.SectionName}:BindAddress must be an IP address.");
    }

    kestrel.Listen(address, reelhouse.Port);
});

builder.Services.AddReelhouseInfrastructure();
builder.Services.AddReelhouseSecurity();
builder.Services.AddAntiforgery();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

await app.Services.InitializeReelhouseDatabaseAsync();

// Local recovery command: runs in the console and exits without starting the web server.
if (args.Length > 0 && string.Equals(args[0], "reset-admin", StringComparison.OrdinalIgnoreCase))
{
    var exitCode = await ResetAdministratorCommand.RunAsync(app.Services);
    return exitCode;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// Unknown URLs re-run to a branded page while keeping the 404 status code.
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

// Serves wwwroot and the Blazor framework script (_framework/blazor.web.js) in every environment.
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapHealthChecks("/health").AllowAnonymous();

// Sign-out is a GET link. SameSite=Strict stops cross-site requests from carrying the cookie.
app.MapGet("/artwork/match/{matchId:guid}/{kind}", async (Guid matchId, string kind, ArtworkService artwork, CancellationToken cancellationToken) =>
{
    if (!Enum.TryParse<ArtworkKind>(kind, ignoreCase: true, out var parsed))
    {
        return Results.NotFound();
    }

    var bytes = await artwork.GetMatchArtAsync(matchId, parsed, cancellationToken);
    return bytes is null ? Results.NotFound() : Results.Bytes(bytes, "image/jpeg");
}).RequireAuthorization();

app.MapGet("/admin/artwork/candidate", async (string? path, ArtworkService artwork, CancellationToken cancellationToken) =>
{
    try
    {
        var bytes = await artwork.GetCandidatePosterAsync(path ?? string.Empty, cancellationToken);
        return bytes is null ? Results.NotFound() : Results.Bytes(bytes, "image/jpeg");
    }
    catch (ArtworkException)
    {
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    }
}).RequireAuthorization(AuthorizationPolicies.Administrator);

// Direct Play. The browser supplies only a file id; the path comes from the library and is re-checked
// against the library folder. Range requests make seeking work without loading the file into memory.
app.MapGet("/stream/{fileId:guid}", async (Guid fileId, HttpContext http, Reelhouse.Application.Playback.PlaybackService playback, CancellationToken cancellationToken) =>
{
    var source = await playback.ResolveSourceAsync(fileId, cancellationToken);
    if (source is null)
    {
        return Results.NotFound();
    }

    var info = new FileInfo(source.FullPath);
    if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "private, max-age=0, must-revalidate";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(source.FullPath, source.ContentType, enableRangeProcessing: true);
}).RequireAuthorization();

// The converted copy (video unchanged, sound as AAC). Only a finished copy for a current library file is
// served; the key is built from the file's own size and write time, never from the request.
app.MapGet("/stream/{fileId:guid}/converted", async (Guid fileId, HttpContext http, Reelhouse.Application.Playback.Conversion.AudioConversionService conversions, CancellationToken cancellationToken) =>
{
    var path = await conversions.OpenReadyAsync(fileId, cancellationToken);
    if (path is null)
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "private, max-age=0, must-revalidate";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(path, "video/mp4", enableRangeProcessing: true);
}).RequireAuthorization();

// Live streaming. A session id (random, made by the server) names a temporary folder of segments; segment names
// are strict numbers, so nothing from a request becomes part of a path.
app.MapGet("/live/{sessionId:guid}/index.m3u8", (Guid sessionId, HttpContext http, Reelhouse.Application.Playback.Live.LiveStreamService live) =>
{
    var playlist = live.GetPlaylist(sessionId);
    if (playlist is null)
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "no-store";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.Text(playlist, "application/vnd.apple.mpegurl");
}).RequireAuthorization();

app.MapGet("/live/{sessionId:guid}/{name}", async (Guid sessionId, string name, HttpContext http, Reelhouse.Application.Playback.Live.LiveStreamService live, CancellationToken cancellationToken) =>
{
    if (!Reelhouse.Application.Playback.Live.LivePlan.TryParseSegmentName(name, out var index))
    {
        return Results.NotFound();
    }

    var path = await live.GetSegmentPathAsync(sessionId, index, cancellationToken);
    if (path is null)
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "no-store";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(path, "video/mp2t");
}).RequireAuthorization();

app.MapGet("/account/logout", async (SignInManager<IdentityUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.Redirect("/login");
}).AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

return 0;

// Exposed for integration tests.
public partial class Program { }
