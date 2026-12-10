using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Auth;

namespace Ithaca.Application.Users;

/// <summary><c>POST /api/auth/forgot-password</c> (api-contract.md §4): where to send a reset link, if it has an account.</summary>
public sealed record ForgotPasswordRequest(
    [Required, EmailAddress, MaxLength(RegisterRequest.EmailMaxLength)] string Email);

/// <summary>
/// <c>POST /api/auth/reset-password</c> (api-contract.md §4): the opaque token from the emailed link and the new password,
/// which follows <see cref="PasswordPolicy"/>.
/// </summary>
public sealed record ResetPasswordRequest(
    [Required, MaxLength(ResetPasswordRequest.TokenMaxLength)] string Token,
    [Required, MaxLength(RegisterRequest.PasswordMaxLength)] string NewPassword) : IValidatableObject
{
    public const int TokenMaxLength = 1024;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        PasswordPolicy.Validate(NewPassword, "newPassword");
}
