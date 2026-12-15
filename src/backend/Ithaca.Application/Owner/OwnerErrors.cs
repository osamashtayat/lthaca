using Ithaca.Application.Common;
using Ithaca.Domain.Errors;

namespace Ithaca.Application.Owner;

/// <summary>The owner feature's errors, defined once.</summary>
public static class OwnerErrors
{
    /// <summary>
    /// A missing or wrong key, or no key configured: the generic 404 every unknown address gets, so nobody can tell the
    /// page exists (ADR-0046).
    /// </summary>
    public static readonly Error Hidden = Error.NotFound(ErrorCodes.NotFound);
}
