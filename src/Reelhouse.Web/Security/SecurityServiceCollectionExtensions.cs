using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Security;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Web.Security;

public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddReelhouseSecurity(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();

        services.AddIdentity<IdentityUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<ReelhouseDbContext>()
            .AddDefaultTokenProviders();

        // ADR 0003: plain HTTP on the LAN, so the Secure flag is off. HttpOnly and SameSite=Strict stay on.
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "Reelhouse.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.None;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.LoginPath = "/login";
            options.AccessDeniedPath = "/login";
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicies.Administrator, policy => policy.RequireRole(Roles.Administrator));

            // Default deny: any endpoint without explicit [AllowAnonymous] requires a signed-in user.
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });

        services.AddCascadingAuthenticationState();

        return services;
    }
}
