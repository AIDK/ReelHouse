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
                // The household chose short passwords that are easy to type on a phone or tablet: four characters,
                // no composition rules. Lockout after five wrong attempts stays on.
                options.Password.RequiredLength = 4;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<ReelhouseDbContext>()
            .AddDefaultTokenProviders();

        // Reset links work once and last one hour. A changed password or a newly issued link
        // ends older sessions within a minute instead of the default 30.
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));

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
