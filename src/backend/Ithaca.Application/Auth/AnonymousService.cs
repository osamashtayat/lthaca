using System.Diagnostics.CodeAnalysis;
using Ithaca.Application.Common;

namespace Ithaca.Application.Auth;

/// <summary>
/// Anonymous users (ADR-0039, api-contract.md §4): a visitor gets a <c>User</c> with no email or password so every solo
/// feature works without signing in. Contract stub (BE-30a); BE-30 builds it.
/// </summary>
public sealed class AnonymousService
{
    /// <summary>
    /// Signs the caller in as a new anonymous user when there is no session; a user or anonymous user gets their own
    /// <see cref="CurrentUserDto"/> back; a room guest gets <see cref="AuthErrors.GuestSession"/>.
    /// </summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = ContractStub.Justification)]
    public Task<Result<CurrentUserDto>> CreateAsync(CancellationToken ct) => ContractStub.Of<CurrentUserDto>();
}
