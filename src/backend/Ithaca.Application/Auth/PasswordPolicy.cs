using System.ComponentModel.DataAnnotations;

namespace Ithaca.Application.Auth;

/// <summary>
/// Password complexity rules for new passwords (registration, password reset and password change). Matches ASP.NET Core
/// Identity's <c>PasswordValidator</c> ASCII character checks so client, model validation and Identity agree.
/// Existing passwords (sign-in, account deletion) are never checked against this policy so legacy accounts keep working.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    public const string LengthMessage = "Use 8 to 128 characters.";
    public const string UppercaseMessage = "Include at least one uppercase letter.";
    public const string LowercaseMessage = "Include at least one lowercase letter.";
    public const string DigitMessage = "Include at least one number.";
    public const string SpecialMessage = "Include at least one special character.";

    /// <summary>Returns one validation error per unmet requirement so the caller sees every rule still missing.</summary>
    public static IReadOnlyList<string> GetViolations(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var errors = new List<string>(5);

        if (password.Length is < MinLength or > MaxLength)
        {
            errors.Add(LengthMessage);
        }

        var hasUpper = false;
        var hasLower = false;
        var hasDigit = false;
        var hasSpecial = false;

        foreach (var c in password)
        {
            if (char.IsAsciiLetterUpper(c))
            {
                hasUpper = true;
            }
            else if (char.IsAsciiLetterLower(c))
            {
                hasLower = true;
            }
            else if (char.IsAsciiDigit(c))
            {
                hasDigit = true;
            }
            else
            {
                hasSpecial = true;
            }
        }

        if (!hasUpper)
        {
            errors.Add(UppercaseMessage);
        }

        if (!hasLower)
        {
            errors.Add(LowercaseMessage);
        }

        if (!hasDigit)
        {
            errors.Add(DigitMessage);
        }

        if (!hasSpecial)
        {
            errors.Add(SpecialMessage);
        }

        return errors;
    }

    public static IEnumerable<ValidationResult> Validate(string? password, string fieldName)
    {
        if (string.IsNullOrEmpty(password))
        {
            yield break; // [Required] reports empty/missing values.
        }

        foreach (var message in GetViolations(password))
        {
            yield return new ValidationResult(message, [fieldName]);
        }
    }
}
