using Ithaca.Application.Auth;

namespace Ithaca.Api.Auth;

/// <summary>
/// Keeps an anonymous user alive (ADR-0039): on each of its requests, <see cref="AnonymousService.TouchAsync"/> moves its
/// last-seen time when it is a day old, so the purge deletes only users idle for 30 days. Other callers pass straight on.
/// </summary>
public sealed class AnonymousActivityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.User.IsAnonymousUser())
        {
            // Resolved only here: most requests aren't anonymous users' and need no database (e.g. /openapi).
            await context.RequestServices.GetRequiredService<AnonymousService>().TouchAsync(context.RequestAborted);
        }

        await next(context);
    }
}
