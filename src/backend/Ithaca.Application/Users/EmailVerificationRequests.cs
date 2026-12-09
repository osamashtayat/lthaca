using System.ComponentModel.DataAnnotations;

namespace Ithaca.Application.Users;

/// <summary><c>POST /api/auth/verify-email</c> (api-contract.md §4): the opaque token from the emailed verification link.</summary>
public sealed record VerifyEmailRequest(
    [Required, MaxLength(VerifyEmailRequest.TokenMaxLength)] string Token)
{
    public const int TokenMaxLength = 1024;
}
