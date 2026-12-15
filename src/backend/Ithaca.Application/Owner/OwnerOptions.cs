using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Common;

namespace Ithaca.Application.Owner;

/// <summary>
/// <c>Owner</c> section: the owner's metrics page (ADR-0046). <see cref="MetricsKey"/> is a secret: set it in <c>.env</c>
/// (<c>Owner__MetricsKey</c>) or user-secrets, never in appsettings. Empty turns the page off (every request answers 404).
/// </summary>
public sealed class OwnerOptions : IConfigSection, IValidatableObject
{
    public const int MinKeyLength = 32;

    public static string SectionName => "Owner";

    /// <summary>The key the owner's page sends in <c>X-Owner-Key</c>. Empty, or at least <see cref="MinKeyLength"/> characters.</summary>
    public string MetricsKey { get; init; } = string.Empty;

    /// <summary>The IANA time zone days are cut in, e.g. <c>Asia/Amman</c>.</summary>
    [Required]
    public string TimeZone { get; init; } = "Asia/Amman";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MetricsKey.Length is > 0 and < MinKeyLength)
        {
            yield return new ValidationResult($"Owner:MetricsKey must be empty or at least {MinKeyLength} characters.", [nameof(MetricsKey)]);
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out _))
        {
            yield return new ValidationResult($"Owner:TimeZone '{TimeZone}' is not a known time zone.", [nameof(TimeZone)]);
        }
    }
}
