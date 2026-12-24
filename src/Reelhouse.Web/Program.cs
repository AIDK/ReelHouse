using System.Net;
using Reelhouse.Application.Configuration;
using Reelhouse.Infrastructure;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.Web.Components;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddAntiforgery();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

await app.Services.InitializeReelhouseDatabaseAsync();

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

app.UseStaticFiles();
app.UseAntiforgery();

app.MapHealthChecks("/health");

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

// Exposed for integration tests.
public partial class Program { }
