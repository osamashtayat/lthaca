using Ithaca.Application.Auth;

namespace Ithaca.Api.Auth;

/// <summary>
/// Keeps an anonymous user alive (ADR-0039): on each of its requests, <see cref="AnonymousService.TouchAsync"/> moves its
/// last-seen time when it is a day old, so the purge deletes only users idle for 30 days. Other callers pass straight on.
/// </summary>
public sealed class AnonymousActivityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AnonymousService anonymous)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(anonymous);
        if (context.User.IsAnonymousUser())
        {
            await anonymous.TouchAsync(context.RequestAborted);
        }

        await next(context);
    }
}
