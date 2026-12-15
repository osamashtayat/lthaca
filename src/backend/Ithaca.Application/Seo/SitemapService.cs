using System.Globalization;
using System.Xml.Linq;
using Ithaca.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Seo;

/// <summary>
/// The sitemap (ADR-0040 §6): the public static pages and a page per available film, so search engines find every film.
/// Private screens are never listed (they answer <c>X-Robots-Tag: noindex</c>, ADR-0040 §5).
/// </summary>
public sealed class SitemapService(IAppDbContext db, IOptions<SeoOptions> options)
{
    private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>Public pages without a film: Tonight, Browse, Rooms, Terms, Privacy.</summary>
    public static readonly IReadOnlyList<string> StaticPaths = ["/", "/browse", "/rooms", "/terms", "/privacy"];

    /// <summary>A sitemaps.org <c>urlset</c>. One file holds up to 50,000 URLs; a sitemap index comes near that.</summary>
    public async Task<string> GetXmlAsync(CancellationToken ct)
    {
        var films = await db.Films
            .AsNoTracking()
            .Where(f => f.IsAvailable)
            .OrderBy(f => f.TmdbId)
            .Select(f => new { f.TmdbId, f.SyncedAt })
            .ToListAsync(ct);

        var site = options.Value.SiteUrl.TrimEnd('/');
        var urls = StaticPaths.Select(path => Url(site + path, lastModified: null))
            .Concat(films.Select(f => Url($"{site}/films/{f.TmdbId.ToString(CultureInfo.InvariantCulture)}", f.SyncedAt)));

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement(Ns + "urlset", urls));
        return document.Declaration + Environment.NewLine + document.Root;
    }

    private static XElement Url(string location, DateTimeOffset? lastModified) =>
        new(Ns + "url",
            new XElement(Ns + "loc", location),
            lastModified is { } at ? new XElement(Ns + "lastmod", at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null);
}
