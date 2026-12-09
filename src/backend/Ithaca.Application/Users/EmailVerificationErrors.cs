using Ithaca.Application.Common;
using Ithaca.Domain.Errors;

namespace Ithaca.Application.Users;

/// <summary>Email verification errors (api-contract.md §4).</summary>
public static class EmailVerificationErrors
{
    /// <summary>Malformed, unknown, expired or mismatched token — never saying which.</summary>
    public static readonly Error InvalidToken = new(
        ErrorCodes.AuthInvalidVerificationToken,
        "That verification link is not valid or has expired.");
}
