using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Artwork;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Network;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure;
using Reelhouse.Infrastructure.Logging;
using Reelhouse.Infrastructure.Network;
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

// Backup and restore run in the console and exit; restore must run before the database is opened.
if (BackupCommands.IsBackupCommand(args))
{
    return await BackupCommands.RunAsync(args, reelhouse, Console.In, Console.Out, TimeProvider.System);
}

if (!IPAddress.TryParse(reelhouse.BindAddress, out var configuredAddress))
{
    throw new InvalidOperationException($"{ReelhouseOptions.SectionName}:BindAddress must be an IP address.");
}

// The home network switch (Settings page) lives in network.json and is read before listening starts. When it is on,
// the server listens on every adapter; the checks below then refuse any client or Host name that is not private.
var homeNetworkSwitch = NetworkSettings.ReadHomeNetworkAccess(reelhouse.ResolveDataFolder());
var address = homeNetworkSwitch && IPAddress.IsLoopback(configuredAddress) ? IPAddress.Any : configuredAddress;
var listeningBeyondThisPc = !IPAddress.IsLoopback(address);
if (listeningBeyondThisPc)
{
    // The default AllowedHosts only names this PC. The private-name check below takes its place.
    builder.Configuration["AllowedHosts"] = "*";
}

builder.Services.AddSingleton(new HomeNetworkState(listeningBeyondThisPc, reelhouse.Port));

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.Listen(address, reelhouse.Port);

    // Forms and settings are small; nothing legitimate posts more than this.
    kestrel.Limits.MaxRequestBodySize = 1024 * 1024;
});

// Log files in the data folder, one per day, kept for two weeks. Resolved from the final options so tests use their own folder.
builder.Services.AddSingleton<ILoggerProvider>(provider => new RollingFileLoggerProvider(
    Path.Combine(provider.GetRequiredService<IOptions<ReelhouseOptions>>().Value.ResolveDataFolder(), "logs")));

builder.Services.AddReelhouseInfrastructure();
builder.Services.AddReelhouseSecurity();
// Lax instead of the default Strict: the form check still needs its token, and iPhone browsers have been seen to
// post the sign-in form without a Strict anti-forgery cookie, which the server answers with a bare 400.
builder.Services.AddAntiforgery(options => options.Cookie.SameSite = SameSiteMode.Lax);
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

// One line per page request (method, path without the query string, status, time, client address and, for phones and
// tablets, the browser name), so a problem seen on another device can be traced in the log. Streaming, pictures and
// the health check are left out because they are frequent and say nothing about a page failing.
var requestLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Reelhouse.Requests");
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    var quiet = path.StartsWith("/stream/", StringComparison.Ordinal) || path.StartsWith("/live/", StringComparison.Ordinal)
        || path.StartsWith("/artwork/", StringComparison.Ordinal) || path.StartsWith("/subtitles/", StringComparison.Ordinal)
        || path == "/health";
    if (quiet)
    {
        await next();
        return;
    }

    var clock = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        await next();
    }
    finally
    {
        var agent = context.Request.Headers.UserAgent.ToString();
        var device = agent.Contains("Mobile", StringComparison.OrdinalIgnoreCase) || agent.Contains("iPad", StringComparison.OrdinalIgnoreCase)
            ? agent[..Math.Min(agent.Length, 160)]
            : "-";
        // Form posts also log which Origin the browser sent (just scheme and host, never a token), because the
        // anti-forgery check compares it with the address that was used and a mismatch is a plain 400.
        var origin = HttpMethods.IsPost(context.Request.Method)
            ? context.Request.Headers.Origin.ToString() is { Length: > 0 } sent ? sent[..Math.Min(sent.Length, 100)] : "none"
            : "-";
        // Names of the cookies that came with a form post (never their values).
        var cookies = HttpMethods.IsPost(context.Request.Method) ? string.Join(',', context.Request.Cookies.Keys) : "-";
        requestLog.LogInformation(
            "{Method} {Path} {Status} {Elapsed}ms from {Client} {Device} origin {Origin} cookies {Cookies} signedIn {SignedIn}",
            context.Request.Method, path, context.Response.StatusCode, clock.ElapsedMilliseconds,
            context.Connection.RemoteIpAddress, device, origin, cookies.Length == 0 ? "none" : cookies,
            context.Items.TryGetValue("Reelhouse.SignedInBeforeLogin", out var before) ? before : context.User.Identity?.IsAuthenticated == true);
    }
});

if (listeningBeyondThisPc)
{
    // Only devices on a private network, and only by a private address or a plain machine name.
    app.Use(async (context, next) =>
    {
        if (!LanAccessRules.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!LanAccessRules.IsAllowedHost(context.Request.Host.Value))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await next();
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// Unknown URLs re-run to a branded page while keeping the 404 status code.
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

var sendContentSecurityPolicy = app.Services.GetRequiredService<IOptions<ReelhouseOptions>>().Value.SendContentSecurityPolicy;
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    if (context.Request.IsHttps)
    {
        // Browsers ignore this header on plain HTTP (the home network), and some phone browsers handle a page that
        // carries it badly, so it is only sent over HTTPS.
        context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
    }

    if (sendContentSecurityPolicy)
    {
        context.Response.Headers["Content-Security-Policy"] = PolicyFor(context.Request.Host.Value);
    }

    await next();
});

// Serves wwwroot and the Blazor framework script (_framework/blazor.web.js) in every environment.
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
// The sign-in form is checked against its own cookie and token only, never against who the browser seems to be
// signed in as. Otherwise a phone whose sign-in state changes between loading the form and sending it (or that
// still holds an old sign-in cookie) gets a bare, empty 400 and a blank page.
app.Use(async (context, next) =>
{
    if (context.Request.Path.Equals("/login", StringComparison.OrdinalIgnoreCase))
    {
        context.Items["Reelhouse.SignedInBeforeLogin"] = context.User.Identity?.IsAuthenticated == true;
        context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
    }

    await next();
});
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

// Episode stills, by the id of the stored episode details. The id is looked up; the file name never comes from the request.
app.MapGet("/artwork/episode/{episodeId:guid}/still", async (Guid episodeId, Reelhouse.Application.Metadata.EpisodeInfoService episodes, CancellationToken cancellationToken) =>
{
    var bytes = await episodes.GetStillAsync(episodeId, cancellationToken);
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

// Subtitles as WebVTT. The browser supplies a file id and a short track id (s0, e1, ...); the files and streams
// come from the library, never from the request, and anything that is not one of this file's tracks is a 404.
app.MapGet("/subtitles/{fileId:guid}/{trackId}.vtt", async (Guid fileId, string trackId, HttpContext http, Reelhouse.Application.Playback.Subtitles.SubtitleService subtitles, CancellationToken cancellationToken) =>
{
    var vtt = await subtitles.GetVttAsync(fileId, trackId, cancellationToken);
    if (vtt is null)
    {
        return Results.NotFound();
    }

    http.Response.Headers.CacheControl = "private, max-age=300";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.Text(vtt, "text/vtt", System.Text.Encoding.UTF8);
}).RequireAuthorization();

// Live streaming. A session id (random, made by the server) names a temporary folder of segments; segment names
// are strict numbers, so nothing from a request becomes part of a path.
app.MapGet("/live/{sessionId:guid}/index.m3u8", async (Guid sessionId, HttpContext http, Reelhouse.Application.Playback.Live.LiveStreamService live, CancellationToken cancellationToken) =>
{
    var playlist = await live.GetPlaylistAsync(sessionId, cancellationToken);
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

public partial class Program
{
    /// <summary>
    /// Everything is served by Reelhouse itself. Blob URLs are for the video player (media source and its worker),
    /// inline styles for the style attributes Blazor and the layout use; scripts must come from a file.
    /// </summary>
    internal const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
        "media-src 'self' blob:; connect-src 'self'; worker-src 'self' blob:; font-src 'self'; object-src 'none'; " +
        "base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>
    /// Safari and every iPhone browser (they all use its engine) do not count 'self' as covering a WebSocket, so the
    /// live page connection (Blazor) is blocked and the page stays white. Naming this server's own address for ws: and
    /// wss: fixes that without opening connections to any other host. The Host value is used only when it is a plain
    /// host name or address with an optional port.
    /// </summary>
    internal static string PolicyFor(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || !SafeHost().IsMatch(host))
        {
            return ContentSecurityPolicy;
        }

        return ContentSecurityPolicy.Replace("connect-src 'self';", $"connect-src 'self' ws://{host} wss://{host};", StringComparison.Ordinal);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9._-]+)(:[0-9]{1,5})?$")]
    private static partial System.Text.RegularExpressions.Regex SafeHost();
}
