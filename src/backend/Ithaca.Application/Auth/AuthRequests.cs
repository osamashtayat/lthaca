using System.ComponentModel.DataAnnotations;

namespace Ithaca.Application.Auth;

/// <summary><c>POST /api/auth/register</c> (api-contract.md §4).</summary>
public sealed record RegisterRequest(
    [Required, EmailAddress, MaxLength(RegisterRequest.EmailMaxLength)] string Email,
    [Required, MaxLength(RegisterRequest.PasswordMaxLength)] string Password,
    [Required, StringLength(RegisterRequest.DisplayNameMaxLength, MinimumLength = 1)] string DisplayName) : IValidatableObject
{
    public const int EmailMaxLength = 256;
    public const int PasswordMinLength = PasswordPolicy.MinLength;
    public const int PasswordMaxLength = PasswordPolicy.MaxLength;
    public const int DisplayNameMaxLength = 40;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        PasswordPolicy.Validate(Password, "password");
}

/// <summary><c>POST /api/auth/sign-in</c> (api-contract.md §4).</summary>
public sealed record SignInRequest(
    [Required, MaxLength(RegisterRequest.EmailMaxLength)] string Email,
    [Required, MaxLength(RegisterRequest.PasswordMaxLength)] string Password);
