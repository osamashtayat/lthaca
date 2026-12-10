using Ithaca.Application.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Ithaca.Api.Auth;

/// <summary>
/// How the session cookie behaves, antiforgery, and the authorization policies (ADR-0012, ADR-0023). Identity
/// (Infrastructure) registers the scheme; the Api decides its flags, lifetime and that an API never redirects.
/// </summary>
public static class AuthSetup
{
    public const string SessionCookieName = "ithaca_session";
    public const string AntiforgeryCookieName = "ithaca_af";
    public const string XsrfHeaderName = "X-XSRF-TOKEN";

    /// <summary>Readable by the SPA, which echoes it in <see cref="XsrfHeaderName"/> on every unsafe request.</summary>
    public const string XsrfTokenCookieName = "XSRF-TOKEN";

    /// <summary>
    /// Sliding: every visit renews it, so phone users rarely sign in again (owner's choice, ADR-0023). The purge of
    /// anonymous users (ADR-0039) counts from the same number.
    /// </summary>
    public static readonly TimeSpan SessionLifetime = AnonymousUsers.IdleLifetime;

    public static IServiceCollection AddIthacaAuth(this IServiceCollection services, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        // Secure in Production; Development runs plain HTTP (ADR-0009), where a Secure cookie would never come back.
        var secure = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

        // PostConfigure: Identity sets the cookie's Events when its own configuration runs.
        services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options =>
        {
            options.Cookie.Name = SessionCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secure;
            options.Cookie.Path = "/";
            options.ExpireTimeSpan = SessionLifetime;
            options.SlidingExpiration = true;
            // An API never redirects to a login page: status-code pages turn these into ProblemDetails.
            options.Events.OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden);
            // Users: Identity re-checks the security stamp periodically. Guests have no Identity account to check against.
            options.Events.OnValidatePrincipal = context =>
                context.Principal.IsGuest()
                    ? Task.CompletedTask
                    : SecurityStampValidator.ValidatePrincipalAsync(context);
        });

        // The security stamp is checked on every user request (Identity's default is every 30 minutes): a password change
        // ends the user's other sessions at once and a deleted account's sessions stop working (api-contract.md §14, ADR-0027).
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        services.AddAntiforgery(options =>
        {
            options.HeaderName = XsrfHeaderName;
            options.Cookie.Name = AntiforgeryCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secure;
            options.Cookie.Path = "/";
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.User, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !context.User.IsGuest()))
            .AddPolicy(AuthPolicies.Account, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !context.User.IsGuest() && !context.User.IsAnonymousUser()));
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, GuestAwareAuthorizationResultHandler>();

        services.AddHttpContextAccessor();
        services.AddScoped<HubCallerPrincipal>();
        services.AddScoped<ICurrentActor, HttpCurrentActor>();
        return services;
    }

    private static Task SetStatus(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}

/// <summary>Authorization policy names, for <c>[Authorize(Policy = …)]</c>.</summary>
public static class AuthPolicies
{
    /// <summary>
    /// A signed-in <c>User</c> or an anonymous user (ADR-0039). Callers without a session and guests get 401
    /// <c>auth.unauthenticated</c>.
    /// </summary>
    public const string User = "user";

    /// <summary>A signed-in account only (profile, creating a room, resend-verification): anonymous users get 401 too.</summary>
    public const string Account = "account";
}
