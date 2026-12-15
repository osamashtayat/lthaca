using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Common;

namespace Ithaca.Application.Seo;

/// <summary><c>Seo</c> section: the public site address used in the sitemap (ADR-0040 §6).</summary>
public sealed class SeoOptions : IConfigSection, IValidatableObject
{
    public static string SectionName => "Seo";

    /// <summary>The site's origin, e.g. <c>https://ithacamovies.com</c>: absolute, https, no path.</summary>
    [Required]
    public string SiteUrl { get; init; } = "https://ithacamovies.com";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Uri.TryCreate(SiteUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.AbsolutePath != "/")
        {
            yield return new ValidationResult("Seo:SiteUrl must be an absolute https origin with no path.", [nameof(SiteUrl)]);
        }
    }
}
