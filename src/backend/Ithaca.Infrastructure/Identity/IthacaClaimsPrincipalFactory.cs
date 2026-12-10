using System.Security.Claims;
using Ithaca.Application.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Ithaca.Infrastructure.Identity;

/// <summary>
/// Identity's principal for a user, plus <see cref="ActorClaims.AnonymousKind"/> on an anonymous user (ADR-0039). Built
/// here, not at sign-in, because the security-stamp check (every request, ADR-0027) rebuilds the principal through it.
/// </summary>
internal sealed class IthacaClaimsPrincipalFactory(UserManager<ApplicationUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsAnonymous)
        {
            identity.AddClaim(new Claim(ActorClaims.Kind, ActorClaims.AnonymousKind));
        }

        return identity;
    }
}
