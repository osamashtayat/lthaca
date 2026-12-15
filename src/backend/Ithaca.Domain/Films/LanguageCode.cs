using Ithaca.Domain.Errors;

namespace Ithaca.Domain.Films;

/// <summary>The one rule for a film language a person picks (mood "Language", quick filters): ISO 639-1, stored lowercase.</summary>
public static class LanguageCode
{
    public const int Length = 2;

    /// <summary>Trimmed and lowercase, or null when blank; anything but two ASCII letters breaks the rule on <paramref name="field"/>.</summary>
    public static string? Normalize(string? value, string field)
    {
        var code = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
        if (code is not null && (code.Length != Length || !code.All(char.IsAsciiLetterLower)))
        {
            throw new DomainException(ErrorCodes.Validation, "language must be a two-letter ISO 639-1 code.", field);
        }

        return code;
    }
}
