using Ithaca.Application.Auth;
using Ithaca.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity for users (ADR-0012, ADR-0023): email + password, lockout after 5 failures for 15 minutes,
/// no roles. Identity owns the cookie scheme; how the cookie behaves (flags, lifetime, 401s) is the Api's (AuthSetup).
/// Also persists the ASP.NET Core Data Protection key ring to PostgreSQL (issue #64, ADR-0030) so session cookies,
/// antiforgery tokens and password-reset links survive container restarts and deploys.
/// </summary>
internal static class IdentitySetup
{
    public const string DataProtectionApplicationName = "Ithaca";
    public const int MaxFailedSignIns = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static IServiceCollection AddIthacaIdentity(this IServiceCollection services)
    {
        services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<AppDbContext>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // Complexity rules match PasswordPolicy (8-128, upper, lower, digit, special).
                options.Password.RequiredLength = RegisterRequest.PasswordMinLength;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.MaxFailedAccessAttempts = MaxFailedSignIns;
                options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddClaimsPrincipalFactory<IthacaClaimsPrincipalFactory>()
            .AddSignInManager()
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddSingleton<PasswordResetTokens>();
        services.AddSingleton<EmailVerificationTokens>();
        services.AddScoped<ISessionManager, IdentitySessionManager>();
        return services;
    }
}
